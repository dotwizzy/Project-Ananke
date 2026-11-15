#pragma once

#include <QByteArray>

#include <array>

namespace ananke {

// Easy Effects output presets written by Ananke. Speaker modes: 0 off,
// 1 Lenovo's factory filter only, 2.. the filter plus a Nahimic profile
// rebuilt from Lenovo's declared values (nahimic_profiles.hpp).
inline constexpr auto speakerKernelName = "Ananke Lenovo speakers";
inline constexpr int speakerModeCount = 6;

// Chain: convolver#0 (factory filter) -> equalizer#1 (profile) ->
// multiband_compressor#0 (Movie, Calls) -> equalizer#0 (Ananke preset) ->
// limiter#0 at -1 dBFS. Without the filter only equalizer#0 remains.
// correctionAttenuation is negative without the filter.
QByteArray presetDocument(const std::array<int, 10>& gains, double inputGain, bool empty, int correctionAttenuation, int mode);
// Preset index in eqPresets, or eqPresets.size() for the custom curve.
QByteArray presetDocument(int index, const std::array<int, 10>& custom, int correctionAttenuation, int mode);
// "<preset>", "<preset> + Lenovo speakers" or "<preset> + Lenovo <profile>".
QByteArray presetName(int index, int mode);

}  // namespace ananke
