#pragma once
#include <array>
#include <cstdint>
#include <map>
#include <span>
#include <string>
#include <vector>

namespace ananke {
struct Validation { bool ok; std::string reason; };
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
