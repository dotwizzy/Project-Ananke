#include "equaliser.hpp"
#include "preset_store.hpp"

#include <QFile>
#include <QTemporaryDir>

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
void testHeadroom() {
    expect(ananke::eqHeadroom({}) == 0.0, "flat custom curve needs no headroom");
    const std::array<int, 10> music = ananke::eqPresets[1].gain;
    expect(ananke::eqHeadroom(music) == 2.5, "headroom rounds the peak up to half a dB");
    std::array<int, 10> cut{};
    cut.fill(-6);
    expect(ananke::eqHeadroom(cut) == 0.0, "cuts alone need no headroom");
    std::array<int, 10> boost{};
    boost[5] = 12;
    const double room = ananke::eqHeadroom(boost);
    expect(room >= 12.0 && room <= 12.5, "a single +12 dB band needs 12 dB");
    expect(room >= ananke::eqPeak(boost), "headroom always covers the peak");
}
QByteArray readAll(const QString& path) {
    QFile file(path);
    return file.open(QIODevice::ReadOnly) ? file.readAll() : QByteArray();
}

void writeRaw(const QString& path, const QByteArray& data) {
    QFile file(path);
    expect(file.open(QIODevice::WriteOnly | QIODevice::Truncate) && file.write(data) == data.size(), "fixture written");
}

void testCustomStore() {
    using ananke::PresetStore;
    QTemporaryDir dir;
    expect(dir.isValid(), "temporary folder");
    const auto path = dir.filePath("Ananke Custom.json");
    const QByteArray first = "{\"first\":1}", second = "{\"second\":2}";
    expect(ananke::storeCustomPreset(path, first, {}) == PresetStore::Created, "missing preset created");
    expect(readAll(path) == first, "created content");
    expect(ananke::storeCustomPreset(path, first, ananke::presetDigest(first)) == PresetStore::Unchanged, "same content not rewritten");
    expect(ananke::storeCustomPreset(path, second, ananke::presetDigest(first)) == PresetStore::Updated, "own preset updated");
    expect(readAll(path) == second, "updated content");
    writeRaw(path, "{\"edited\":true}");
    expect(ananke::storeCustomPreset(path, first, ananke::presetDigest(second)) == PresetStore::ChangedOutside,
           "edited preset left alone");
    expect(readAll(path) == "{\"edited\":true}", "edited content kept");
    const auto foreign = dir.filePath("foreign.json");
    writeRaw(foreign, "{\"user\":1}");
    expect(ananke::storeCustomPreset(foreign, first, {}) == PresetStore::ChangedOutside, "file without a digest left alone");
    expect(readAll(foreign) == "{\"user\":1}", "foreign content kept");
    const auto managed = dir.filePath("managed.json");
    writeRaw(managed, "{\"old\":1}");
    expect(ananke::storeManagedPreset(managed, first, {ananke::presetDigest("{\"other\":1}")}) == PresetStore::ChangedOutside,
           "unknown earlier version left alone");
    expect(ananke::storeManagedPreset(managed, first, {ananke::presetDigest("{\"other\":1}"), ananke::presetDigest("{\"old\":1}")})
           == PresetStore::Updated, "an earlier Ananke version is upgraded");
    expect(readAll(managed) == first, "upgraded content");
}
}  // namespace

int main() {
    try {
        testFlat();
        testSingleBand();
        testBoostCutCancel();
        testPresetsFitInputGain();
        testHeadroom();
        testCustomStore();
    } catch (const std::exception& error) {
        std::cerr << error.what() << '\n';
        return 1;
    }
    for (const auto& preset : ananke::eqPresets)
        std::cout << preset.name << " peak " << ananke::eqPeak(preset.gain) << " dB\n";
    std::cout << "equaliser checks passed\n";
    return 0;
}
