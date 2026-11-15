#include "desktop_apps.hpp"

#include <QDBusArgument>
#include <QDBusConnection>
#include <QDBusMessage>
#include <QDBusVariant>
#include <QDir>
#include <QFile>
#include <QHash>
#include <QLocale>
#include <QProcess>
#include <QRegularExpression>
#include <QSaveFile>
#include <QSet>
#include <QStandardPaths>
#include <QtConcurrentRun>

#include <algorithm>
#include <utility>
#include <unistd.h>

namespace {

constexpr auto anankeEntry = "io.github.dotwizzy.AnankeLinux.desktop";
constexpr auto switcheroo = "net.hadess.SwitcherooControl";

QByteArray contents(const QString& path, qsizetype capacity = 64 * 1024) {
    QFile file(path);
    if (!file.open(QIODevice::ReadOnly)) return {};
    const auto data = file.read(capacity + 1);
    return data.size() <= capacity ? data : QByteArray{};
}

struct Entry {
    QByteArray data;
    QHash<QByteArray, QByteArray> fields;
    int hiddenLine = -1;
    int firstLine = -1;
    bool valid = false;
};

Entry readEntry(const QFileInfo& file) {
    Entry entry;
    if (!file.isFile() || file.isSymLink()) return entry;
    entry.data = contents(file.absoluteFilePath());
    const auto lines = entry.data.split('\n');
    bool inDesktopEntry = false;
    for (int i = 0; i < lines.size(); ++i) {
        const auto line = lines[i].trimmed();
        if (line.startsWith('[')) {
            if (inDesktopEntry) break;
            inDesktopEntry = line == "[Desktop Entry]";
            if (inDesktopEntry) entry.firstLine = i;
            continue;
        }
        if (!inDesktopEntry || line.startsWith('#')) continue;
        const auto at = line.indexOf('=');
        if (at < 1) continue;
        const auto key = line.left(at).trimmed();
        if (entry.fields.contains(key)) return entry;
        entry.fields.insert(key, line.mid(at + 1).trimmed());
        if (key == "Hidden") entry.hiddenLine = i;
    }
    const auto hidden = entry.fields.value("Hidden");
    entry.valid = entry.fields.value("Type") == "Application" &&
                  (hidden.isEmpty() || hidden == "true" || hidden == "false");
    return entry;
}

bool conditionsMet(const Entry& entry) {
    const auto desktops = qgetenv("XDG_CURRENT_DESKTOP").split(':');
    const auto valid = [&desktops](QByteArray list) {
        const auto names = list.split(';');
        return std::ranges::any_of(desktops, [&names](const auto& desktop) { return !desktop.isEmpty() && names.contains(desktop); });
    };
    const auto only = entry.fields.value("OnlyShowIn");
    const auto excluded = entry.fields.value("NotShowIn");
    const auto executable = QString::fromUtf8(entry.fields.value("TryExec"));
    return (only.isEmpty() || valid(only)) && !valid(excluded) &&
           (executable.isEmpty() || !QStandardPaths::findExecutable(executable).isEmpty());
}

bool hasSessionCondition(const Entry& entry) {
    return std::ranges::any_of(entry.fields.keys(), [](const QByteArray& key) {
        return key == "AutostartCondition" || key.startsWith("X-KDE-autostart-") ||
               key == "X-GNOME-Autostart-enabled" || key == "Hidden[immutable]";
    });
}

QVariantList startupEntries() {
    QVariantList results;
    QSet<QString> seen;
    const auto directories = QStandardPaths::standardLocations(QStandardPaths::GenericConfigLocation);
    for (int index = 0; index < directories.size(); ++index) {
        const QDir folder(directories[index] + "/autostart");
        for (const auto& file : folder.entryInfoList({"*.desktop"}, QDir::Files, QDir::Name | QDir::IgnoreCase)) {
            const auto id = file.fileName();
            if (id == anankeEntry || seen.contains(id)) continue;
            seen.insert(id);
            const auto entry = readEntry(file);
            const bool user = index == 0;
            if (!entry.valid || !conditionsMet(entry) || entry.fields.value("Name").isEmpty() ||
                entry.fields.value("Exec").isEmpty() || (!user && entry.fields.value("NoDisplay") == "true")) continue;
            const bool conditional = hasSessionCondition(entry);
            const bool enabled = entry.fields.value("Hidden") != "true";
            const auto locale = QLocale().name().toUtf8();
            const auto shortLocale = locale.split('_').first();
            const auto display = entry.fields.value("Name[" + locale + "]",
                                 entry.fields.value("Name[" + shortLocale + "]", entry.fields.value("Name")));
            const auto state = !enabled ? 0 : conditional ? -1 : 1;
            results.append(QVariantMap{{"id", id}, {"name", QString::fromUtf8(display)},
                {"user", user}, {"state", state}, {"editable", user && !conditional && file.isWritable()}});
        }
    }
    return results;
}

bool changeStartup(const QString& id, bool expected) {
    const auto config = QStandardPaths::writableLocation(QStandardPaths::GenericConfigLocation);
    if (config.isEmpty() || id == anankeEntry || !id.endsWith(".desktop") || QFileInfo(id).fileName() != id) return false;
    const auto path = config + "/autostart/" + id;
    const QFileInfo location(path);
    if (!location.isWritable()) return false;
    const auto original = readEntry(location);
    if (!original.valid || !conditionsMet(original) || hasSessionCondition(original) ||
        original.fields.value("Exec").isEmpty() || (original.fields.value("Hidden") != "true") != expected) return false;

    auto lines = original.data.split('\n');
    auto line = expected ? QByteArray("Hidden=true") : QByteArray("Hidden=false");
    const auto end = original.hiddenLine >= 0 ? original.hiddenLine : original.firstLine;
    if (lines[end].endsWith('\r')) line.append('\r');
    if (original.hiddenLine >= 0) lines[original.hiddenLine] = line;
    else lines.insert(original.firstLine + 1, line);
    const auto data = lines.join('\n');
    QSaveFile file(path);
    if (!file.open(QIODevice::WriteOnly) || file.write(data) != data.size()) return false;
    if (QFileInfo(path).isSymLink() || contents(path) != original.data || !file.commit()) return false;
    return readEntry(QFileInfo(path)).data == data;
}

QString steamOption(const QStringList& environment) {
    static const QRegularExpression prime("^pci-[0-9a-f]{4}_[0-9a-f]{2}_[0-9a-f]{2}_[0-7]!?$");
    static const QRegularExpression driver("^\\*[a-zA-Z0-9_-]+\\*$");
    if (environment.size() % 2 != 0) return {};
    QStringList options;
    for (int i = 0; i < environment.size(); i += 2) {
        const auto& key = environment[i];
        const auto& value = environment[i+1];
        if (key == "DRI_PRIME" && prime.match(value).hasMatch())
            options << key + "='" + value + "'";
        else if ((key == "__GLX_VENDOR_LIBRARY_NAME" && value == "nvidia") ||
                 (key == "__NV_PRIME_RENDER_OFFLOAD" && value == "1") ||
                 (key == "__VK_LAYER_NV_optimus" && value == "NVIDIA_only"))
            options << key + "=" + value;
        else if (key == "VK_LOADER_DRIVERS_SELECT" && driver.match(value).hasMatch())
            options << key + "='" + value + "'";
        else return {};
    }
    return options.isEmpty() ? QString{} : options.join(' ') + " %command%";
}

QVariantList graphicsDevices() {
    auto request = QDBusMessage::createMethodCall(switcheroo, "/net/hadess/SwitcherooControl",
                                                   "org.freedesktop.DBus.Properties", "Get");
    request << QString(switcheroo) << QString("GPUs");
    request.setAutoStartService(false);
    const auto reply = QDBusConnection::systemBus().call(request, QDBus::Block, 750);
    if (reply.type() != QDBusMessage::ReplyMessage || reply.arguments().size() != 1) return {};
    const auto payload = reply.arguments().first().value<QDBusVariant>().variant();
    if (payload.metaType() != QMetaType::fromType<QDBusArgument>()) return {};
    const auto array = payload.value<QDBusArgument>();
    if (array.currentSignature() != "aa{sv}") return {};
    QVariantList results;
    for (const auto& gpu : qdbus_cast<QList<QVariantMap>>(array)) {
        const auto name = gpu.value("Name").toString();
        if (name.isEmpty()) continue;
        const bool primary = gpu.value("Default").toBool();
        const auto command = steamOption(gpu.value("Environment").toStringList());
        const QVariantMap row{{"name", name}, {"primary", primary}, {"option", command}};
        if (primary) results.prepend(row);
        else results.append(row);
    }
    return results;
}

QFileInfo nvidiaDevice() {
    const auto cards = QDir("/sys/bus/pci/devices").entryInfoList(QDir::Dirs | QDir::NoDotAndDotDot);
    QFileInfo match;
    for (const auto& pci : cards) {
        const auto base = pci.absoluteFilePath();
        if (contents(base + "/vendor").trimmed() != "0x10de" ||
            !contents(base + "/class").trimmed().startsWith("0x03")) continue;
        if (!match.filePath().isEmpty()) return {};
        match = pci;
    }
    return match;
}

QSet<QString> displayNodes(const QFileInfo& gpu) {
    QSet<QString> nodes;
    const auto drm = QDir(gpu.absoluteFilePath() + "/drm").entryList(QDir::Dirs | QDir::NoDotAndDotDot);
    static const QRegularExpression name("^(card|renderD)[0-9]+$");
    for (const auto& node : drm)
        if (name.match(node).hasMatch()) nodes.insert("/dev/dri/" + node);
    // Read the minor from the active NVIDIA driver, without probing NVML.
    static const QRegularExpression minor("(?m)^Device Minor:[ \\t]*([0-9]+)[ \\t]*$");
    const auto info = contents("/proc/driver/nvidia/gpus/" + gpu.fileName() + "/information");
    const auto result = minor.match(QString::fromUtf8(info));
    if (result.hasMatch()) nodes.insert("/dev/nvidia" + result.captured(1));
    return nodes;
}

QVariantList localClients(const QSet<QString>& nodes) {
    QVariantList results;
    if (nodes.isEmpty()) return results;
    const auto processes = QDir("/proc").entryInfoList(QDir::Dirs | QDir::NoDotAndDotDot);
    for (const auto& process : processes) {
        bool numeric = false;
        const auto pid = process.fileName().toUInt(&numeric);
        if (!numeric || process.ownerId() != getuid()) continue;
        const auto cwd = process.absoluteFilePath();
        const auto fds = QDir(cwd + "/fd").entryInfoList(QDir::System | QDir::Files | QDir::NoDotAndDotDot);
        if (!std::ranges::any_of(fds, [&nodes](const QFileInfo& fd) { return nodes.contains(fd.symLinkTarget()); }))
            continue;
        const auto name = QString::fromUtf8(contents(cwd + "/comm", 256).trimmed());
        if (!name.isEmpty()) results.append(QVariantMap{{"name", name}, {"pid", pid}});
    }
    return results;
}
}

DesktopApps::DesktopApps(bool demo) : demo_(demo) {
    timer_.setInterval(5000);
    connect(&timer_, &QTimer::timeout, this, &DesktopApps::refresh);
    connect(&watcher_, &QFutureWatcher<State>::finished, this, [this] {
        auto result = watcher_.result();
        if (!timer_.isActive()) {
            result.clients = state_.clients;
            result.runtime = state_.runtime;
            result.startup = state_.startup;
        }
        state_ = std::move(result);
        pending_ = false;
        emit changed();
        if (std::exchange(refreshPending_, false)) start();
    });
}

void DesktopApps::monitor(bool enabled) {
    if (demo_ || enabled == timer_.isActive()) return;
    if (enabled) {
        timer_.start();
        start();
    } else {
        timer_.stop();
    }
}

void DesktopApps::refresh() {
    if (!demo_ && !pending_) start();
}

void DesktopApps::toggleStartup(const QString& id, bool enabled) {
    if (!demo_ && !pending_ && !id.isEmpty()) start(id, enabled);
}

void DesktopApps::openAutostart() {
    if (demo_) return;
    const auto program = QStandardPaths::findExecutable("kcmshell6");
    if (!program.isEmpty() && QProcess::startDetached(program, {"kcm_autostart"})) return;
    state_.status = tr("KDE Autostart could not be opened");
    emit changed();
}

void DesktopApps::start(const QString& id, bool expected) {
    if (pending_) {
        refreshPending_ = true;
        return;
    }
    pending_ = true;
    watcher_.setFuture(QtConcurrent::run(&DesktopApps::query, timer_.isActive() || !id.isEmpty(), id, expected));
    emit changed();
}

DesktopApps::State DesktopApps::query(bool includeApps, const QString& id, bool expected) {
    State state;
    state.devices = ::graphicsDevices();
    if (!includeApps) return state;
    if (!id.isEmpty())
        state.status = changeStartup(id, expected) ? tr("Autostart change confirmed") : tr("Autostart entry changed or could not be saved");
    state.startup = ::startupEntries();
    const auto gpu = nvidiaDevice();
    if (!gpu.filePath().isEmpty()) {
        state.runtime = QString::fromUtf8(contents(gpu.absoluteFilePath() + "/power/runtime_status").trimmed());
        if (state.runtime == "active") state.clients = localClients(displayNodes(gpu));
    }
    return state;
}
