#include "health_rules.hpp"

#include <iostream>
#include <stdexcept>
#include <string>

namespace {
void expect(bool condition, const std::string& message) {
    if (!condition) throw std::runtime_error(message);
}

void testDrives() {
    using ananke::NvmeReport;
    NvmeReport good;
    good.model = "SKHynix_HFS001TEM4X182N"; good.hasSmart = true;
    good.percentUsed = 1; good.availableSpare = 100; good.spareThreshold = 10; good.mediaErrors = 0;
    good.temperatureKelvin = 299; good.powerOnHours = 79;
    auto health = ananke::driveHealth(good);
    expect(health.value("verdict") == "Healthy", "healthy drive");
    expect(health.value("model") == "SK hynix HFS001TEM4X182N", "model cleaned up");
    expect(health.value("detail") == "1% worn · 26 °C · 79 h on", "detail line");

    auto warned = good; warned.criticalWarnings = {"spare"};
    expect(ananke::driveHealth(warned).value("verdict") == "Check", "critical warning needs a check");
    auto spare = good; spare.availableSpare = 5;
    expect(ananke::driveHealth(spare).value("verdict") == "Check", "spare below threshold needs a check");
    auto errors = good; errors.mediaErrors = 2;
    expect(ananke::driveHealth(errors).value("verdict") == "Check", "media errors need a check");
    auto worn = good; worn.percentUsed = 100;
    expect(ananke::driveHealth(worn).value("verdict") == "Check", "used endurance needs a check");
    NvmeReport unknown; unknown.model = "Some_Disk";
    expect(ananke::driveHealth(unknown).value("verdict") == "Unknown", "no SMART is not healthy");
    auto partial = good; partial.availableSpare = -1; partial.spareThreshold = -1; partial.mediaErrors = -1;
    expect(ananke::driveHealth(partial).value("verdict") == "Healthy", "missing optional attributes are not failures");
}

void testNvidia() {
    using ananke::NvidiaAccess;
    const QString disabled = "Runtime D3 status:          Disabled by default\nVideo Memory:               Active\n";
    const QString enabled = "Runtime D3 status:          Enabled (fine-grained)\nVideo Memory:               Active\n";
    expect(ananke::nvidiaAccess("suspended", disabled, 3) == NvidiaAccess::Asleep, "suspended RTX untouched");
    expect(ananke::nvidiaAccess("active\n", disabled, 0) == NvidiaAccess::Read, "RTX without runtime D3 can be read");
    expect(ananke::nvidiaAccess("active", enabled, 0) == NvidiaAccess::LetSleep, "idle RTX with D3 left to sleep");
    expect(ananke::nvidiaAccess("active", enabled, 1) == NvidiaAccess::Read, "RTX kept awake by a program can be read");
    expect(ananke::nvidiaAccess("active", "", 0) == NvidiaAccess::LetSleep, "unknown D3 state is treated as able to sleep");

    auto full = ananke::parseNvidiaSmi("45, 3, 210, 5.12\n");
    expect(full.value("temperature").toDouble() == 45 && full.value("load").toDouble() == 3 &&
           full.value("clock").toDouble() == 210 && full.value("power").toDouble() == 5.12, "nvidia-smi line parsed");
    auto missing = ananke::parseNvidiaSmi("45, [N/A], 210, [Not Supported]");
    expect(missing.size() == 2 && !missing.contains("load") && !missing.contains("power"), "N/A fields left out");
    expect(ananke::parseNvidiaSmi("45, 3, 210").isEmpty(), "short line refused");
    expect(ananke::parseNvidiaSmi("45, x, 210, 5").isEmpty(), "malformed field refused");
    expect(ananke::parseNvidiaSmi("45, -3, 210, 5").isEmpty(), "negative value refused");
}

void testCacheDirs() {
    QProcessEnvironment plain;
    plain.insert("HOME", "/home/user");
    const auto dirs = ananke::mesaShaderCacheDirs(plain);
    expect(dirs.size() == 4 && dirs.contains("/home/user/.cache/mesa_shader_cache") &&
           dirs.contains("/home/user/.cache/radv_builtin_shaders"), "default Mesa cache folders");
    QProcessEnvironment custom = plain;
    custom.insert("XDG_CACHE_HOME", "/data/cache/");
    custom.insert("MESA_SHADER_CACHE_DIR", "/fast/mesa");
    const auto moved = ananke::mesaShaderCacheDirs(custom);
    expect(moved.contains("/fast/mesa/mesa_shader_cache") && moved.contains("/data/cache/mesa_shader_cache") &&
           !moved.contains("/home/user/.cache/mesa_shader_cache"), "XDG and Mesa overrides respected");
    QProcessEnvironment relative;
    relative.insert("HOME", "relative/home");
    relative.insert("MESA_SHADER_CACHE_DIR", "cache");
    expect(ananke::mesaShaderCacheDirs(relative).isEmpty(), "relative paths refused");
    for (const auto& dir : moved) expect(!dir.contains("steam") && !dir.contains("nvidia"), "only Mesa caches");
}

void testVkBasalt() {
    for (const char* effect : {"cas", "smaa", "fxaa"}) {
        const auto config = ananke::vkBasaltConfig(effect);
        expect(config.contains(QByteArray("\neffects = ") + effect + "\n"), "effect line");
        expect(config.contains("enableOnLaunch = True"), "enabled on launch");
    }
    expect(ananke::vkBasaltConfig("lut").isEmpty() && ananke::vkBasaltConfig("cas\nlutFile = x").isEmpty(),
           "only the three built-in effects, no injected lines");
}
}  // namespace

int main() {
    try {
        testDrives();
        testNvidia();
        testCacheDirs();
        testVkBasalt();
    } catch (const std::exception& error) {
        std::cerr << error.what() << '\n';
        return 1;
    }
    std::cout << "health checks passed\n";
    return 0;
}
