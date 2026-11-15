#include "audio_control.hpp"
#include "equaliser.hpp"
#include "effects_chain.hpp"
#include "nahimic_profiles.hpp"
#include "preset_store.hpp"
#include "speaker_tuning.hpp"

#include <QDir>
#include <QFile>
#include <QFileInfo>
#include <QJsonArray>
#include <QJsonDocument>
#include <QJsonObject>
#include <QLocalSocket>
#include <QProcess>
#include <QProcessEnvironment>
#include <QRegularExpression>
#include <QSaveFile>
#include <QSettings>
#include <QStandardPaths>
#include <QThread>
#include <QtConcurrentRun>

#include <array>
#include <algorithm>
#include <cmath>
#include <optional>

namespace {
constexpr auto wpctl = "/usr/bin/wpctl";
constexpr auto pactl = "/usr/bin/pactl";
constexpr auto effects = "/usr/bin/easyeffects";
constexpr auto readPreset = "get_last_loaded_preset:output\n";
constexpr auto& presets = ananke::eqPresets;

constexpr int customIndex = int(ananke::eqPresets.size());
using Gains = std::array<int, 10>;
using ananke::presetDocument;
using ananke::presetName;
constexpr auto kernelName = ananke::speakerKernelName;
constexpr int speakerModeCount = ananke::speakerModeCount;

std::optional<Gains> toGains(const QVariantList& list) {
    if (list.size() != 10) return {};
    Gains gains{};
    for (int band = 0; band < 10; ++band) {
        bool ok = false;
        const int gain = list[band].toInt(&ok);
        if (!ok || gain < -ananke::eqGainLimit || gain > ananke::eqGainLimit) return {};
        gains[band] = gain;
    }
    return gains;
}

QVariantList fromGains(const Gains& gains) {
    QVariantList list;
    for (int gain : gains) list.append(gain);
    return list;
}

QSettings anankeSettings() { return QSettings("Project Ananke", "Ananke Linux"); }

// Lenovo's tuning for this machine's own codec, from Ananke's folder.
std::optional<ananke::SpeakerTuning> loadSpeakerTuning() {
    const auto codec = ananke::realtekCodecSubsystem();
    if (codec.isEmpty()) return {};
    QFile file(QStandardPaths::writableLocation(QStandardPaths::AppDataLocation) + "/factory/audio/" + codec +
               "_InternalSpeakers.nsx");
    if (!file.open(QIODevice::ReadOnly) || file.size() > 4 * 1024 * 1024) return {};
    return ananke::parseSpeakerTuning(file.readAll());
}



// Easy Effects 8.x uses this local socket for its native preset commands.
bool connectEffects(QLocalSocket& socket) {
    const auto runtime = QStandardPaths::writableLocation(QStandardPaths::RuntimeLocation);
    if (runtime.isEmpty()) return false;
    socket.connectToServer(runtime + "/EasyEffectsServer");
    return socket.waitForConnected(100);
}

std::optional<QByteArray> effectsRequest(QLocalSocket& socket, const QByteArray& request) {
    if (socket.write(request) != request.size() || (!socket.flush() && socket.bytesToWrite() > 0 &&
        !socket.waitForBytesWritten(500))) return {};
    if (socket.bytesAvailable() == 0 && !socket.waitForReadyRead(1200)) return {};
    return socket.readAll().trimmed();
}

using ananke::presetFromName;

std::optional<QString> command(const QStringList& arguments, const char* program = wpctl) {
    QProcess process;
    auto environment = QProcessEnvironment::systemEnvironment();
    environment.insert("LC_ALL", "C.UTF-8");
    process.setProcessEnvironment(environment);
    process.start(program, arguments);
    if (!process.waitForFinished(1500)) {
        if (process.state() != QProcess::NotRunning) {
            process.kill();
            process.waitForFinished(500);
        }
        return {};
    }
    if (process.exitStatus() != QProcess::NormalExit || process.exitCode() != 0) return {};
    return QString::fromUtf8(process.readAllStandardOutput());
}

QVariantList availableOutputs() {
    const auto reply = command({"--format=json", "list", "sinks"}, pactl);
    QVariantList outputs;
    if (!reply) return outputs;
    static const QRegularExpression sinkName("^[A-Za-z0-9_.:][A-Za-z0-9_.:-]*$");
    for (const auto& item : QJsonDocument::fromJson(reply->toUtf8()).array()) {
        const auto sink = item.toObject();
        const auto name = sink.value("name").toString();
        if (!sinkName.match(name).hasMatch()) continue;
        const auto details = sink.value("description").toString();
        outputs.append(QVariantMap{{"name", name}, {"label", details.isEmpty() ? name : details}});
    }
    return outputs;
}
}

// Easy Effects autoload rules: the speaker route of the built-in speakers
// gets the Lenovo preset, every other route of that sink the same preset
// without the filter. Rules someone else wrote are left alone.
QString writeAutoload(const QString& folder, const QString& sink, const QString& description, const QString& route,
                      const QByteArray& preset) {
    const auto path = folder + "/" + ananke::autoloadFileName(sink, route);
    QFile existing(path);
    QByteArray current;
    if (existing.exists()) {
        if (!existing.open(QIODevice::ReadOnly)) return AudioControl::tr("Could not read the Easy Effects autoload rule");
        current = existing.read(1 << 16);
        existing.close();
    }
    if (!ananke::autoloadOwned(current))
        return AudioControl::tr("Easy Effects has its own autoload rule for %1; remove it to let Ananke switch the speaker tuning").arg(route);
    const auto document = ananke::autoloadDocument(sink, description, route, preset);
    if (current == document) return {};
    QSaveFile save(path);
    if (!save.open(QIODevice::WriteOnly) || save.write(document) != document.size() || !save.commit())
        return AudioControl::tr("Could not save the Easy Effects autoload rule");
    return {};
}

// The speaker mode the autoload rule of the speaker route carries, or -1.
int autoloadSpeakerMode(const QString& folder, const ananke::BuiltinSpeakers& speakers) {
    QFile file(folder + "/" + ananke::autoloadFileName(speakers.sink, speakers.speakerRoute));
    if (!file.open(QIODevice::ReadOnly)) return -1;
    const auto name = QJsonDocument::fromJson(file.read(1 << 16))["preset-name"].toString().toUtf8();
    const auto [index, mode] = presetFromName(name);
    return index >= 0 ? mode : -1;
}

QByteArray currentSinks() {
    const auto sinks = command({"--format=json", "list", "sinks"}, pactl);
    return sinks ? sinks->toUtf8() : QByteArray();
}

// Headphones and other outputs get the preset without the speaker filter:
// rules for HDMI and Bluetooth outputs are added as Ananke sees them, so
// Easy Effects switches by itself next time they connect.
QString writeOtherRules(const QString& folder, const QByteArray& sinks, const QByteArray& plain) {
    for (const auto& output : ananke::otherOutputs(sinks))
        for (const auto& route : output.routes)
            if (const auto error = writeAutoload(folder, output.sink, output.description, route, plain); !error.isEmpty())
                return error;
    return {};
}

bool onBuiltinSpeakers(const std::optional<ananke::BuiltinSpeakers>& speakers) {
    if (!speakers || !speakers->speakerActive) return false;
    const auto defaultSink = command({"get-default-sink"}, pactl);
    return defaultSink && defaultSink->trimmed() == speakers->sink;
}

AudioControl::AudioControl(bool demo) : demo_(demo) {
    if (const auto stored = toGains(anankeSettings().value("audio/customGains").toList())) custom_ = *stored;
    if (!demo_) {
        if (const auto tuning = loadSpeakerTuning()) {
            // Factory level, as Nahimic runs it on Windows: no attenuation in
            // front of the filter, the -1 dBFS limiter keeps every sample
            // below full scale. Release 29 lowered the input by the peak.
            correction_.attenuation = 0;
            correction_.previousAttenuation = ananke::speakerSafetyAttenuation(*tuning);
            tuningPeak_ = ananke::firPeakDb(tuning->left);
            correction_.wav = ananke::impulseWav(*tuning);
            tuningNote_ = tuning->note;
        }
    }
    if (demo_) state_ = {"", 35, false, "Built-in speakers", true, "speakers",
                       {QVariantMap{{"name", "speakers"}, {"label", "Built-in speakers"}}}};
    // The demo shows a preset curve, as the Windows screenshots do.
    if (demo_) preset_ = 1;
    connect(&watcher_, &QFutureWatcher<State>::finished, this, [this] {
        state_ = watcher_.result();
        if (!writing_ && effectsAvailable()) {
            effectsWatcher_.setFuture(QtConcurrent::run(&AudioControl::queryEffects, -1, custom_, Correction{}, 0));
            return;
        }
        busy_ = false;
        if (writing_ && !state_.confirmed) status_ = tr("The audio change was not confirmed");
        emit changed();
    });
    connect(&effectsWatcher_, &QFutureWatcher<EffectsState>::finished, this, [this] {
        const auto result = effectsWatcher_.result();
        preset_ = result.preset;
        mode_ = result.mode;
        paused_ = result.paused;
        if (result.migrate && !migrated_) {
            migrated_ = true;
            wantMode_ = mode_;
            preset_ = result.preset;
            busy_ = false;
            applyPreset(preset_);
            return;
        }
        // Later preset changes keep whatever Easy Effects actually runs.
        wantMode_ = mode_;
        busy_ = false;
        if (!result.status.isEmpty()) status_ = result.status;
        emit changed();
    });
}

bool AudioControl::effectsAvailable() const { return QFileInfo(effects).isExecutable(); }
void AudioControl::refresh() { start(Operation::Read); }
void AudioControl::setVolume(int percent) {
    if (state_.volume >= 0 && percent >= 0 && percent <= 100) start(Operation::Volume, percent);
}
void AudioControl::toggleMute() {
    if (state_.volume >= 0) start(Operation::Mute, !state_.muted);
}

void AudioControl::selectOutput(const QString& name) {
    if (!state_.id.isEmpty() && !name.isEmpty() && name != state_.name)
        start(Operation::Output, 0, name);
}

void AudioControl::openEffects() {
    if (demo_) return;
    status_ = QProcess::startDetached(effects, {})
        ? QString{} : tr("Easy Effects could not be opened");
    emit changed();
}

void AudioControl::applyPreset(int index) {
    if (demo_ || busy_ || !effectsAvailable() || index < 0 || index > customIndex) return;
    busy_ = true;
    status_.clear();
    effectsWatcher_.setFuture(QtConcurrent::run(&AudioControl::queryEffects, index, custom_,
                                                wantMode_ > 0 ? correction_ : Correction{}, wantMode_));
    emit changed();
}

void AudioControl::applyCustom() { applyPreset(customIndex); }

QVariantMap AudioControl::speakerTuning() const {
    return {{"available", correction_.attenuation >= 0 && !correction_.wav.isEmpty()},
            {"note", tuningNote_}, {"attenuation", correction_.attenuation}, {"peak", tuningPeak_}};
}

QStringList AudioControl::speakerModes() const {
    QStringList modes{tr("Off"), tr("Speakers")};
    for (const auto& profile : ananke::nahimicProfiles) modes << tr(profile.name);
    return modes;
}

void AudioControl::setSpeakerMode(int mode) {
    if (demo_ || busy_ || mode < 0 || mode >= speakerModeCount || (mode > 0 && correction_.wav.isEmpty())) return;
    wantMode_ = mode;
    applyPreset(preset_ >= 0 ? preset_ : 0);
}

void AudioControl::setCustomGain(int band, int gain) {
    if (band < 0 || band >= 10) return;
    gain = std::clamp(gain, -ananke::eqGainLimit, ananke::eqGainLimit);
    if (custom_[band] == gain) return;
    custom_[band] = gain;
    anankeSettings().setValue("audio/customGains", fromGains(custom_));
    emit changed();
}

QVariantList AudioControl::customGains() const { return fromGains(custom_); }

QVariantList AudioControl::curveFor(const QVariantList& gains, int points) const {
    QVariantList curve;
    const auto parsed = toGains(gains);
    if (!parsed || points < 2 || points > 2000) return curve;
    const int columns = int(ananke::eqBands.size());
    for (int k = 0; k < points; ++k) {
        const double position = double(k) / (points - 1) * columns;
        curve.append(ananke::eqResponse(*parsed, 31.25 * std::pow(2.0, position - 0.5)));
    }
    return curve;
}

double AudioControl::peakFor(const QVariantList& gains) const {
    const auto parsed = toGains(gains);
    return parsed ? ananke::eqPeak(*parsed) : -1;
}

double AudioControl::headroomFor(const QVariantList& gains) const {
    const auto parsed = toGains(gains);
    return parsed ? ananke::eqHeadroom(*parsed) : -1;
}

AudioControl::EffectsState AudioControl::queryEffects(int index, Gains custom, Correction correction, int mode) {
    QLocalSocket socket;
    if (!connectEffects(socket) && index >= 0) {
        if (!QProcess::startDetached(effects, {"--service-mode", "--hide-window"}))
            return {-1, tr("Easy Effects could not be started"), 0};
        for (int attempt = 0; attempt < 15 && socket.state() != QLocalSocket::ConnectedState; ++attempt) {
            socket.abort();
            QThread::msleep(100);
            connectEffects(socket);
        }
    }
    if (socket.state() != QLocalSocket::ConnectedState)
        return {-1, index < 0 ? QString{} : tr("Easy Effects preset service is unavailable"), 0};
    const auto current = effectsRequest(socket, readPreset);
    const auto bypass = effectsRequest(socket, "get_global_bypass\n");
    if (bypass == QByteArray("1"))
        return {-1, tr("Turn off global bypass in Easy Effects to use an output preset"), 0};
    if (!current || bypass != QByteArray("2"))
        return {-1, tr("Easy Effects preset state could not be read"), 0};
    const auto [previous, loadedMode] = presetFromName(*current);
    const auto data = QStandardPaths::writableLocation(QStandardPaths::GenericDataLocation);
    const auto autoload = data + "/easyeffects/autoload/output";
    const auto sinks = currentSinks();
    const auto speakers = ananke::builtinSpeakers(sinks);
    // The speaker setting lives in the autoload rule of the speaker route;
    // on headphones Easy Effects runs the same preset without the filter.
    const int ruleMode = speakers && !data.isEmpty() ? autoloadSpeakerMode(autoload, *speakers) : -1;
    const int previousMode = ruleMode >= 0 ? ruleMode : loadedMode;
    if (index < 0) {
        const auto plainRead = previous >= 0 ? presetName(previous, 0) : QByteArray();
        if (!plainRead.isEmpty() && QDir().mkpath(autoload) &&
            QFileInfo(data + "/easyeffects/output/" + QString::fromUtf8(plainRead) + ".json").isFile())
            writeOtherRules(autoload, sinks, plainRead);  // a rule someone else wrote stays, silently
        // Outputs without an autoload rule (Bluetooth, HDMI) keep whatever
        // Easy Effects ran last: take the Lenovo filter off them.
        if (loadedMode > 0 && !onBuiltinSpeakers(speakers)) {
            const auto plain = presetName(previous, 0);
            if (QFileInfo(data + "/easyeffects/output/" + QString::fromUtf8(plain) + ".json").isFile() &&
                effectsRequest(socket, "load_preset:output:" + plain + "\n" + readPreset) == plain)
                return {previous, tr("Lenovo speaker tuning paused on this output"), previousMode, true};
        }
        // Presets from releases before the autoload rules: write the rules
        // and the plain preset once, keeping the user's choice.
        const bool migrate = previous >= 0 && loadedMode > 0 && ruleMode < 0 && speakers;
        return {previous, {}, previousMode, previousMode > 0 && loadedMode == 0, migrate};
    }

    const auto config = QStandardPaths::writableLocation(QStandardPaths::GenericConfigLocation);
    if (config.isEmpty() || data.isEmpty()) return {previous, tr("Easy Effects profile folders are unavailable"), previousMode};
    const QSettings settings(config + "/easyeffects/db/easyeffectsrc", QSettings::IniFormat);
    if (settings.contains("StreamOutputs/blocklist"))
        return {previous, tr("Load presets from Easy Effects to manage your output exclusion list"), previousMode};

    if (correction.wav.isEmpty() || correction.attenuation < 0) mode = 0;
    if (mode > 0) {
        // The factory filter as Easy Effects' impulse response, replaced only
        // while it is still what Ananke wrote.
        const auto irs = data + "/easyeffects/irs";
        if (!QDir().mkpath(irs)) return {previous, tr("Could not create the Easy Effects impulse folder"), previousMode};
        const auto stored = ananke::storeCustomPreset(irs + "/" + kernelName + ".irs", correction.wav,
                                                      anankeSettings().value("audio/kernelDigest").toByteArray());
        if (stored == ananke::PresetStore::ChangedOutside)
            return {previous, tr("An impulse named like Ananke's is already in Easy Effects; rename it to continue"), previousMode};
        if (stored == ananke::PresetStore::Failed) return {previous, tr("Could not save the speaker filter"), previousMode};
        anankeSettings().setValue("audio/kernelDigest", ananke::presetDigest(correction.wav));
    }

    const auto directory = data + "/easyeffects/output";
    if (!QDir().mkpath(directory)) return {previous, tr("Could not create the Easy Effects preset folder"), previousMode};
    const auto store = [&](int variant) -> std::optional<QString> {
        const QByteArray name = presetName(index, variant);
        const bool corrected = variant > 0;
        const auto document = presetDocument(index, custom, corrected ? correction.attenuation : -1, variant);
        QFile file(directory + "/" + QString::fromUtf8(name) + ".json");
        if (corrected) {
            // Lenovo presets are rewritten only while they are what this or an
            // earlier release of Ananke wrote under that name.
            const QString digestKey = "audio/digest/" + QString::fromUtf8(name);
            QList<QByteArray> own{anankeSettings().value(digestKey).toByteArray()};
            // Release 29 wrote the speaker-only presets with the input lowered.
            if (variant == 1 && index == customIndex) own << anankeSettings().value("audio/customLenovoPresetDigest").toByteArray();
            else if (variant == 1) own << ananke::presetDigest(presetDocument(index, custom, correction.previousAttenuation, 1));
            own.removeAll(QByteArray());
            const auto stored = ananke::storeManagedPreset(file.fileName(), document, own);
            if (stored == ananke::PresetStore::ChangedOutside)
                return std::optional<QString>(tr("%1 was changed outside Ananke; rename it in Easy Effects to keep it").arg(QString::fromUtf8(name)));
            if (stored == ananke::PresetStore::Failed) return std::optional<QString>(tr("Could not save the speaker preset"));
            anankeSettings().setValue(digestKey, ananke::presetDigest(document));
        } else if (index == customIndex) {
            const QString digestKey = "audio/customPresetDigest";
            const auto stored = ananke::storeCustomPreset(file.fileName(), document, anankeSettings().value(digestKey).toByteArray());
            if (stored == ananke::PresetStore::ChangedOutside)
                return std::optional<QString>(tr("Ananke Custom was changed outside Ananke; rename it in Easy Effects to keep it"));
            if (stored == ananke::PresetStore::Failed) return std::optional<QString>(tr("Could not save the custom preset"));
            anankeSettings().setValue(digestKey, ananke::presetDigest(document));
        } else if (file.open(QIODevice::WriteOnly | QIODevice::NewOnly)) {
            const bool written = file.write(document) == document.size() && file.flush();
            file.close();
            if (!written) {
                file.remove();
                return std::optional<QString>(tr("Could not save the Ananke preset"));
            }
        } else if (!file.open(QIODevice::ReadOnly) || file.read(document.size() + 1) != document) {
            return std::optional<QString>(tr("The Ananke preset name is already in use or could not be saved"));
        }
        return std::nullopt;
    };
    if (const auto error = store(mode)) return {previous, *error, previousMode};
    if (mode > 0) {
        if (const auto error = store(0)) return {previous, *error, previousMode};
    }
    // The filter is tuned for the built-in speakers only: it is loaded now
    // only while they play, and Easy Effects switches by route afterwards.
    QByteArray name = presetName(index, mode);
    if (speakers) {
        if (!QDir().mkpath(autoload)) return {previous, tr("Could not create the Easy Effects autoload folder"), previousMode};
        if (const auto error = writeAutoload(autoload, speakers->sink, speakers->description, speakers->speakerRoute, name);
            !error.isEmpty())
            return {previous, error, previousMode};
        for (const auto& route : speakers->otherRoutes)
            if (const auto error = writeAutoload(autoload, speakers->sink, speakers->description, route, presetName(index, 0));
                !error.isEmpty())
                return {previous, error, previousMode};
    }
    if (QDir().mkpath(autoload)) {
        if (const auto error = writeOtherRules(autoload, sinks, presetName(index, 0)); !error.isEmpty())
            return {previous, error, previousMode};
    }
    const bool onSpeakers = onBuiltinSpeakers(speakers);
    if (!onSpeakers) name = presetName(index, 0);
    if (mode > 0 && !speakers) mode = 0;
    const auto loaded = effectsRequest(socket, "load_preset:output:" + name + "\n" + readPreset);
    if (loaded != name) return {-1, tr("Easy Effects did not confirm the output preset"), 0};
    return {index, tr("Output preset confirmed by Easy Effects"), mode, mode > 0 && !onSpeakers};
}

void AudioControl::start(Operation operation, int value, const QString& outputName) {
    if (demo_ || busy_) return;
    busy_ = true;
    writing_ = operation != Operation::Read;
    if (writing_) status_.clear();
    watcher_.setFuture(QtConcurrent::run(&AudioControl::query, operation, value, state_.id, outputName));
    emit changed();
}

AudioControl::State AudioControl::query(Operation operation, int value, QString expectedId, QString outputName) {
    static const QRegularExpression idPattern("^id ([0-9]+), type PipeWire:Interface:Node");
    static const QRegularExpression labelPattern("node\\.description = \"([^\"\\n]+)\"");
    static const QRegularExpression namePattern("node\\.name = \"([^\"\\n]+)\"");
    static const QRegularExpression volumePattern("^Volume: ([0-9]+(?:\\.[0-9]+)?)(?: \\[MUTED\\])?");
    State result;
    result.outputs = availableOutputs();
    auto info = command({"inspect", "@DEFAULT_AUDIO_SINK@"});
    if (!info) return result;
    const auto present = [&outputName](const QVariant& entry) { return entry.toMap().value("name") == outputName; };
    bool wrote = false;
    if (operation == Operation::Output && idPattern.match(*info).captured(1) == expectedId &&
        std::ranges::any_of(result.outputs, present)) {
        wrote = command({"set-default-sink", outputName}, pactl).has_value();
        if (wrote) {
            for (int attempt = 0; attempt < 5; ++attempt) {
                info = command({"inspect", "@DEFAULT_AUDIO_SINK@"});
                if (info && namePattern.match(*info).captured(1) == outputName) break;
                QThread::msleep(60);
            }
        }
    }
    if (!info) return result;
    result.id = idPattern.match(*info).captured(1);
    if (result.id.isEmpty()) return result;
    result.output = labelPattern.match(*info).captured(1);
    result.name = namePattern.match(*info).captured(1);
    if (result.id == expectedId && operation == Operation::Volume)
        wrote = command({"set-volume", result.id, QString::number(value) + "%"}).has_value();
    if (result.id == expectedId && operation == Operation::Mute)
        wrote = command({"set-mute", result.id, QString::number(value)}).has_value();
    const auto current = command({"get-volume", result.id});
    if (!current) return result;
    const auto matched = volumePattern.match(*current);
    if (!matched.hasMatch()) return result;
    result.volume = int(std::lround(matched.captured(1).toDouble() * 100));
    result.muted = current->contains("[MUTED]");
    result.confirmed = wrote && (operation == Operation::Output ? result.name == outputName :
                                 operation == Operation::Volume ? result.volume == value : result.muted == bool(value));
    return result;
}

QVariantList AudioControl::presetGains() const {
    QVariantList all;
    for (const auto& preset : presets) {
        QVariantList gains;
        for (int gain : preset.gain) gains.append(gain);
        all.append(QVariant(gains));
    }
    return all;
}

QVariantList AudioControl::presetPeaks() const {
    QVariantList peaks;
    for (const auto& preset : presets) peaks.append(ananke::eqPeak(preset.gain));
    return peaks;
}

int AudioControl::inputGain() const { return ananke::eqInputGain; }

QVariantList AudioControl::presetCurve(int index, int points) const {
    if (index == customIndex) return curveFor(fromGains(custom_), points);
    QVariantList curve;
    if (index < 0 || index >= int(presets.size()) || points < 2 || points > 2000) return curve;
    // Same horizontal scale as Ananke Windows: each band sits at the centre
    // of its column, 31.25 Hz doubled once per column.
    const int columns = int(ananke::eqBands.size());
    for (int k = 0; k < points; ++k) {
        const double position = double(k) / (points - 1) * columns;
        curve.append(ananke::eqResponse(presets[index].gain, 31.25 * std::pow(2.0, position - 0.5)));
    }
    return curve;
}
