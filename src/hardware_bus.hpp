#pragma once

#include <string_view>

namespace ananke {

enum class ChargeMode : unsigned { Standard = 0, Conservation = 1, Rapid = 2 };

constexpr std::string_view chargeModeName(ChargeMode mode) {
    switch (mode) {
    case ChargeMode::Standard: return "Standard";
    case ChargeMode::Conservation: return "Long_Life";
    case ChargeMode::Rapid: return "Fast";
    }
    return {};
}

inline constexpr auto hardwareServiceName = "io.github.dotwizzy.AnankeLinux.Hardware";
inline constexpr auto hardwareObjectPath = "/io/github/dotwizzy/AnankeLinux/Hardware";
inline constexpr auto hardwareInterface = "io.github.dotwizzy.AnankeLinux.Hardware1";
inline constexpr auto setChargeModeMethod = "SetChargeMode";
inline constexpr auto setFnLockMethod = "SetFnLock";
inline constexpr auto hardwareErrorPrefix = "io.github.dotwizzy.AnankeLinux.Hardware.Error.";

}
