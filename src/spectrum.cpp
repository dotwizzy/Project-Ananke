#include "spectrum.hpp"

#include "ananke/core.hpp"

#include <algorithm>
#include <array>
#include <cerrno>
#include <chrono>
#include <filesystem>
#include <fstream>
#include <span>
#include <sstream>
#include <stdexcept>
#include <system_error>
#include <thread>
#include <vector>

#include <fcntl.h>
#include <linux/hidraw.h>
#include <linux/input.h>
#include <sys/file.h>
#include <sys/ioctl.h>
#include <unistd.h>

namespace ananke {
namespace {
namespace fs = std::filesystem;
constexpr std::uint8_t compatibility = 0xd1;
constexpr std::uint8_t activeSlot = 0xca;
constexpr std::uint8_t brightness = 0xcd;
constexpr std::uint8_t readEffect = 0xcc;
constexpr std::uint8_t writeEffect = 0xcb;

struct SlotEffect {
    LightingProfile profile;
    std::vector<std::uint16_t> zones;
};

SlotEffect parseEffect(std::span<const std::uint8_t> reply, int slot) {
    constexpr std::size_t colorCountOffset = 21;
    if (!matchesSpectrumReply(reply, readEffect, slot) || reply.size() <= colorCountOffset ||
        reply[5] != 1 || reply[6] != 1 || reply[7] != 1 || reply[8] != 6 ||
        reply[9] != 1 || reply[11] != 2 || reply[13] != 3 || reply[14] != 0 ||
        reply[15] != 4 || reply[17] != 5 || reply[19] != 6 || reply[20] != 0)
        throw std::runtime_error("Spectrum slot is not a supported single-layer profile");

    SlotEffect result;
    auto& profile = result.profile;
    profile.slot = slot;
    profile.name = "Slot " + std::to_string(slot);
    profile.effect = reply[10];
    profile.speed = reply[12];
    profile.direction = reply[16];
    profile.colourMode = reply[18];
    const auto colors = reply[colorCountOffset];
    std::size_t cursor = colorCountOffset + 1;
    if (colors > 64 || cursor + 3 * colors >= reply.size())
        throw std::runtime_error("Invalid Spectrum colour list");
    for (int i = 0; i < colors; ++i, cursor += 3)
        profile.colours.push_back((reply[cursor] << 16) | (reply[cursor + 1] << 8) | reply[cursor + 2]);
    const auto zones = reply[cursor++];
    if (!zones || cursor + 2 * zones > reply.size())
        throw std::runtime_error("Incomplete Spectrum zone list");
    for (int i = 0; i < zones; ++i, cursor += 2)
        result.zones.push_back(reply[cursor] | (reply[cursor + 1] << 8));
    if (!std::ranges::all_of(reply.subspan(cursor), [](auto byte) { return byte == 0; }) ||
        (reply[2] != cursor && reply[2] + 4u != cursor) || !validateLighting(profile).ok)
        throw std::runtime_error("Spectrum slot contains unsupported effect data");
    return result;
}

bool sameEffect(const LightingProfile& a, const LightingProfile& b) {
    return a.effect == b.effect && a.speed == b.speed && a.direction == b.direction &&
           a.colourMode == b.colourMode && a.colours == b.colours;
}

SpectrumReport encodeEffect(const LightingProfile& p, const std::vector<std::uint16_t>& zones, bool fullSize) {
    if (!validateLighting(p).ok || p.effect == 13 || zones.empty() ||
        23 + p.colours.size() * 3 + zones.size() * 2 >= 255)
        throw std::invalid_argument("Effect does not fit in the Spectrum slot");
    SpectrumReport result{};
    const std::array<int, 21> header{7, writeEffect, 0, 3, p.slot, 1, 1, 1, 6, 1,
                                   p.effect, 2, p.speed, 3, 0, 4, p.direction, 5, p.colourMode, 6, 0};
    std::ranges::copy(header, result.begin());
    std::size_t cursor = header.size();
    // Every count and offset fits a byte: the size check above keeps the
    // report under 255 bytes.
    const auto byte = [](auto value) { return static_cast<std::uint8_t>(value & 255); };
    result[cursor++] = byte(p.colours.size());
    for (auto rgb : p.colours) {
        result[cursor++] = byte(rgb >> 16);
        result[cursor++] = byte(rgb >> 8);
        result[cursor++] = byte(rgb);
    }
    result[cursor++] = byte(zones.size());
    for (auto zone : zones) {
        result[cursor++] = byte(zone);
        result[cursor++] = byte(zone >> 8);
    }
    result[2] = byte(fullSize ? cursor : cursor - 4);
    return result;
}

// Complete vendor collection from the Legion 83M0 descriptor: usage page
// FF89, usage 07, report ID 07, 959 bytes of feature data at 8 bits each.
constexpr std::array<std::uint8_t, 24> spectrumCollection{
    0x06, 0x89, 0xff, 0x09, 0x07, 0xa1, 0x01, 0x85, 0x07, 0x09, 0x01,
    0x15, 0x00, 0x26, 0xff, 0x00, 0x75, 0x08, 0x96, 0xbf, 0x03, 0xb1, 0x00, 0xc0
};

bool spectrumDescriptor(std::span<const std::uint8_t> descriptor) {
    return std::ranges::search(descriptor, spectrumCollection).begin() != descriptor.end();
}

fs::path findDevice() {
    std::error_code error;
    fs::path device;
    for (const auto& entry : fs::directory_iterator("/sys/class/hidraw", error)) {
        std::ifstream identity(entry.path() / "device/uevent");
        std::string line;
        while (std::getline(identity, line) && line != "HID_ID=0003:0000048D:0000C195") {}
        if (!identity) continue;

        std::ifstream file(entry.path() / "device/report_descriptor", std::ios::binary);
        std::vector<std::uint8_t> descriptor(HID_MAX_DESCRIPTOR_SIZE);
        file.read(reinterpret_cast<char*>(descriptor.data()), descriptor.size());
        descriptor.resize(file.gcount());
        if (!spectrumDescriptor(descriptor)) continue;
        if (!device.empty()) throw std::runtime_error("Multiple compatible Spectrum interfaces found");
        device = fs::path("/dev") / entry.path().filename();
    }
    if (device.empty()) throw std::runtime_error("Spectrum interface unavailable");
    return device;
}

class HidDevice {
public:
    explicit HidDevice(const fs::path& path) : fd_(open(path.c_str(), O_RDWR | O_CLOEXEC | O_NOFOLLOW)) {
        if (fd_ < 0) throw std::system_error(errno, std::generic_category(), "Open Spectrum interface");
    }
    ~HidDevice() { close(fd_); }
    HidDevice(const HidDevice&) = delete;
    HidDevice& operator=(const HidDevice&) = delete;

    void verifyAndLock() const {
        hidraw_devinfo identity{};
        int size = 0;
        hidraw_report_descriptor descriptor{};
        if (ioctl(fd_, HIDIOCGRAWINFO, &identity) < 0 || identity.bustype != BUS_USB ||
            static_cast<std::uint16_t>(identity.vendor) != 0x048d ||
            static_cast<std::uint16_t>(identity.product) != 0xc195 ||
            ioctl(fd_, HIDIOCGRDESCSIZE, &size) < 0 || size <= 0 || size > HID_MAX_DESCRIPTOR_SIZE)
            throw std::runtime_error("Spectrum interface changed during discovery");
        descriptor.size = size;
        if (ioctl(fd_, HIDIOCGRDESC, &descriptor) < 0 || descriptor.size != static_cast<unsigned>(size) ||
            !spectrumDescriptor(std::span(descriptor.value).first(size)))
            throw std::runtime_error("Spectrum descriptor changed during discovery");
        if (flock(fd_, LOCK_EX | LOCK_NB) < 0)
            throw std::system_error(errno, std::generic_category(), "Lock Spectrum interface");
    }

    std::vector<std::uint8_t> ask(std::uint8_t opcode, int slot = -1) const {
        auto request = spectrumQuery(opcode, slot);
        std::ostringstream observed;
        for (int attempt = 0; attempt < 6; ++attempt) {
            sendReport(request);
            SpectrumReport reply{};
            reply[0] = request[0];
            const int count = ioctl(fd_, HIDIOCGFEATURE(reply.size()), reply.data());
            if (count < 0)
                throw std::system_error(errno, std::generic_category(), "Read Spectrum reply");
            if (count <= static_cast<int>(reply.size()) &&
                matchesSpectrumReply(std::span(reply).first(count), opcode, slot))
                return {reply.begin(), reply.begin() + count};
            observed << (attempt == 0 ? "" : ", ") << std::dec << count << "B ["
                     << std::hex;
            for (int byte = 0; byte < std::min(count, 5); ++byte)
                observed << (byte == 0 ? "" : " ") << static_cast<unsigned>(reply[byte]);
            observed << ']';
        }
        std::ostringstream error;
        error << "Spectrum query 0x" << std::hex << static_cast<unsigned>(opcode)
              << " returned no matching reply: " << observed.str();
        throw std::runtime_error(error.str());
    }

    SpectrumState state() const {
        const auto slot = ask(activeSlot);
        const auto level = ask(brightness);
        return {slot[4], level[4]};
    }

    void set(SpectrumSetting setting, int value) const {
        SpectrumReport report{};
        report[0] = 7;
        report[1] = setting == SpectrumSetting::Slot ? 0xc8 : 0xce;
        report[2] = 0xc0;
        report[3] = 3;
        report[4] = static_cast<std::uint8_t>(value);
        sendReport(report);
    }

    SlotEffect effect(int slot) const { return parseEffect(ask(readEffect, slot), slot); }

    bool setEffect(const LightingProfile& profile, const std::vector<std::uint16_t>& zones) const {
        for (bool fullSize : {true, false}) {
            auto report = encodeEffect(profile, zones, fullSize);
            sendReport(report);
            std::this_thread::sleep_for(std::chrono::milliseconds(150));
            const auto observed = effect(profile.slot);
            if (sameEffect(observed.profile, profile) && observed.zones == zones) return true;
        }
        return false;
    }

private:
    void sendReport(SpectrumReport& report) const {
        if (ioctl(fd_, HIDIOCSFEATURE(report.size()), report.data()) < 0)
            throw std::system_error(errno, std::generic_category(), "Send Spectrum report");
    }

    int fd_;
};
}

SpectrumState readSpectrum() {
    const HidDevice device(findDevice());
    device.verifyAndLock();
    device.ask(compatibility);
    return device.state();
}

std::vector<LightingProfile> readSpectrumProfiles() {
    const HidDevice device(findDevice());
    device.verifyAndLock();
    device.ask(compatibility);
    std::vector<LightingProfile> profiles;
    for (int slot = 1; slot <= 6; ++slot) profiles.push_back(device.effect(slot).profile);
    return profiles;
}

int writeSpectrumProfiles(const std::vector<LightingProfile>& profiles) {
    const HidDevice device(findDevice());
    device.verifyAndLock();
    device.ask(compatibility);
    const int active = device.state().slot;
    std::vector<SlotEffect> originals;
    for (const auto& profile : profiles) {
        auto original = device.effect(profile.slot);
        (void)encodeEffect(profile, original.zones, true);
        originals.push_back(std::move(original));
    }
    int confirmed = 0;
    bool reload = false;
    for (std::size_t i = 0; i < profiles.size(); ++i) {
        const auto& profile = profiles[i];
        const auto& original = originals[i];
        if (sameEffect(original.profile, profile)) {
            ++confirmed;
            continue;
        }
        if (device.setEffect(profile, original.zones)) {
            ++confirmed;
            reload |= profile.slot == active;
        } else {
            const auto current = device.effect(profile.slot);
            if ((!sameEffect(current.profile, original.profile) || current.zones != original.zones) &&
                !device.setEffect(original.profile, original.zones))
                throw std::runtime_error("Could not restore Spectrum slot " + std::to_string(profile.slot));
        }
    }
    // Re-select only if the user has not changed slots during the operation.
    if (reload && device.state().slot == active) device.set(SpectrumSetting::Slot, active);
    return confirmed;
}

bool validSpectrumValue(SpectrumSetting setting, int value) {
    return setting == SpectrumSetting::Slot ? value >= 1 && value <= 6 : value >= 0 && value <= 9;
}

SpectrumChange changeSpectrum(SpectrumSetting setting, int expected, int requested) {
    if (!validSpectrumValue(setting, expected) || !validSpectrumValue(setting, requested))
        throw std::invalid_argument("Invalid Spectrum value");
    const HidDevice device(findDevice());
    device.verifyAndLock();
    device.ask(compatibility);
    const auto valueOf = [setting](const SpectrumState& state) {
        return setting == SpectrumSetting::Slot ? state.slot : state.brightness;
    };
    auto state = device.state();
    if (valueOf(state) != expected || expected == requested)
        return {state, valueOf(state) == requested};
    device.set(setting, requested);
    // The device may report the previous setting immediately after a write.
    for (int attempt = 0; attempt < 3; ++attempt) {
        std::this_thread::sleep_for(std::chrono::milliseconds(70));
        state = device.state();
        if (valueOf(state) == requested) return {state, true};
    }
    return {state, false};
}

}
