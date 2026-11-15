#pragma once

#include <QJsonObject>
#include <QString>

#include <array>
#include <optional>

namespace ananke {

// Nahimic's four profiles rebuilt only from the values the Lenovo driver
// files declare (AudioProfiles/*.nsx, Global.nsx and the 17AA3DFA device
// file). Measuring Nahimic on Windows failed: loopback records before it.
// Left out because no file declares them: the treble boost (its frequency
// and bandwidth are internal to the driver), the compressor's attack, pre
// and output gain, and Nahimic's spectral attenuator. Easy Effects keeps its
// own defaults where Ananke declares nothing.
struct NahimicProfile {
    const char* name;
    double bassDb;                 // BassBoostGainDB, 0 when off
    double trebleDb;               // TrebleBoostGainDB, declared but not applied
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

// Q of a bell filter spanning the given bandwidth in octaves.
double qForOctaves(double octaves);

// Easy Effects equalizer#1: bass bell and voice bell.
QJsonObject nahimicEqualizer(const NahimicProfile& profile);

// Easy Effects multiband_compressor#0 for the profiles that compress:
// two bands (CompressorBandNbr) split at 200 Hz, threshold -36 dB, ratio 2
// (Rate 0.5 read as output slope), release 150 / 50 ms. No makeup gain:
// ReferenceDB has no declared meaning, so nothing is raised.
std::optional<QJsonObject> nahimicCompressor(const NahimicProfile& profile);

}  // namespace ananke
