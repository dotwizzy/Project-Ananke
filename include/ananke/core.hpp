#pragma once
#include <array>
#include <chrono>
#include <cstdint>
#include <map>
#include <optional>
#include <span>
#include <string>
#include <vector>

namespace ananke {
enum class Profile { Quiet, Balanced, Performance, Extreme, Custom };
int wire(Profile profile);
std::optional<Profile> fromWire(int value);
std::string profileName(Profile profile);
struct Limit {
    int minimum{}, maximum{}, step{};
    std::vector<int> choices;
    bool accepts(int value) const;
};
struct Validation { bool ok; std::string reason; };
Validation validateCurve(std::span<const int> levels, int ceiling);
// Caller supplies steady-clock time. Invalid sensors while Custom is active
// request immediate stock-mode recovery, never an assumed safe temperature.
class ThermalGuard {
public:
    using Time = std::chrono::steady_clock::time_point;
    bool observe(std::optional<double> cpuC, Profile profile, Time now);
    void recoveryFailed();
private:
    std::optional<Time> hotSince_;
    std::optional<Time> lastTime_;
    bool fired_{};
};
struct LightingProfile {
    int slot{}, effect{11}, speed{2}, direction{4}, colourMode{};
    std::string name;
    std::vector<std::uint32_t> colours;
    std::map<std::string, std::string> extra;
};
std::vector<LightingProfile> parseLighting(const std::string& text);
std::string serializeLighting(const std::vector<LightingProfile>& profiles);
Validation validateLighting(const LightingProfile& p);
using SpectrumReport = std::array<std::uint8_t, 960>;
SpectrumReport spectrumQuery(std::uint8_t opcode, int slot = -1);
bool matchesSpectrumReply(std::span<const std::uint8_t> reply, std::uint8_t opcode, int slot = -1);
std::string trim(std::string value);
std::string jsonString(const std::string& value);
} // namespace ananke
