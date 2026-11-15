#include "performance_control.hpp"

#include "ananke/probe.hpp"

#include <algorithm>
#include <cerrno>
#include <charconv>
#include <fcntl.h>
#include <fstream>
#include <sstream>
#include <ranges>
#include <unistd.h>
#include <vector>

namespace ananke {
namespace {
namespace fs = std::filesystem;

std::string readLine(const fs::path& path) {
    std::ifstream file(path);
    char line[256]{};
    return file.getline(line, sizeof line) ? std::string(line) : std::string{};
}

bool writeLine(const fs::path& path, std::string_view value) {
    const int fd = open(path.c_str(), O_WRONLY | O_CLOEXEC | O_NOFOLLOW);
    if (fd < 0) return false;
    const auto line = std::string(value) + '\n';
    ssize_t count;
    do { count = write(fd, line.data(), line.size()); } while (count < 0 && errno == EINTR);
    const auto closed = close(fd);
    return count == static_cast<ssize_t>(line.size()) && closed == 0;
}

std::optional<fs::path> gamezone(const fs::path& root) {
    const auto dmi = root / "sys/class/dmi/id";
    if (readLine(dmi / "sys_vendor") != "LENOVO" || readLine(dmi / "product_name") != "83M0")
        return {};
    std::optional<fs::path> result;
    std::error_code error;
    for (fs::directory_iterator entry(root / "sys/class/platform-profile", error), end;
         !error && entry != end; entry.increment(error)) {
        if (readLine(entry->path() / "name") != "lenovo-wmi-gamezone") continue;
        if (result) return {};
        result = entry->path();
    }
    return error ? std::nullopt : result;
}

bool onMains(const Snapshot& snapshot) {
    return std::ranges::any_of(snapshot.readings, [](const Reading& reading) {
        return reading.name == "Alimentazione esterna" && reading.value == "online";
    });
}

std::optional<int> number(const fs::path& path) {
    const auto text = readLine(path);
    int value = 0;
    const auto [end, error] = std::from_chars(text.data(), text.data() + text.size(), value);
    if (error != std::errc{} || end != text.data() + text.size()) return {};
    return value;
}

const FirmwareLimit* findLimit(const Snapshot& snapshot, const std::string& id) {
    const auto found = std::ranges::find(snapshot.firmwareLimits, id, &FirmwareLimit::id);
    return found == snapshot.firmwareLimits.end() ? nullptr : &*found;
}
}

PerformanceControl::PerformanceControl(fs::path root, Writer writer)
    : root_(std::move(root)), writer_(writer ? std::move(writer) : writeLine) {}

bool PerformanceControl::profileSupported(std::string_view profile) {
    return profile == "low-power" || profile == "balanced" || profile == "performance" ||
           profile == "max-power" || profile == "custom";
}

bool PerformanceControl::limitSupported(std::string_view id) {
    return id == "ppt_pl1_spl" || id == "ppt_pl2_sppt" || id == "cpu_temp" || id == "gpu_temp";
}

PerformanceResult PerformanceControl::setProfile(std::string_view expected, std::string_view requested) const {
    const auto base = gamezone(root_);
    if (!base || !profileSupported(expected) || !profileSupported(requested))
        return PerformanceResult::Unavailable;
    std::istringstream choices(readLine(*base / "choices"));
    std::string choice;
    while (choices >> choice && choice != requested) {}
    if (choice != requested) return PerformanceResult::Unavailable;
    if (requested != "low-power" && requested != "balanced" && !onMains(Probe(root_).read()))
        return PerformanceResult::Unavailable;
    const auto path = *base / "profile";
    if (readLine(path) != expected) return PerformanceResult::StateChanged;
    if (expected == requested) return PerformanceResult::Confirmed;
    if (writer_(path, requested) && readLine(path) == requested) return PerformanceResult::Confirmed;
    return PerformanceResult::WriteFailed;
}

PerformanceResult PerformanceControl::setLimits(const LimitValues& expected, const LimitValues& requested) const {
    const auto base = gamezone(root_);
    if (!base || expected.empty() || expected.size() != requested.size()) return PerformanceResult::Unavailable;
    if (readLine(*base / "profile") != "custom") return PerformanceResult::StateChanged;
    const auto snapshot = Probe(root_).read();
    if (!onMains(snapshot)) return PerformanceResult::Unavailable;

    std::vector<const FirmwareLimit*> changes;
    for (const auto& [id, value] : requested) {
        const auto* limit = findLimit(snapshot, id);
        if (!limitSupported(id) || !expected.contains(id) || !limit || !limit->current ||
            value < limit->minimum || value > limit->maximum || (value - limit->minimum) % limit->step)
            return PerformanceResult::Unavailable;
        if (*limit->current != expected.at(id)) return PerformanceResult::StateChanged;
        if (*limit->current != value) changes.push_back(limit);
    }
    const auto planned = [&](const std::string& id) -> std::optional<long long> {
        if (requested.contains(id)) return requested.at(id);
        if (const auto* limit = findLimit(snapshot, id)) return limit->current;
        return {};
    };
    const auto sustained = planned("ppt_pl1_spl");
    const auto boost = planned("ppt_pl2_sppt");
    if ((requested.contains("ppt_pl1_spl") || requested.contains("ppt_pl2_sppt")) &&
        (!sustained || !boost || *sustained > *boost))
        return PerformanceResult::Unavailable;
    if (requested.contains("ppt_pl1_spl") && requested.contains("ppt_pl2_sppt") &&
        requested.at("ppt_pl1_spl") > expected.at("ppt_pl2_sppt")) {
        const auto boostFirst = std::ranges::find(changes, "ppt_pl2_sppt", &FirmwareLimit::id);
        if (boostFirst != changes.end()) std::rotate(changes.begin(), boostFirst, boostFirst + 1);
    }

    const auto currentPath = [&](const FirmwareLimit* limit) { return root_ / limit->source / "current_value"; };
    const auto custom = [&] { return readLine(*base / "profile") == "custom"; };
    const auto writeChecked = [&](const FirmwareLimit* limit, int value) {
        const auto path = currentPath(limit);
        const auto text = std::to_string(value);
        return writer_(path, text) && readLine(path) == text;
    };
    std::vector<const FirmwareLimit*> attempted;
    for (const auto* limit : changes) {
        if (!custom() || readLine(currentPath(limit)) != std::to_string(expected.at(limit->id))) break;
        attempted.push_back(limit);
        if (!writeChecked(limit, requested.at(limit->id))) break;
    }
    if (custom() && attempted.size() == changes.size() &&
        std::ranges::all_of(changes, [&](auto* limit) {
            return readLine(currentPath(limit)) == std::to_string(requested.at(limit->id));
        })) return PerformanceResult::Confirmed;

    if (!custom()) return PerformanceResult::StateChanged;
    bool restored = true;
    for (auto* limit : attempted | std::views::reverse) {
        if (!custom()) return PerformanceResult::StateChanged;
        const auto current = readLine(currentPath(limit));
        if (current == std::to_string(expected.at(limit->id))) continue;
        if (current != std::to_string(requested.at(limit->id)) ||
            !writeChecked(limit, expected.at(limit->id))) restored = false;
    }
    return restored ? PerformanceResult::WriteFailed : PerformanceResult::RestoreFailed;
}

bool PerformanceControl::fanOverrideAllowed() const {
    const auto base = gamezone(root_);
    return base && readLine(*base / "profile") == "custom" &&
           readLine(root_ / "sys/class/power_supply/ADP0/online") == "1";
}

std::optional<FanOverride> PerformanceControl::startFanOverride() const {
    if (!fanOverrideAllowed()) return {};
    FanOverride state;
    std::error_code error;
    for (fs::directory_iterator entry(root_ / "sys/class/hwmon", error), end;
         !error && entry != end; entry.increment(error)) {
        if (readLine(entry->path() / "name") != "lenovo_wmi_other") continue;
        if (!state.device.empty()) return {};
        state.device = entry->path();
    }
    if (error || state.device.empty()) return {};
    for (std::size_t i = 0; i < state.targets.size(); ++i) {
        const auto prefix = "fan" + std::to_string(i + 1);
        const auto minimum = number(state.device / (prefix + "_min"));
        const auto maximum = number(state.device / (prefix + "_max"));
        const auto step = number(state.device / (prefix + "_div"));
        if (!minimum || !maximum || !step || *minimum <= 0 || *maximum < *minimum ||
            *maximum > 20000 || *step <= 0 || number(state.device / (prefix + "_target")) != 0)
            return {};
        state.targets[i] = *maximum / *step * *step;
        if (state.targets[i] < *minimum) return {};
    }
    FanOverride owned{state.device};
    for (std::size_t i = 0; i < state.targets.size(); ++i) {
        const auto target = state.device / ("fan" + std::to_string(i + 1) + "_target");
        if (!fanOverrideAllowed() || number(target) != 0) {
            return restoreFanAuto(owned) ? std::nullopt : std::optional(owned);
        }
        owned.targets[i] = state.targets[i];
        if (!writer_(target, std::to_string(state.targets[i])) || number(target) != state.targets[i]) {
            return restoreFanAuto(owned) ? std::nullopt : std::optional(owned);
        }
    }
    state.confirmed = true;
    return state;
}

bool PerformanceControl::restoreFanAuto(const FanOverride& state) const {
    if (readLine(state.device / "name") != "lenovo_wmi_other") return false;
    bool restored = true;
    for (std::size_t i = 0; i < state.targets.size(); ++i) {
        if (state.targets[i] == 0) continue;
        const auto path = state.device / ("fan" + std::to_string(i + 1) + "_target");
        const auto current = number(path);
        // Another owner may have set a different target in the meantime.
        if (current == state.targets[i] && (!writer_(path, "0") || number(path) != 0)) restored = false;
        if (!current) restored = false;
    }
    return restored;
}

}
