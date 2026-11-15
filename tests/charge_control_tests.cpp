#include "charge_control.hpp"

#include <cstdlib>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <stdexcept>
#include <string>

namespace fs = std::filesystem;
using ananke::ChargeControl;
using ananke::ChargeMode;
using ananke::ChargeResult;

namespace {
void put(const fs::path& path, std::string_view text) {
    fs::create_directories(path.parent_path());
    std::ofstream out(path);
    out << text << '\n';
    if (!out) throw std::runtime_error("Could not prepare charge fixture");
}

struct Fixture {
    fs::path root;
    fs::path battery;

    Fixture() {
        std::string pattern = (fs::temp_directory_path() / "ananke-charge-XXXXXX").string();
        if (!mkdtemp(pattern.data())) throw std::runtime_error("Could not create fixture directory");
        root = pattern;
        put(root / "sys/class/dmi/id/sys_vendor", "LENOVO");
        put(root / "sys/class/dmi/id/product_name", "83M0");
        battery = root / "sys/class/power_supply/fixture-battery";
        put(battery / "type", "Battery");
        put(battery / "charge_types", "Fast [Standard] Long_Life");
    }

    ~Fixture() {
        std::error_code error;
        fs::remove_all(root, error);
    }
};

void expect(bool pass, std::string_view test) {
    if (!pass) throw std::runtime_error(std::string(test));
}
}

int main() {
    try {
        Fixture f;
        const auto attribute = f.battery / "charge_types";
        const auto standard = ChargeMode::Standard;
        const auto conservation = ChargeMode::Conservation;
        int writes = 0;
        bool acceptWrite = true;
        bool updateReadback = true;
        ChargeControl control(f.root, [&](const fs::path& path, std::string_view mode) {
            expect(path == attribute, "Wrong battery attribute");
            ++writes;
            if (!acceptWrite) return false;
            if (updateReadback) {
                if (mode == "Standard") put(path, "Fast [Standard] Long_Life");
                else if (mode == "Fast") put(path, "[Fast] Standard Long_Life");
                else put(path, "Fast Standard [Long_Life]");
            }
            return true;
        });

        expect(!ananke::chargeMode(3), "Unsupported wire value accepted");
        expect(control.setMode(standard, standard) == ChargeResult::Confirmed && writes == 0,
               "Confirmed no-op must not write");
        expect(control.setMode(conservation, standard) == ChargeResult::StateChanged && writes == 0,
               "Stale expected mode must not write");
        expect(control.setMode(standard, conservation) == ChargeResult::Confirmed && writes == 1,
               "Conservation should be confirmed by readback");
        expect(control.setMode(conservation, standard) == ChargeResult::Confirmed && writes == 2,
               "Standard should be confirmed by readback");

        updateReadback = false;
        expect(control.setMode(standard, conservation) == ChargeResult::ReadbackFailed && writes == 3,
               "A mismatched readback must fail without retry");
        acceptWrite = false;
        expect(control.setMode(standard, conservation) == ChargeResult::WriteFailed && writes == 4,
               "Failed write must be reported");

        put(attribute, "Fast [Standard]");
        expect(control.setMode(standard, conservation) == ChargeResult::Unavailable && writes == 4,
               "An unadvertised mode must not write");
        put(attribute, "[Fast] Standard Long_Life");
        expect(control.setMode(standard, conservation) == ChargeResult::StateChanged && writes == 4,
               "An active rapid mode must not be overwritten");
        put(attribute, "[Standard] [Long_Life]");
        expect(control.setMode(standard, conservation) == ChargeResult::Unavailable && writes == 4,
               "An ambiguous state must not write");
        put(attribute, "Fast [Standard] Long_Life");
        put(f.root / "sys/class/power_supply/second-battery/type", "Battery");
        expect(control.setMode(standard, conservation) == ChargeResult::Unavailable && writes == 4,
               "Multiple present batteries must not be selected arbitrarily");
        put(f.root / "sys/class/power_supply/second-battery/present", "0");
        put(f.root / "sys/class/dmi/id/product_name", "OTHER");
        expect(control.setMode(standard, conservation) == ChargeResult::Unavailable && writes == 4,
               "An unsupported model must not write");

        put(f.root / "sys/class/dmi/id/product_name", "83M0");
        const auto rapid = ChargeMode::Rapid;
        acceptWrite = true;
        updateReadback = true;
        expect(control.setMode(standard, rapid) == ChargeResult::Confirmed && writes == 5,
               "Rapid charge should be confirmed by readback");
        expect(control.setMode(rapid, conservation) == ChargeResult::Unavailable && writes == 5,
               "A direct transition between special modes must not write");
        expect(control.setMode(rapid, standard) == ChargeResult::Confirmed && writes == 6,
               "Standard should be restored after rapid charge");
        put(attribute, "[Standard] Long_Life");
        expect(control.setMode(standard, rapid) == ChargeResult::Unavailable && writes == 6,
               "An unadvertised rapid mode must not write");
        put(attribute, "Fast [Standard] Long_Life");
        const auto target = f.root / "charge-fixture-target";
        put(target, "Fast [Standard] Long_Life");
        fs::remove(attribute);
        fs::create_symlink(target, attribute);
        expect(ChargeControl(f.root).setMode(standard, conservation) == ChargeResult::WriteFailed,
               "The production writer must reject a symlink attribute");
        std::cout << "Charge control checks passed\n";
        return 0;
    } catch (const std::exception& error) {
        std::cerr << error.what() << '\n';
        return 1;
    }
}
