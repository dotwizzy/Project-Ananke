#include "effects_chain.hpp"
#include "equaliser.hpp"
#include "nahimic_profiles.hpp"

#include <QJsonArray>
#include <QJsonDocument>
#include <QJsonObject>
#include <QJsonParseError>
#include <QString>

namespace ananke {
namespace {
constexpr auto correctionSuffix = " + Lenovo speakers";
constexpr auto profilePrefix = " + Lenovo ";
static_assert(speakerModeCount == 2 + int(nahimicProfiles.size()));
}  // namespace

// An output chain with one ten-band equaliser, or none for Flat. With the
// Lenovo speaker correction the factory filter comes first, its input
// lowered by its own peak so it never raises the level, and a limiter at
// -1 dBFS without gain boost comes last as a safety net. A Nahimic profile
// (mode 2..) adds its equaliser and, for Movie and Calls, its compressor
// right after the filter.
QByteArray presetDocument(const std::array<int, 10>& gains, double inputGain, bool empty, int correctionAttenuation, int mode) {
    QJsonObject output{{"blocklist", QJsonArray{}}, {"plugins_order", QJsonArray{}}};
    QJsonArray order;
    if (correctionAttenuation >= 0) {
        order.append("convolver#0");
        output["convolver#0"] = QJsonObject{
            {"bypass", false}, {"input-gain", -double(correctionAttenuation)}, {"output-gain", 0.0},
            {"kernel-name", speakerKernelName}, {"ir-width", 100}, {"autogain", false}, {"dry", -100.0}, {"wet", 0.0},
        };
        if (mode >= 2 && mode < speakerModeCount) {
            const auto& profile = nahimicProfiles[mode - 2];
            order.append("equalizer#1");
            output["equalizer#1"] = nahimicEqualizer(profile);
            if (const auto compressor = nahimicCompressor(profile)) {
                order.append("multiband_compressor#0");
                output["multiband_compressor#0"] = *compressor;
            }
        }
    }
    if (!empty) {
        constexpr auto& frequencies = eqBands;
        QJsonObject bands;
        for (size_t band = 0; band < frequencies.size(); ++band) {
            bands.insert("band" + QString::number(band), QJsonObject{
                {"frequency", frequencies[band]}, {"gain", gains[band]},
                {"q", eqQuality}, {"type", "Bell"}, {"mode", "RLC (BT)"}, {"slope", "x1"},
            });
        }
        order.append("equalizer#0");
        output["equalizer#0"] = QJsonObject{
            {"input-gain", inputGain}, {"mode", "IIR"}, {"split-channels", false},
            {"num-bands", int(frequencies.size())}, {"left", bands}, {"right", bands},
        };
    }
    if (correctionAttenuation >= 0) {
        order.append("limiter#0");
        output["limiter#0"] = QJsonObject{
            {"bypass", false}, {"input-gain", 0.0}, {"output-gain", 0.0}, {"threshold", -1.0},
            {"gain-boost", false}, {"lookahead", 5.0}, {"attack", 5.0}, {"release", 5.0},
            {"stereo-link", 100.0}, {"alr", false}, {"sidechain-preamp", 0.0},
        };
    }
    output["plugins_order"] = order;
    return QJsonDocument(QJsonObject{{"output", output}}).toJson();
}

// correctionAttenuation is negative without the speaker correction.
QByteArray presetDocument(int index, const std::array<int, 10>& custom, int correctionAttenuation, int mode) {
    if (correctionAttenuation < 0) mode = 0;
    if (index == int(eqPresets.size())) {
        const double room = eqHeadroom(custom);
        return presetDocument(custom, room > 0 ? -room : 0.0, false, correctionAttenuation, mode);
    }
    return presetDocument(eqPresets[index].gain, eqInputGain, index == 0, correctionAttenuation, mode);
}

QByteArray presetName(int index, int mode) {
    const QByteArray base = index == int(eqPresets.size()) ? QByteArray(eqCustomName) : QByteArray(eqPresets[index].name);
    if (mode == 1) return base + correctionSuffix;
    if (mode >= 2 && mode < speakerModeCount) return base + profilePrefix + nahimicProfiles[mode - 2].name;
    return base;
}

std::pair<int, int> presetFromName(const QByteArray& name) {
    for (int index = 0; index <= int(eqPresets.size()); ++index)
        for (int mode = 0; mode < speakerModeCount; ++mode)
            if (name == presetName(index, mode)) return {index, mode};
    return {-1, 0};
}

std::optional<BuiltinSpeakers> builtinSpeakers(const QByteArray& pactlSinksJson) {
    std::optional<BuiltinSpeakers> found;
    for (const auto& item : QJsonDocument::fromJson(pactlSinksJson).array()) {
        const auto sink = item.toObject();
        if (sink["properties"].toObject()["device.api"].toString() != "alsa") continue;
        BuiltinSpeakers candidate{sink["name"].toString(), sink["description"].toString(), {}, {}, false};
        for (const auto& value : sink["ports"].toArray()) {
            const auto port = value.toObject();
            const auto route = port["description"].toString();
            if (route.isEmpty()) continue;
            if (port["name"].toString() == "analog-output-speaker") {
                candidate.speakerRoute = route;
                candidate.speakerActive = sink["active_port"].toString() == "analog-output-speaker";
            } else {
                candidate.otherRoutes << route;
            }
        }
        if (candidate.speakerRoute.isEmpty() || candidate.sink.isEmpty()) continue;
        if (found) return {};  // more than one: not sure which are built in
        found = candidate;
    }
    return found;
}

QList<OutputRoutes> otherOutputs(const QByteArray& pactlSinksJson) {
    QList<OutputRoutes> outputs;
    for (const auto& item : QJsonDocument::fromJson(pactlSinksJson).array()) {
        const auto sink = item.toObject();
        const auto api = sink["properties"].toObject()["device.api"].toString();
        if (api != "alsa" && api != "bluez5") continue;
        OutputRoutes output{sink["name"].toString(), sink["description"].toString(), {}};
        bool speaker = false;
        for (const auto& value : sink["ports"].toArray()) {
            const auto port = value.toObject();
            if (port["name"].toString() == "analog-output-speaker") speaker = true;
            const auto route = port["description"].toString();
            if (!route.isEmpty() && !output.routes.contains(route)) output.routes << route;
        }
        if (!speaker && !output.sink.isEmpty() && !output.routes.isEmpty()) outputs << output;
    }
    return outputs;
}

QString autoloadFileName(QString device, QString route) {
    device.replace('/', '_');
    route.replace('/', '_');
    return device + ':' + route + ".json";
}

QByteArray autoloadDocument(const QString& device, const QString& description, const QString& route,
                            const QByteArray& preset) {
    return QJsonDocument(QJsonObject{{"device", device}, {"device-description", description},
                                     {"device-profile", route}, {"preset-name", QString::fromUtf8(preset)}}).toJson();
}

bool autoloadOwned(const QByteArray& existing) {
    if (existing.isEmpty()) return true;
    QJsonParseError error;
    const auto document = QJsonDocument::fromJson(existing, &error);
    if (error.error != QJsonParseError::NoError || !document.isObject()) return false;
    return presetFromName(document["preset-name"].toString().toUtf8()).first >= 0;
}

}  // namespace ananke
