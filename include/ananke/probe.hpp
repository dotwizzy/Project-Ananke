#pragma once
#include <filesystem>
#include <string>
#include <vector>
#include <optional>
namespace ananke {
struct Reading {
    std::string name, value, unit, source;
};
struct Capability {
    std::string id, title, status, reason;
};
struct FirmwareLimit {
    std::string id, unit, source;
    long long minimum{}, maximum{}, step{};
    std::optional<long long> current;
    std::optional<long long> factory;
};
struct ChargeModes {
    std::vector<std::string> choices;
    std::string current;
};
std::optional<ChargeModes> parseChargeTypes(const std::string& text);
// HDR static metadata from the CTA-861 extension of an EDID: the panel's
// declared luminance in cd/m2 and the transfer functions it accepts.
struct HdrStaticMetadata {
    std::optional<double> maxNits, frameAverageNits, minNits;
    bool pq{}, hlg{};
};
std::optional<HdrStaticMetadata> parseEdidHdr(const std::string& edid);
struct Snapshot {
    std::string vendor, model, bios, system, profile, mode;
    bool targetHardware{};
    std::vector<std::string> profileChoices;
    std::vector<Reading> readings;
    std::vector<Capability> capabilities;
    std::vector<FirmwareLimit> firmwareLimits;
    std::optional<ChargeModes> chargeModes;
    std::string json() const;
};
class Probe {
public:
    explicit Probe(std::filesystem::path root = "/");
    Snapshot read() const;
private:
    std::filesystem::path root_;
    std::filesystem::path path(const std::string& relative) const;
    std::optional<std::string> readText(const std::string& relative) const;
    std::optional<std::string> readBinary(const std::string& relative, std::size_t limit) const;
    std::vector<std::filesystem::path> entries(const std::string& relative) const;
};
Snapshot demoSnapshot();
}
