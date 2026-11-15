#pragma once

#include <filesystem>
#include <array>
#include <functional>
#include <map>
#include <optional>
#include <string>
#include <string_view>

namespace ananke {

enum class PerformanceResult { Confirmed, Unavailable, StateChanged, WriteFailed, RestoreFailed };
using LimitValues = std::map<std::string, int>;

struct FanOverride {
    std::filesystem::path device;
    std::array<int, 2> targets{};
    bool confirmed = false;
};

class PerformanceControl {
public:
    using Writer = std::function<bool(const std::filesystem::path&, std::string_view)>;
    explicit PerformanceControl(std::filesystem::path root = "/", Writer writer = {});
    static bool profileSupported(std::string_view profile);
    static bool limitSupported(std::string_view id);
    PerformanceResult setProfile(std::string_view expected, std::string_view requested) const;
    PerformanceResult setLimits(const LimitValues& expected, const LimitValues& requested) const;
    std::optional<FanOverride> startFanOverride() const;
    bool restoreFanAuto(const FanOverride& state) const;
    bool fanOverrideAllowed() const;
private:
    std::filesystem::path root_;
    Writer writer_;
};

}
