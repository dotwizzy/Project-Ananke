#pragma once

#include "ananke/core.hpp"

namespace ananke {

struct SpectrumState {
    int slot;
    int brightness;
};

enum class SpectrumSetting { Slot, Brightness };

struct SpectrumChange {
    SpectrumState state;
    bool confirmed;
};

SpectrumState readSpectrum();
std::vector<LightingProfile> readSpectrumProfiles();
int writeSpectrumProfiles(const std::vector<LightingProfile>& profiles);
bool validSpectrumValue(SpectrumSetting setting, int value);
SpectrumChange changeSpectrum(SpectrumSetting setting, int expected, int requested);

}
