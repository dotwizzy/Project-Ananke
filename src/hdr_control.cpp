#include "hdr_control.hpp"

#include "display_modes.hpp"
#include "hdr_safety.hpp"

#include <QFileInfo>
#include <QFile>
#include <QColorSpace>
#include <QCryptographicHash>
#include <QDir>
#include <QSaveFile>
#include <QStandardPaths>
#include <QGuiApplication>
#include <QJsonArray>
#include <QJsonDocument>
#include <QJsonObject>
#include <QThread>
#include <QProcess>
#include <QProcessEnvironment>
#include <QRegularExpression>
#include <QtConcurrentRun>

#include <optional>
#include <tuple>
#include <utility>

namespace {
constexpr auto program = "/usr/bin/kscreen-doctor";

std::optional<QByteArray> doctor(const QStringList& arguments) {
    QProcess process;
    auto env = QProcessEnvironment::systemEnvironment();
    env.insert("LC_ALL", "C.UTF-8");
    process.setProcessEnvironment(env);
    process.start(program, arguments);
    if (!process.waitForFinished(2500)) {
        if (process.state() != QProcess::NotRunning) {
            process.kill();
            process.waitForFinished(500);
        }
        return {};
    }
    if (process.exitStatus() != QProcess::NormalExit || process.exitCode() != 0) return {};
    return process.readAllStandardOutput();
}

std::optional<ananke::InternalDisplay> internal() {
    const auto config = doctor({"--json"});
    return config ? ananke::readInternalDisplay(*config) : std::nullopt;
}

QString profileDirectory() {
    return QStandardPaths::writableLocation(QStandardPaths::AppDataLocation) + "/icc";
}

QString factoryDirectory() {
    return QStandardPaths::writableLocation(QStandardPaths::AppDataLocation) + "/factory/colour";
}

QString profileName(const QFileInfo& info) {
    static const QRegularExpression hashSuffix("-[a-f0-9]{12}$");
    auto name = info.completeBaseName();
    if (info.absolutePath() == profileDirectory()) name.remove(hashSuffix);
    return name;
}

// What KWin keeps for one output in kwinoutputconfig.json: the HDR profile
// source and path. Empty when the connector is missing or listed twice with
// different values.
std::pair<QString, QString> hdrProfileFor(const QString& connector) {
    QFile file(QStandardPaths::writableLocation(QStandardPaths::GenericConfigLocation) + "/kwinoutputconfig.json");
    if (connector.isEmpty() || !file.open(QIODevice::ReadOnly)) return {};
    const auto document = QJsonDocument::fromJson(file.read(4 * 1024 * 1024));
    std::optional<std::pair<QString, QString>> found;
    for (const auto& group : document.array()) {
        for (const auto& entry : group.toObject().value("data").toArray()) {
            const auto output = entry.toObject();
            if (output.value("connectorName").toString() != connector) continue;
            const std::pair<QString, QString> value{output.value("hdrColorProfileSource").toString(),
                                                    output.value("hdrIccProfilePath").toString()};
            if (found && *found != value) return {};
            found = value;
        }
    }
    if (!found || (found->first != "EDID" && found->first != "ICC")) return {};
    return *found;
}

// Copies a validated RGB display profile into Ananke's folder under a name
// carrying its hash, as KWin is given a file Ananke controls.
std::optional<QString> importIcc(const QString& path, QString& error) {
    const QFileInfo info(path);
    constexpr qint64 maxSize = 8 * 1024 * 1024;
    QFile input(info.canonicalFilePath());
    if (!info.isFile() || info.size() < 132 || info.size() > maxSize || !input.open(QIODevice::ReadOnly)) {
        error = QObject::tr("The ICC file could not be read");
        return {};
    }
    const auto data = input.read(maxSize + 1);
    if (data.size() > maxSize || data.mid(12, 8) != "mntrRGB " || !QColorSpace::fromIccProfile(data).isValid()) {
        error = QObject::tr("Choose a valid RGB display ICC profile");
        return {};
    }
    const auto hash = QCryptographicHash::hash(data, QCryptographicHash::Sha256).toHex().left(12);
    QString safeName = profileName(info).left(55);
    safeName.replace(QRegularExpression("[^A-Za-z0-9 _-]"), "_");
    const auto directory = profileDirectory();
    if (!QDir().mkpath(directory)) {
        error = QObject::tr("Could not save the selected ICC profile");
        return {};
    }
    const QString icc = directory + "/" + safeName + "-" + hash + ".icc";
    if (info.canonicalFilePath() != icc) {
        QSaveFile copy(icc);
        if (!copy.open(QIODevice::WriteOnly) || copy.write(data) != data.size() || !copy.commit()) {
            error = QObject::tr("Could not save the selected ICC profile");
            return {};
        }
    }
    return icc;
}

// Backlight of the internal panel, only when exactly one raw interface exists.
struct Backlight { qint64 actual = -1; qint64 maximum = -1; };
Backlight readBacklight() {
    const auto number = [](const QString& path) -> qint64 {
        QFile file(path);
        bool ok = false;
        const auto value = file.open(QIODevice::ReadOnly) ? file.read(64).trimmed().toLongLong(&ok) : 0;
        return ok && value >= 0 ? value : -1;
    };
    std::optional<Backlight> found;
    const QDir root("/sys/class/backlight");
    for (const auto& name : root.entryList(QDir::Dirs | QDir::NoDotAndDotDot)) {
        const auto path = root.filePath(name);
        QFile type(path + "/type");
        if (!type.open(QIODevice::ReadOnly) || type.read(16).trimmed() != "raw") continue;
        if (found) return {};
        found = Backlight{number(path + "/actual_brightness"), number(path + "/max_brightness")};
    }
    return found.value_or(Backlight{});
}

bool stuckAfterHdr(const QString& connector) {
    const auto config = doctor({"--json"});
    const auto light = config ? ananke::readOutputLight(*config, connector) : std::nullopt;
    const auto backlight = readBacklight();
    return light && ananke::backlightStuck(light->slider, backlight.actual, backlight.maximum);
}

// Checks that the backlight came down after HDR and, if it did not, moves the
// slider and puts it back, which makes KWin write the real value again.
bool settleBacklight(const QString& connector) {
    for (int attempt = 0; attempt < 5; ++attempt) {
        QThread::msleep(200);
        if (!stuckAfterHdr(connector)) return true;
    }
    const auto config = doctor({"--json"});
    const auto light = config ? ananke::readOutputLight(*config, connector) : std::nullopt;
    if (!light || light->slider < 0) return false;
    const int percent = qRound(light->slider * 100);
    const auto prefix = "output." + connector + ".brightness.";
    doctor({prefix + QString::number(percent > 5 ? percent - 2 : percent + 2)});
    QThread::msleep(400);
    doctor({prefix + QString::number(percent)});
    QThread::msleep(600);
    return !stuckAfterHdr(connector);
}

struct FactoryMode { const char* key; const char* label; };
constexpr FactoryMode factoryModes[] = {
    {"sRGB", "sRGB"}, {"DisplayP3", "Display P3"}, {"DCIP3", "DCI-P3"}, {"AdobeRGB", "Adobe RGB"},
    {"REC709", "Rec. 709"}, {"Native", "Native"}, {"Default", "Default"},
};
}

HdrControl::HdrControl(bool demo) : available_(!demo &&
    qEnvironmentVariable("XDG_CURRENT_DESKTOP").split(':').contains("KDE", Qt::CaseInsensitive) &&
    QGuiApplication::platformName().startsWith("wayland") && QFileInfo(program).isExecutable()) {
    connect(&watcher_, &QFutureWatcher<Result>::finished, this, [this] {
        const auto result = watcher_.result();
        current_ = result.panel;
        busy_ = false;
        status_ = result.status;
        emit changed();
    });
}

QString HdrControl::activeIcc() const {
    return current_.source == "ICC" ? profileName(QFileInfo(current_.icc)) : QString{};
}

QString HdrControl::activeHdrIcc() const {
    return current_.hdrSource == "ICC" ? profileName(QFileInfo(current_.hdrIcc)) : QString{};
}

QVariantList HdrControl::factoryProfiles() const {
    QVariantList profiles;
    const QDir directory(factoryDirectory());
    static const QRegularExpression mean("dE2000 mean = ([0-9]+(?:\\.[0-9]+)?)");
    for (const auto& mode : factoryModes) {
        const auto matches = directory.entryInfoList({QString("TPLCD_*_%1.icm").arg(mode.key)},
                                                     QDir::Files | QDir::Readable | QDir::NoSymLinks);
        if (matches.size() != 1) continue;
        const auto icm = matches.constFirst();
        QString deltaE;
        QFile report(icm.absolutePath() + "/" + icm.completeBaseName() + "_Quality.txt");
        if (report.open(QIODevice::ReadOnly)) {
            const auto match = mean.match(QString::fromUtf8(report.read(64 * 1024)));
            if (match.hasMatch()) deltaE = QString::number(match.captured(1).toDouble(), 'f', 2);
        }
        profiles.append(QVariantMap{{"key", mode.key}, {"label", mode.label}, {"name", icm.completeBaseName()},
                                    {"deltaE", deltaE}, {"url", QUrl::fromLocalFile(icm.absoluteFilePath())}});
    }
    return profiles;
}

QVariantList HdrControl::savedProfiles() const {
    QVariantList profiles;
    const QDir directory(profileDirectory());
    for (const auto& file : directory.entryInfoList({"*.icc", "*.icm"}, QDir::Files | QDir::Readable | QDir::NoSymLinks,
                                                    QDir::Name | QDir::IgnoreCase)) {
        profiles.append(QVariantMap{{"name", profileName(file)}, {"url", QUrl::fromLocalFile(file.absoluteFilePath())}});
    }
    return profiles;
}

void HdrControl::refresh() { start(Operation::Read); }
void HdrControl::toggle() { if (state() >= 0) start(Operation::Hdr); }

void HdrControl::setColourSource(const QString& source) {
    if (source == "sRGB" || source == "EDID") start(Operation::Source, source);
}

void HdrControl::applyIcc(const QUrl& file) {
    if (file.isLocalFile()) start(Operation::Icc, file.toLocalFile());
}

void HdrControl::setHdrProfile(const QString& sourceOrFile) {
    if (sourceOrFile == "EDID") start(Operation::HdrProfile, sourceOrFile);
    else if (const QUrl url(sourceOrFile); url.isLocalFile()) start(Operation::HdrProfile, url.toLocalFile());
}

void HdrControl::setBacklightModulation(int level) {
    if (state() == 0 && backlightModulation() >= 0 && level >= 0 && level <= 4)
        start(Operation::Abm, QString::number(level));
}

QVariantList HdrControl::hdrWhiteChoices() const {
    QVariantList choices;
    for (const int nits : ananke::hdrWhiteLevels) choices.append(nits);
    return choices;
}

void HdrControl::setHdrWhite(int nits) {
    if (state() >= 0 && hdrWhite() > 0 && nits != hdrWhite() && ananke::hdrWhiteAllowed(nits))
        start(Operation::HdrWhite, QString::number(nits));
}

void HdrControl::start(Operation operation, const QString& value) {
    if (!available_ || busy_) return;
    busy_ = true;
    if (operation != Operation::Read) status_.clear();
    watcher_.setFuture(QtConcurrent::run(&HdrControl::query, operation, value, current_));
    emit changed();
}

HdrControl::Panel HdrControl::readPanel() {
    const auto panel = internal();
    if (!panel) return {};
    static const QRegularExpression safeName("^(eDP|LVDS|DSI)-[0-9]+$");
    if (!safeName.match(panel->connector).hasMatch()) return {};
    const auto result = doctor({"-o"});
    if (!result) return {};
    static const QRegularExpression ansi("\\x1b\\[[0-9;]*m");
    static const QRegularExpression output("^Output:\\s+[0-9]+\\s+([^\\s]+)");
    static const QRegularExpression abm("^Adaptive backlight modulation: supported, set to ([0-4])$");
    const auto text = QString::fromUtf8(*result).remove(ansi);
    Panel state;
    bool selected = false;
    for (auto line : text.split('\n')) {
        line = line.trimmed();
        const auto match = output.match(line);
        if (match.hasMatch()) selected = match.captured(1) == panel->connector;
        if (!selected) continue;
        state.connector = panel->connector;
        if (line == "HDR: enabled") state.hdr = 1;
        if (line == "HDR: disabled") state.hdr = 0;
        if (line == "Wide Color Gamut: enabled") state.wideGamut = 1;
        if (line == "Wide Color Gamut: disabled") state.wideGamut = 0;
        if (line.startsWith("Vrr: ")) {
            const auto policy = line.section(": ", 1);
            if (policy == "Never" || policy == "Automatic" || policy == "Always" || policy == "incapable")
                state.vrr = policy;
        }
        const auto abmLevel = abm.match(line);
        if (abmLevel.hasMatch()) state.abm = abmLevel.captured(1).toInt();
        if (line.startsWith("Color profile source: "))
            state.source = line.section(": ", 1);
        if (line.startsWith("ICC profile: ")) {
            const auto path = line.section(": ", 1);
            if (path != "none" && path != "incapable") state.icc = path;
        }
    }
    if (state.source != "sRGB" && state.source != "ICC" && state.source != "EDID")
        state.source.clear();
    std::tie(state.hdrSource, state.hdrIcc) = hdrProfileFor(state.connector);
    if (const auto config = doctor({"--json"}))
        if (const auto light = ananke::readOutputLight(*config, state.connector)) state.hdrWhite = light->hdrWhite;
    return state;
}

HdrControl::Result HdrControl::query(Operation operation, QString value, Panel expected) {
    const auto before = readPanel();
    if (operation == Operation::Read) return {before, {}};
    if (before.connector.isEmpty() || before != expected)
        return {before, tr("KDE settings changed. Try again with the current values")};
    const auto prefix = "output." + before.connector + ".";
    if (operation == Operation::Abm) {
        if (before.hdr != 0 || before.abm < 0) return {before, tr("Adaptive backlight modulation is unavailable")};
        const auto written = doctor({prefix + "abm." + value});
        const auto after = readPanel();
        Panel requested = before;
        requested.abm = value.toInt();
        return {after, written && after == requested ? tr("Adaptive backlight level confirmed by KDE")
                                                     : tr("KDE did not confirm the adaptive backlight level")};
    }
    if (operation == Operation::HdrWhite) {
        const int nits = value.toInt();
        if (before.hdr < 0 || before.hdrWhite < 0 || !ananke::hdrWhiteAllowed(nits))
            return {before, tr("HDR desktop brightness is unavailable")};
        const auto written = doctor({prefix + "sdr-brightness." + value});
        const auto after = readPanel();
        Panel requested = before;
        requested.hdrWhite = nits;
        return {after, written && after == requested ? tr("HDR desktop brightness confirmed by KDE")
                                                     : tr("KDE did not confirm the HDR desktop brightness")};
    }
    if (operation == Operation::HdrProfile) {
        // Only what KWin uses while HDR is on changes; SDR is left alone.
        if (before.hdr < 0 || before.hdrSource.isEmpty()) return {before, tr("HDR colour profiles are unavailable")};
        Panel requested = before;
        QStringList arguments;
        if (value == "EDID") {
            requested.hdrSource = "EDID";
            arguments << prefix + "hdrColorProfileSource.EDID";
        } else {
            QString error;
            const auto imported = importIcc(value, error);
            if (!imported) return {before, error};
            requested.hdrSource = "ICC";
            requested.hdrIcc = *imported;
            arguments << prefix + "hdrIccProfile." + *imported << prefix + "hdrColorProfileSource.ICC";
        }
        const auto written = doctor(arguments);
        Panel after = readPanel();
        for (int attempt = 0; attempt < 10 && after != requested; ++attempt) {
            QThread::msleep(100);   // KWin writes its configuration file after applying
            after = readPanel();
        }
        if (written && after == requested) return {after, tr("HDR colour profile confirmed by KDE")};
        if (after.connector == before.connector && after.hdrSource != before.hdrSource) {
            QStringList rollback;
            if (before.hdrSource == "ICC" && !before.hdrIcc.isEmpty()) rollback << prefix + "hdrIccProfile." + before.hdrIcc;
            rollback << prefix + "hdrColorProfileSource." + before.hdrSource;
            doctor(rollback);
        }
        return {readPanel(), tr("KDE did not confirm the HDR colour profile")};
    }
    QStringList arguments;
    int hdr = before.hdr;
    QString source = before.source;
    QString icc = before.icc;
    if (operation == Operation::Hdr) {
        if (hdr < 0) return {before, tr("HDR unavailable")};
        hdr = 1 - hdr;
        const QString change = hdr ? "enable" : "disable";
        arguments << prefix + "hdr." + change;
        // KDE's own HDR switch moves the wide gamut with it.
        if (before.wideGamut >= 0) arguments << prefix + "wcg." + change;
    } else {
        if (hdr == 1 || source.isEmpty())
            return {before, tr("SDR colour controls are unavailable")};
        if (operation == Operation::Icc) {
            QString error;
            const auto imported = importIcc(value, error);
            if (!imported) return {before, error};
            icc = *imported;
            source = "ICC";
            arguments << prefix + "iccprofile." + icc;
        } else {
            source = value;
        }
        arguments << prefix + "colorProfileSource." + source;
    }

    const auto written = doctor(arguments);
    const auto after = readPanel();
    if (written && after.connector == before.connector && after.hdr == hdr &&
        (operation == Operation::Hdr || after.source == source) &&
        (operation != Operation::Icc || after.icc == icc)) {
        if (operation == Operation::Hdr && hdr == 0 && !settleBacklight(after.connector))
            return {readPanel(), tr("HDR is off but the panel is still at full brightness: move the brightness slider or log out")};
        return {after, operation == Operation::Hdr ? tr("HDR confirmed by KDE") : tr("Colour profile confirmed by KDE")};
    }
    if (operation != Operation::Hdr && after.connector == before.connector && after.hdr == before.hdr &&
        (after.source == source || after.source == before.source) && (after.icc == icc || after.icc == before.icc)) {
        QStringList rollback{prefix + "colorProfileSource." + before.source};
        if (operation == Operation::Icc && after.icc != before.icc) rollback << prefix + "iccprofile." + before.icc;
        if (after != before) doctor(rollback);
    }
    return {readPanel(), tr("KDE did not confirm the requested setting")};
}
