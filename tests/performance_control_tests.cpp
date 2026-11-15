#include "performance_control.hpp"

#include <QTemporaryDir>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <stdexcept>

namespace {
namespace fs = std::filesystem;
using ananke::PerformanceResult;

void write(const fs::path& path, std::string_view value) {
    fs::create_directories(path.parent_path());
    std::ofstream file(path);
    file << value << '\n';
    if (!file) throw std::runtime_error("Could not create firmware fixture");
}

void expect(bool condition, const char* message) {
    if (!condition) throw std::runtime_error(message);
}
}

int main() {
    try {
        QTemporaryDir temporary;
        expect(temporary.isValid(), "Temporary directory unavailable");
        const fs::path root = temporary.path().toStdString();
        const auto platform = root / "sys/class/platform-profile/platform-profile-1";
        const auto ac = root / "sys/class/power_supply/ADP0";
        const auto attributes = root / "sys/class/firmware-attributes/lenovo-wmi-other-0/attributes";
        write(root / "sys/class/dmi/id/sys_vendor", "LENOVO");
        write(root / "sys/class/dmi/id/product_name", "83M0");
        write(platform / "name", "lenovo-wmi-gamezone");
        write(platform / "choices", "low-power balanced performance custom");
        write(platform / "profile", "balanced");
        write(ac / "type", "Mains");
        write(ac / "online", "1");
        for (const auto* id : {"ppt_pl1_spl", "ppt_pl2_sppt"}) {
            const auto base = attributes / id;
            write(base / "type", "integer");
            write(base / "min_value", "40");
            write(base / "max_value", "100");
            write(base / "scalar_increment", "1");
        }
        write(attributes / "ppt_pl1_spl/current_value", "65");
        write(attributes / "ppt_pl2_sppt/current_value", "85");

        bool failBoost = false;
        int writes = 0;
        ananke::PerformanceControl controller(root, [&](auto path, auto value) {
            ++writes;
            if (failBoost && path.parent_path().filename() == "ppt_pl2_sppt") return false;
            write(path, value);
            return true;
        });
        expect(controller.setProfile("balanced", "max-power") == PerformanceResult::Unavailable,
               "An excluded profile was written");
        expect(controller.setLimits({{"ppt_pl1_spl", 65}}, {{"ppt_pl1_spl", 64}}) == PerformanceResult::StateChanged,
               "Custom required for changes");
        write(ac / "online", "0");
        expect(controller.setProfile("balanced", "custom") == PerformanceResult::Unavailable && writes == 0,
               "Custom permitted on battery");
        write(ac / "online", "1");
        expect(controller.setProfile("balanced", "custom") == PerformanceResult::Confirmed, "Custom not confirmed");
        expect(controller.setLimits({{"ppt_pl1_spl", 65}}, {{"ppt_pl1_spl", 90}}) == PerformanceResult::Unavailable,
               "Invalid power ordering accepted");
        failBoost = true;
        expect(controller.setLimits({{"ppt_pl1_spl", 65}, {"ppt_pl2_sppt", 85}},
                                    {{"ppt_pl1_spl", 64}, {"ppt_pl2_sppt", 84}}) == PerformanceResult::WriteFailed,
               "Partial change not recognized");
        failBoost = false;
        expect(controller.setLimits({{"ppt_pl1_spl", 65}, {"ppt_pl2_sppt", 85}},
                                    {{"ppt_pl1_spl", 64}, {"ppt_pl2_sppt", 84}}) == PerformanceResult::Confirmed,
               "Rollback or subsequent valid change failed");
        expect(controller.setProfile("balanced", "low-power") == PerformanceResult::StateChanged,
               "Stale profile was modified");
        const auto hwmon = root / "sys/class/hwmon/hwmon19";
        write(hwmon / "name", "lenovo_wmi_other");
        for (const auto* name : {"fan1", "fan2"}) {
            const std::string prefix(name);
            write(hwmon / (prefix + "_min"), "1800");
            write(hwmon / (prefix + "_max"), "4383");
            write(hwmon / (prefix + "_div"), "100");
            write(hwmon / (prefix + "_target"), "0");
        }
        const auto fans = controller.startFanOverride();
        expect(fans && fans->confirmed && fans->targets == std::array{4300, 4300}, "Fan targets not rounded and confirmed");
        expect(!controller.startFanOverride(), "An existing fan override was overwritten");
        expect(controller.restoreFanAuto(*fans), "Automatic fan mode not restored");
        const auto repeat = controller.startFanOverride();
        expect(repeat && repeat->confirmed && controller.restoreFanAuto(*repeat), "Repeated fan operation failed");
        std::cout << "Performance safety checks passed\n";
        return 0;
    } catch (const std::exception& error) {
        std::cerr << error.what() << '\n';
        return 1;
    }
}
