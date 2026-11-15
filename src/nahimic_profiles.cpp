#include "nahimic_profiles.hpp"

#include <cmath>

namespace ananke {

double qForOctaves(double octaves) {
    const double span = std::pow(2.0, octaves);
    return std::sqrt(span) / (span - 1);
}

double compressorMakeup(double thresholdDb, double referenceDb, double ratio) {
    return referenceDb > thresholdDb ? (referenceDb - thresholdDb) * (1 - 1 / ratio) : 0;
}

QJsonObject nahimicEqualizer(const NahimicProfile& profile) {
    const double voiceHz = std::sqrt(nahimicVoiceLowHz * nahimicVoiceHighHz);
    const double voiceOctaves = std::log2(nahimicVoiceHighHz / nahimicVoiceLowHz);
    const struct { double hz, gain, q; const char* type; } bands[] = {
        {nahimicBassHz, profile.bassDb, qForOctaves(nahimicBassOctaves), "Bell"},
        {nahimicTrebleHz, profile.trebleDb, 0.707, "Hi-shelf"},
        {voiceHz, profile.voiceDb, qForOctaves(voiceOctaves), "Bell"},
    };
    QJsonObject channel;
    for (int i = 0; i < 3; ++i)
        channel.insert("band" + QString::number(i), QJsonObject{
            {"frequency", bands[i].hz}, {"gain", bands[i].gain}, {"q", bands[i].q},
            {"type", bands[i].type}, {"mode", "RLC (BT)"}, {"slope", "x1"},
        });
    return {{"input-gain", 0.0}, {"output-gain", 0.0}, {"mode", "IIR"}, {"split-channels", false},
            {"num-bands", 3}, {"left", channel}, {"right", channel}};
}

std::optional<QJsonObject> nahimicCompressor(const NahimicProfile& profile) {
    if (!profile.compressor) return {};
    const double threshold = -36, reference = -12, ratio = 1 / 0.5;
    const double makeup = compressorMakeup(threshold, reference, ratio);
    auto band = [&](double releaseMs) {
        return QJsonObject{
            {"compressor-enable", true}, {"solo", false}, {"mute", false},
            {"attack-threshold", threshold}, {"attack-time", 20.0}, {"release-time", releaseMs},
            {"release-threshold", -80.01}, {"ratio", ratio}, {"knee", -6.0}, {"makeup", makeup},
            {"compression-mode", "Downward"}, {"sidechain-type", "Internal"}, {"sidechain-mode", "RMS"},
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
