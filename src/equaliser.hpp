#pragma once

#include <array>
#include <cstddef>

namespace ananke {

// The ten Easy Effects bands Ananke writes, one octave apart.
inline constexpr std::array<int, 10> eqBands{31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000};
inline constexpr double eqQuality = 1.4;
// Easy Effects input gain written with every non-flat preset, in dB.
inline constexpr int eqInputGain = -3;

struct EqPreset {
    const char* name;
    std::array<int, 10> gain;
};

// The output presets Ananke installs in Easy Effects. Flat writes an empty
// chain, so it carries no input gain either.
inline constexpr std::array<EqPreset, 4> eqPresets{{
    {"Ananke Flat", {}},
    {"Ananke Music", {0, 1, 2, 1, 0, 0, 0, 1, 1, 0}},
    {"Ananke Gaming", {0, -1, -2, -1, 0, 0, 1, 2, 1, 0}},
    {"Ananke Voice", {0, -2, -2, -1, 0, 1, 2, 1, 0, 0}},
}};

// Combined response of the ten peaking filters at f, in dB, using the RBJ
// cookbook peaking filter at 48 kHz as Ananke Windows does. Easy Effects
// runs its own bell implementation, so this is the preset's shape, not a
// measurement of the output.
double eqResponse(const std::array<int, 10>& gain, double frequency);

// Highest point of the curve between 20 Hz and 20 kHz, never below zero.
double eqPeak(const std::array<int, 10>& gain);

// Band gains the custom preset accepts, as in Ananke Windows.
inline constexpr int eqGainLimit = 12;
inline constexpr const char* eqCustomName = "Ananke Custom";

// How far the custom preset lowers its input so its loudest boost cannot
// clip: the curve's peak rounded up to half a dB, as Ananke Windows does.
double eqHeadroom(const std::array<int, 10>& gain);

}  // namespace ananke
