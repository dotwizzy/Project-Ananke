#pragma once

#include "hardware_bus.hpp"

#include <filesystem>
#include <functional>
#include <optional>
#include <string_view>

namespace ananke {

enum class ChargeResult { Confirmed, Unavailable, StateChanged, WriteFailed, ReadbackFailed };

std::optional<ChargeMode> chargeMode(unsigned value);

class ChargeControl {
public:
    using Writer = std::function<bool(const std::filesystem::path&, std::string_view)>;

    explicit ChargeControl(std::filesystem::path root = "/", Writer writer = {});
    ChargeResult setMode(ChargeMode expected, ChargeMode requested) const;

private:
    std::filesystem::path root_;
    Writer writer_;
};

}
