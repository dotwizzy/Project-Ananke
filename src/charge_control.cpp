#include "charge_control.hpp"
#include "ananke/probe.hpp"

#include <algorithm>
#include <cerrno>
#include <fcntl.h>
#include <fstream>
#include <string>
#include <unistd.h>
#include <utility>

namespace ananke {
namespace fs = std::filesystem;

namespace {

std::string readLine(const fs::path& path) {
    std::ifstream file(path);
    char buffer[256]{};
    if (!file.getline(buffer, sizeof buffer)) return {};
    return buffer;
}

bool writeMode(const fs::path& path, std::string_view mode) {
    const int fd = open(path.c_str(), O_WRONLY | O_CLOEXEC | O_NOFOLLOW);
    if (fd < 0) return false;
    const std::string line = std::string(mode) + '\n';
    ssize_t count;
    do {
        count = write(fd, line.data(), line.size());
    } while (count < 0 && errno == EINTR);
    const int closed = close(fd);
    return count == static_cast<ssize_t>(line.size()) && closed == 0;
}

std::optional<fs::path> batteryChargePath(const fs::path& root) {
    const auto dmi = root / "sys/class/dmi/id";
    if (readLine(dmi / "sys_vendor") != "LENOVO" ||
        readLine(dmi / "product_name") != "83M0") return {};

    std::optional<fs::path> battery;
    std::error_code error;
    for (fs::directory_iterator it(root / "sys/class/power_supply", error), end;
         !error && it != end; it.increment(error)) {
        const auto path = it->path();
        if (readLine(path / "type") != "Battery" || readLine(path / "present") == "0")
            continue;
        if (battery) return {};
        battery = path / "charge_types";
    }
    return error ? std::nullopt : battery;
}

}

std::optional<ChargeMode> chargeMode(unsigned value) {
    switch (value) {
    case 0: return ChargeMode::Standard;
    case 1: return ChargeMode::Conservation;
    case 2: return ChargeMode::Rapid;
    default: return {};
    }
}

ChargeControl::ChargeControl(fs::path root, Writer writer)
    : root_(std::move(root)), writer_(writer ? std::move(writer) : writeMode) {}

ChargeResult ChargeControl::setMode(ChargeMode expected, ChargeMode requested) const {
    if (expected != requested && expected != ChargeMode::Standard && requested != ChargeMode::Standard)
        return ChargeResult::Unavailable;
    const auto oldName = chargeModeName(expected);
    const auto newName = chargeModeName(requested);
    const auto path = batteryChargePath(root_);
    if (oldName.empty() || newName.empty() || !path) return ChargeResult::Unavailable;

    const auto before = parseChargeTypes(readLine(*path));
    if (!before || std::find(before->choices.begin(), before->choices.end(), newName) ==
                       before->choices.end()) return ChargeResult::Unavailable;
    if (before->current != oldName) return ChargeResult::StateChanged;
    if (expected == requested) return ChargeResult::Confirmed;

    const bool written = writer_(*path, newName);
    const auto after = parseChargeTypes(readLine(*path));
    if (!written) return ChargeResult::WriteFailed;
    if (!after || after->current != newName) return ChargeResult::ReadbackFailed;
    return ChargeResult::Confirmed;
}

}
