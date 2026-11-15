#include "audio_control.hpp"
#include "equaliser.hpp"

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

QByteArray presetDocument(int index) {
    QJsonObject output{{"blocklist", QJsonArray{}}, {"plugins_order", QJsonArray{}}};
    if (index != 0) {
        constexpr auto& frequencies = ananke::eqBands;
        QJsonObject bands;
        for (size_t band = 0; band < frequencies.size(); ++band) {
            bands.insert("band" + QString::number(band), QJsonObject{
                {"frequency", frequencies[band]}, {"gain", presets[index].gain[band]},
                {"q", 1.4}, {"type", "Bell"}, {"mode", "RLC (BT)"}, {"slope", "x1"},
            });
        }
        output["plugins_order"] = QJsonArray{"equalizer#0"};
        output["equalizer#0"] = QJsonObject{
            {"input-gain", ananke::eqInputGain}, {"mode", "IIR"}, {"split-channels", false},
            {"num-bands", int(frequencies.size())}, {"left", bands}, {"right", bands},
        };
    }
    return QJsonDocument(QJsonObject{{"output", output}}).toJson();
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

int presetIndex(const QByteArray& name) {
    for (size_t index = 0; index < presets.size(); ++index)
        if (name == presets[index].name) return int(index);
    return -1;
}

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

AudioControl::AudioControl(bool demo) : demo_(demo) {
    if (demo_) state_ = {"", 35, false, "Built-in speakers", true, "speakers",
                       {QVariantMap{{"name", "speakers"}, {"label", "Built-in speakers"}}}};
    // The demo shows a preset curve, as the Windows screenshots do.
    if (demo_) preset_ = 1;
    connect(&watcher_, &QFutureWatcher<State>::finished, this, [this] {
        state_ = watcher_.result();
        if (!writing_ && effectsAvailable()) {
            effectsWatcher_.setFuture(QtConcurrent::run(&AudioControl::queryEffects, -1));
            return;
        }
        busy_ = false;
        if (writing_ && !state_.confirmed) status_ = tr("The audio change was not confirmed");
        emit changed();
    });
    connect(&effectsWatcher_, &QFutureWatcher<EffectsState>::finished, this, [this] {
        const auto result = effectsWatcher_.result();
        preset_ = result.preset;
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
    if (demo_ || busy_ || !effectsAvailable() || index < 0 || index >= int(presets.size())) return;
    busy_ = true;
    status_.clear();
    effectsWatcher_.setFuture(QtConcurrent::run(&AudioControl::queryEffects, index));
    emit changed();
}

AudioControl::EffectsState AudioControl::queryEffects(int index) {
    QLocalSocket socket;
    if (!connectEffects(socket) && index >= 0) {
        if (!QProcess::startDetached(effects, {"--service-mode", "--hide-window"}))
            return {-1, tr("Easy Effects could not be started")};
        for (int attempt = 0; attempt < 15 && socket.state() != QLocalSocket::ConnectedState; ++attempt) {
            socket.abort();
            QThread::msleep(100);
            connectEffects(socket);
        }
    }
    if (socket.state() != QLocalSocket::ConnectedState)
        return {-1, index < 0 ? QString{} : tr("Easy Effects preset service is unavailable")};
    const auto current = effectsRequest(socket, readPreset);
    const auto bypass = effectsRequest(socket, "get_global_bypass\n");
    if (bypass == QByteArray("1"))
        return {-1, tr("Turn off global bypass in Easy Effects to use an output preset")};
    if (!current || bypass != QByteArray("2"))
        return {-1, tr("Easy Effects preset state could not be read")};
    const int previous = presetIndex(*current);
    if (index < 0) return {previous, {}};

    const auto config = QStandardPaths::writableLocation(QStandardPaths::GenericConfigLocation);
    const auto data = QStandardPaths::writableLocation(QStandardPaths::GenericDataLocation);
    if (config.isEmpty() || data.isEmpty()) return {previous, tr("Easy Effects profile folders are unavailable")};
    const QSettings settings(config + "/easyeffects/db/easyeffectsrc", QSettings::IniFormat);
    if (settings.contains("StreamOutputs/blocklist"))
        return {previous, tr("Load presets from Easy Effects to manage your output exclusion list")};

    const auto directory = data + "/easyeffects/output";
    if (!QDir().mkpath(directory)) return {previous, tr("Could not create the Easy Effects preset folder")};
    const QByteArray name = presets[index].name;
    const auto document = presetDocument(index);
    QFile file(directory + "/" + QString::fromUtf8(name) + ".json");
    if (file.open(QIODevice::WriteOnly | QIODevice::NewOnly)) {
        const bool written = file.write(document) == document.size() && file.flush();
        file.close();
        if (!written) {
            file.remove();
            return {previous, tr("Could not save the Ananke preset")};
        }
    } else if (!file.open(QIODevice::ReadOnly) || file.read(document.size() + 1) != document) {
        return {previous, tr("The Ananke preset name is already in use or could not be saved")};
    }

    const auto loaded = effectsRequest(socket, "load_preset:output:" + name + "\n" + readPreset);
    if (loaded != name) return {-1, tr("Easy Effects did not confirm the output preset")};
    return {index, tr("Output preset confirmed by Easy Effects")};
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
