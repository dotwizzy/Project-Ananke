#pragma once

#include <QJsonObject>
#include <QString>

#include <array>
#include <optional>

namespace ananke {

// Nahimic's four profiles rebuilt from the values the Lenovo driver files
// declare (AudioProfiles/*.nsx and the 17AA3DFA device file). Measuring
// Nahimic on Windows failed: loopback records before it. Assumptions are
// marked: the treble frequency is not declared anywhere.
struct NahimicProfile {
    const char* name;
    double bassDb;                 // BassBoostGainDB, 0 when off
    double trebleDb;               // TrebleBoostGainDB, 0 when off
    double voiceDb;                // VoiceBoostGainDB, 0 when off
    bool compressor;               // CompressorState
};

inline constexpr std::array<NahimicProfile, 4> nahimicProfiles{{
    {"Music", 6, 4, 0, false},
    {"Movie", 4, 0, 3, true},
    {"Gaming", 4, 3, 0, false},
    {"Calls", 2, 4, 3, true},
}};

inline constexpr double nahimicBassHz = 250;          // kSet_BassBoostFrequencyHz
inline constexpr double nahimicBassOctaves = 0.707;   // kSet_BassBoostBandWidthOctave
inline constexpr double nahimicVoiceLowHz = 500;      // kSet_VoiceBoostLowFreqHz
inline constexpr double nahimicVoiceHighHz = 4000;    // kSet_VoiceBoostHighFreqHz
inline constexpr double nahimicTrebleHz = 6000;       // assumption: not declared

// Q of a bell filter spanning the given bandwidth in octaves.
double qForOctaves(double octaves);

// Easy Effects equalizer#1: bass bell, treble high shelf, voice bell.
QJsonObject nahimicEqualizer(const NahimicProfile& profile);

// Easy Effects multiband_compressor#0 for the profiles that compress:
// two bands split at 200 Hz, threshold -36 dB, ratio 2 (Rate 0.5), release
// 150 / 50 ms, makeup bringing the -12 dB reference back to itself.
std::optional<QJsonObject> nahimicCompressor(const NahimicProfile& profile);

// Makeup gain that keeps a signal at reference level unchanged.
double compressorMakeup(double thresholdDb, double referenceDb, double ratio);

}  // namespace ananke
