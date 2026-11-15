#include "nahimic_profiles.hpp"

#include <cmath>

namespace ananke {

double qForOctaves(double octaves) {
    const double span = std::pow(2.0, octaves);
    return std::sqrt(span) / (span - 1);
}

QJsonObject nahimicEqualizer(const NahimicProfile& profile) {
    const double voiceHz = std::sqrt(nahimicVoiceLowHz * nahimicVoiceHighHz);
    const double voiceOctaves = std::log2(nahimicVoiceHighHz / nahimicVoiceLowHz);
    const struct { double hz, gain, q; } bands[] = {
        {nahimicBassHz, profile.bassDb, qForOctaves(nahimicBassOctaves)},
        {voiceHz, profile.voiceDb, qForOctaves(voiceOctaves)},
    };
    QJsonObject channel;
    for (int i = 0; i < 2; ++i)
        channel.insert("band" + QString::number(i), QJsonObject{
            {"frequency", bands[i].hz}, {"gain", bands[i].gain}, {"q", bands[i].q},
            {"type", "Bell"}, {"mode", "RLC (BT)"}, {"slope", "x1"},
        });
    return {{"input-gain", 0.0}, {"output-gain", 0.0}, {"mode", "IIR"}, {"split-channels", false},
            {"num-bands", 2}, {"left", channel}, {"right", channel}};
}

std::optional<QJsonObject> nahimicCompressor(const NahimicProfile& profile) {
    if (!profile.compressor) return {};
    const double threshold = -36, ratio = 1 / 0.5;
    auto band = [&](double releaseMs) {
        return QJsonObject{
            {"compressor-enable", true}, {"solo", false}, {"mute", false},
            {"attack-threshold", threshold}, {"release-time", releaseMs}, {"ratio", ratio},
            {"makeup", 0.0}, {"compression-mode", "Downward"},
        };
    };
    QJsonObject low = band(150), high = band(50);
    high.insert("enable-band", true);
    high.insert("split-frequency", 200.0);
    QJsonObject compressor{{"bypass", false}, {"input-gain", 0.0}, {"output-gain", 0.0},
                           {"compressor-mode", "Modern"}, {"band0", low}, {"band1", high}};
    for (int n = 2; n < 8; ++n) compressor.insert("band" + QString::number(n), QJsonObject{{"enable-band", false}});
    return compressor;
}

}  // namespace ananke
