#include "equaliser.hpp"

#include <cmath>
#include <iostream>
#include <stdexcept>
#include <string>

namespace {
using ananke::eqResponse;

void expect(bool condition, const std::string& message) {
    if (!condition) throw std::runtime_error(message);
}

bool near(double a, double b, double tolerance) { return std::abs(a - b) <= tolerance; }

void testFlat() {
    const std::array<int, 10> flat{};
    for (double f : {20.0, 31.0, 1000.0, 16000.0, 20000.0})
        expect(eqResponse(flat, f) == 0.0, "flat preset must stay at 0 dB");
    expect(ananke::eqPeak(flat) == 0.0, "flat preset has no peak");
}

void testSingleBand() {
    for (std::size_t band = 0; band < ananke::eqBands.size(); ++band) {
        std::array<int, 10> gain{};
        gain[band] = 6;
        const double centre = eqResponse(gain, ananke::eqBands[band]);
        expect(near(centre, 6.0, 0.01), "a band reaches its own gain at its centre frequency");
    }
}

void testBoostCutCancel() {
    const std::array<int, 10> boost{3, -2, 4, 0, 1, -5, 2, 0, -1, 6};
    std::array<int, 10> cut{};
    for (std::size_t i = 0; i < cut.size(); ++i) cut[i] = -boost[i];
    for (int k = 0; k <= 60; ++k) {
        const double f = 20 * std::pow(1000.0, k / 60.0);
        expect(near(eqResponse(boost, f) + eqResponse(cut, f), 0.0, 1e-9), "boost and cut must cancel");
    }
}

void testPresetsFitInputGain() {
    expect(ananke::eqPresets.size() == 4, "four Ananke presets");
    for (const auto& preset : ananke::eqPresets) {
        const double peak = ananke::eqPeak(preset.gain);
        expect(peak >= 0.0, "peak is never negative");
        expect(peak <= -ananke::eqInputGain, std::string(preset.name) + " peaks above the input gain reduction");
    }
}
}  // namespace

int main() {
    try {
        testFlat();
        testSingleBand();
        testBoostCutCancel();
        testPresetsFitInputGain();
    } catch (const std::exception& error) {
        std::cerr << error.what() << '\n';
        return 1;
    }
    for (const auto& preset : ananke::eqPresets)
        std::cout << preset.name << " peak " << ananke::eqPeak(preset.gain) << " dB\n";
    std::cout << "equaliser checks passed\n";
    return 0;
}
