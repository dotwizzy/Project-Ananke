#include "system_health.hpp"
#include "health_rules.hpp"

#include <QCoreApplication>
#include <QDBusArgument>
#include <QDBusConnection>
#include <QDBusMessage>
#include <QDBusVariant>
#include <QDir>
#include <QDirIterator>
#include <QFile>
#include <QFileInfo>
#include <QLocale>
#include <QProcess>
#include <QSaveFile>
#include <QStandardPaths>
#include <QXmlStreamReader>
#include <QtConcurrentRun>

#include <unistd.h>

namespace {
constexpr auto udisks = "org.freedesktop.UDisks2";
constexpr auto drivesPath = "/org/freedesktop/UDisks2/drives";

QVariantMap asMap(const QVariant& value) {
    if (value.canConvert<QDBusArgument>()) return qdbus_cast<QVariantMap>(value.value<QDBusArgument>());
    return value.toMap();
}

QDBusMessage call(const QString& path, const QString& interface, const QString& method, const QVariantList& args = {}) {
    auto message = QDBusMessage::createMethodCall(udisks, path, interface, method);
    message.setArguments(args);
    return QDBusConnection::systemBus().call(message, QDBus::Block, 4000);
}

QVariantMap allProperties(const QString& path, const QString& interface) {
    const auto reply = call(path, "org.freedesktop.DBus.Properties", "GetAll", {interface});
    if (reply.type() != QDBusMessage::ReplyMessage || reply.arguments().isEmpty()) return {};
    return asMap(reply.arguments().constFirst());
}

QVariantList queryDrives() {
    const auto introspection = call(drivesPath, "org.freedesktop.DBus.Introspectable", "Introspect");
    if (introspection.type() != QDBusMessage::ReplyMessage || introspection.arguments().isEmpty()) return {};
    QStringList names;
    QXmlStreamReader xml(introspection.arguments().constFirst().toString());
    int depth = 0;
    while (!xml.atEnd()) {
        xml.readNext();
        if (xml.isStartElement() && xml.name() == u"node") {
            if (depth == 1) names << xml.attributes().value("name").toString();
            ++depth;
        } else if (xml.isEndElement() && xml.name() == u"node") {
            --depth;
        }
    }
    names.sort();
    QVariantList result;
    for (const auto& name : names) {
        const QString path = QString(drivesPath) + '/' + name;
        const auto drive = allProperties(path, "org.freedesktop.UDisks2.Drive");
        if (drive.isEmpty() || drive.value("Removable").toBool()) continue;
        ananke::NvmeReport report;
        report.model = drive.value("Model").toString();
        const auto nvme = allProperties(path, "org.freedesktop.UDisks2.NVMe.Controller");
        if (!nvme.isEmpty() && nvme.contains("SmartCriticalWarning")) {
            report.hasSmart = true;
            report.criticalWarnings = nvme.value("SmartCriticalWarning").toStringList();
            report.temperatureKelvin = nvme.value("SmartTemperature").toInt();
            report.powerOnHours = nvme.value("SmartPowerOnHours").toLongLong();
            const auto reply = call(path, "org.freedesktop.UDisks2.NVMe.Controller", "SmartGetAttributes",
                                    {QVariant::fromValue(QVariantMap{})});
            if (reply.type() == QDBusMessage::ReplyMessage && !reply.arguments().isEmpty()) {
                const auto attributes = asMap(reply.arguments().constFirst());
                const auto number = [&attributes](const char* key) {
                    return attributes.contains(key) ? attributes.value(key).toLongLong() : -1;
                };
                report.percentUsed = int(number("percent_used"));
                report.availableSpare = int(number("avail_spare"));
                report.spareThreshold = int(number("spare_thresh"));
                report.mediaErrors = number("media_errors");
            }
        }
        // The object path carries the serial number; it never leaves here.
        result << ananke::driveHealth(report);
    }
    return result;
}

QString readFile(const QString& path) {
    QFile file(path);
    return file.open(QIODevice::ReadOnly) ? QString::fromUtf8(file.read(65536)) : QString();
}

int otherNvidiaHolders() {
    int holders = 0;
    const auto own = QString::number(QCoreApplication::applicationPid());
    for (const auto& process : QDir("/proc").entryList(QDir::Dirs | QDir::NoDotAndDotDot)) {
        bool numeric = false;
        process.toUInt(&numeric);
        if (!numeric || process == own) continue;
        const QDir fds("/proc/" + process + "/fd");
        bool holds = false;
        for (const auto& fd : fds.entryInfoList(QDir::System | QDir::Files | QDir::NoDotAndDotDot)) {
            const auto target = fd.symLinkTarget();
            if (target.startsWith("/dev/nvidia") && target.size() > 11 && target.at(11).isDigit()) { holds = true; break; }
        }
        if (holds) ++holders;
    }
    return holders;
}

QVariantMap queryRtx() {
    QString device;
    for (const auto& entry : QDir("/sys/bus/pci/devices").entryList(QDir::Dirs | QDir::NoDotAndDotDot)) {
        const auto base = "/sys/bus/pci/devices/" + entry + '/';
        if (readFile(base + "vendor").trimmed() == "0x10de" && readFile(base + "class").trimmed().startsWith("0x03")) {
            if (!device.isEmpty()) return {{"access", "unavailable"}};
            device = entry;
        }
    }
    if (device.isEmpty()) return {{"access", "unavailable"}};
    const auto runtime = readFile("/sys/bus/pci/devices/" + device + "/power/runtime_status");
    const auto power = readFile("/proc/driver/nvidia/gpus/" + device + "/power");
    const auto access = ananke::nvidiaAccess(runtime, power, otherNvidiaHolders());
    if (access == ananke::NvidiaAccess::Asleep) return {{"access", "asleep"}};
    if (access == ananke::NvidiaAccess::LetSleep) return {{"access", "letSleep"}};
    const auto smi = QStandardPaths::findExecutable("nvidia-smi");
    if (smi.isEmpty()) return {{"access", "unavailable"}};
    QProcess process;
    process.start(smi, {"--query-gpu=temperature.gpu,utilization.gpu,clocks.gr,power.draw", "--format=csv,noheader,nounits"});
    if (!process.waitForFinished(3000) || process.exitStatus() != QProcess::NormalExit || process.exitCode() != 0) {
        process.kill();
        process.waitForFinished(500);
        return {{"access", "unavailable"}};
    }
    const auto lines = QString::fromUtf8(process.readAllStandardOutput()).split('\n', Qt::SkipEmptyParts);
    if (lines.size() != 1) return {{"access", "unavailable"}};
    auto result = ananke::parseNvidiaSmi(lines.constFirst());
    if (result.isEmpty()) return {{"access", "unavailable"}};
    result.insert("access", "read");
    return result;
}

int readFullscreenQuiet() {
    const auto reader = QStandardPaths::findExecutable("kreadconfig6");
    if (reader.isEmpty()) return -1;
    QProcess process;
    process.start(reader, {"--file", "plasmanotifyrc", "--group", "DoNotDisturb", "--key", "WhenFullscreen", "--default", "true"});
    if (!process.waitForFinished(3000) || process.exitCode() != 0) return -1;
    const auto value = QString::fromUtf8(process.readAllStandardOutput()).trimmed();
    return value == "true" ? 1 : value == "false" ? 0 : -1;
}

int writeFullscreenQuiet(bool enabled) {
    const auto writer = QStandardPaths::findExecutable("kwriteconfig6");
    if (writer.isEmpty()) return readFullscreenQuiet();
    QProcess process;
    process.start(writer, {"--notify", "--file", "plasmanotifyrc", "--group", "DoNotDisturb", "--key", "WhenFullscreen",
                           "--type", "bool", enabled ? "true" : "false"});
    process.waitForFinished(3000);
    return readFullscreenQuiet();
}

// A cache folder Ananke may measure or empty: a real directory owned by
// this user, never a symbolic link.
bool ownedDirectory(const QString& path) {
    const QFileInfo info(path);
    return info.exists() && info.isDir() && !info.isSymLink() && info.ownerId() == getuid();
}

qint64 cacheSize(const QStringList& dirs) {
    qint64 total = 0;
    for (const auto& dir : dirs) {
        if (!ownedDirectory(dir)) continue;
        QDirIterator it(dir, QDir::Files | QDir::Hidden | QDir::System | QDir::NoSymLinks, QDirIterator::Subdirectories);
        while (it.hasNext()) total += it.nextFileInfo().size();
    }
    return total;
}

QString formatBytes(qint64 bytes) { return QLocale(QLocale::English).formattedDataSize(bytes, 1); }
}  // namespace

SystemHealth::SystemHealth(bool demo) : demo_(demo) {
    connect(&drivesWatcher_, &QFutureWatcher<QVariantList>::finished, this, [this] {
        drives_ = drivesWatcher_.result();
        emit drivesChanged();
    });
    connect(&rtxWatcher_, &QFutureWatcher<QVariantMap>::finished, this, [this] {
        rtx_ = rtxWatcher_.result();
        emit rtxChanged();
    });
    connect(&fullscreenWatcher_, &QFutureWatcher<int>::finished, this, [this] {
        fullscreenQuiet_ = fullscreenWatcher_.result();
        emit fullscreenChanged();
    });
    connect(&cacheWatcher_, &QFutureWatcher<CacheResult>::finished, this, [this] {
        const auto result = cacheWatcher_.result();
        shaderCacheBytes_ = result.bytes;
        shaderCacheStatus_ = result.status;
        emit shaderCacheChanged();
    });
    if (demo_) {
        drives_ = {QVariantMap{{"model", "SK hynix HFS001TEM4X182N"}, {"verdict", "Healthy"}, {"detail", "1% worn · 26 °C · 79 h on"}, {"reasons", QStringList{}}},
                   QVariantMap{{"model", "SK hynix HFS001TEM4X182N"}, {"verdict", "Healthy"}, {"detail", "1% worn · 27 °C · 141 h on"}, {"reasons", QStringList{}}}};
        rtx_ = {{"access", "asleep"}};
        fullscreenQuiet_ = 1;
        shaderCacheBytes_ = 9 * 1024 * 1024;
    }
}

void SystemHealth::refreshDrives() {
    if (!demo_ && !drivesWatcher_.isRunning()) drivesWatcher_.setFuture(QtConcurrent::run(queryDrives));
}

void SystemHealth::refreshRtx() {
    if (!demo_ && !rtxWatcher_.isRunning()) rtxWatcher_.setFuture(QtConcurrent::run(queryRtx));
}

void SystemHealth::refreshFullscreen() {
    if (demo_ || fullscreenWatcher_.isRunning()) return;
    fullscreenWatcher_.setFuture(QtConcurrent::run(readFullscreenQuiet));
    emit fullscreenChanged();
}

void SystemHealth::setFullscreenQuiet(bool enabled) {
    if (demo_ || fullscreenWatcher_.isRunning()) return;
    fullscreenWatcher_.setFuture(QtConcurrent::run(writeFullscreenQuiet, enabled));
    emit fullscreenChanged();
}

void SystemHealth::refreshShaderCache() {
    if (demo_ || cacheWatcher_.isRunning()) return;
    const auto dirs = ananke::mesaShaderCacheDirs(QProcessEnvironment::systemEnvironment());
    cacheWatcher_.setFuture(QtConcurrent::run([dirs] { return CacheResult{cacheSize(dirs), {}}; }));
    emit shaderCacheChanged();
}

void SystemHealth::resetShaderCache() {
    if (demo_ || cacheWatcher_.isRunning()) return;
    const auto dirs = ananke::mesaShaderCacheDirs(QProcessEnvironment::systemEnvironment());
    cacheWatcher_.setFuture(QtConcurrent::run([dirs] {
        const qint64 before = cacheSize(dirs);
        bool failed = false;
        for (const auto& dir : dirs)
            if (ownedDirectory(dir) && !QDir(dir).removeRecursively()) failed = true;
        const qint64 after = cacheSize(dirs);
        const QString freed = formatBytes(qMax<qint64>(0, before - after));
        return CacheResult{after, failed ? "Partly cleared, " + freed + " freed"
                                         : freed + " freed · games rebuild it on their next run"};
    }));
    emit shaderCacheChanged();
}

bool SystemHealth::openHdrCalibration() {
    if (demo_) return false;
    const auto settings = QStandardPaths::findExecutable("systemsettings");
    return !settings.isEmpty() && QProcess::startDetached(settings, {"kcm_kscreen"});
}

bool SystemHealth::vkBasaltAvailable() const {
    return demo_ || QFileInfo::exists("/usr/share/vulkan/implicit_layer.d/vkBasalt.json");
}

QString SystemHealth::vkBasaltConfigPath(const QString& effect) {
    const auto content = ananke::vkBasaltConfig(effect);
    const auto base = QStandardPaths::writableLocation(QStandardPaths::AppDataLocation);
    if (content.isEmpty() || base.isEmpty()) return {};
    const auto folder = base + "/vkbasalt";
    const auto path = folder + "/" + effect + ".conf";
    if (demo_) return path;
    if (!QDir().mkpath(folder)) return {};
    if (QFileInfo(path).isSymLink()) return {};
    if (QFileInfo::exists(path)) return path;  // kept, the user may have tuned it
    QSaveFile file(path);
    if (!file.open(QIODevice::WriteOnly) || file.write(content) != content.size() || !file.commit()) return {};
    return path;
}

