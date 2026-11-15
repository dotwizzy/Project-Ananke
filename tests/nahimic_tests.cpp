#include "effects_chain.hpp"
#include "nahimic_profiles.hpp"

#include <QJsonDocument>
#include <QJsonObject>

#include <QJsonArray>

#include <cmath>
#include <iostream>
#include <stdexcept>
#include <string>

namespace {
void expect(bool c, const std::string& m) { if (!c) throw std::runtime_error(m); }
bool near(double a, double b, double t) { return std::abs(a - b) <= t; }

QStringList chain(int index, int attenuation, int mode) {
    const auto output = QJsonDocument::fromJson(ananke::presetDocument(index, {}, attenuation, mode))["output"].toObject();
    QStringList order;
    for (const auto& name : output["plugins_order"].toArray()) {
        order << name.toString();
        expect(output.contains(name.toString()), "every plugin in the order has its settings");
    }
    return order;
}

void testChains() {
    using L = QStringList;
    expect(ananke::presetName(1, 0) == "Ananke Music", "plain name");
    expect(ananke::presetName(1, 1) == "Ananke Music + Lenovo speakers", "release 29 speaker name kept");
    expect(ananke::presetName(2, 3) == "Ananke Gaming + Lenovo Movie", "profile name");
    expect(ananke::presetName(4, 5) == "Ananke Custom + Lenovo Calls", "custom profile name");
    expect(chain(1, -1, 3) == L{"equalizer#0"}, "no filter, no profile");
    expect(chain(0, -1, 0).isEmpty(), "Flat without filter is empty");
    expect(chain(0, 0, 1) == L{"convolver#0", "limiter#0"}, "filter only");
    expect(chain(1, 0, 2) == L{"convolver#0", "equalizer#1", "equalizer#0", "limiter#0"}, "Music profile");
    expect(chain(1, 0, 3) == L{"convolver#0", "equalizer#1", "multiband_compressor#0", "equalizer#0", "limiter#0"},
           "Movie profile compresses");
    expect(chain(0, 0, 5) == L{"convolver#0", "equalizer#1", "multiband_compressor#0", "limiter#0"}, "Calls on Flat");
    expect(chain(1, 0, 6) == L{"convolver#0", "equalizer#0", "limiter#0"}, "unknown mode adds nothing");
    const auto limiter = QJsonDocument::fromJson(ananke::presetDocument(1, {}, 0, 3))["output"]["limiter#0"].toObject();
    expect(limiter["threshold"].toDouble() == -1 && !limiter["gain-boost"].toBool(), "limiter guards every profile");
}
}

int main() {
    try {
        testChains();
        expect(near(ananke::qForOctaves(1), 1.414, 0.001), "one octave is Q 1.414");
        expect(near(ananke::qForOctaves(0.707), 2.02, 0.01), "bass bandwidth Q");
        expect(near(ananke::qForOctaves(3), 0.404, 0.001), "voice band 500-4000 Hz Q");
        expect(ananke::compressorMakeup(-36, -12, 2) == 12, "makeup keeps the reference level");
        expect(ananke::compressorMakeup(-10, -12, 2) == 0, "no makeup above the reference");

        const auto& music = ananke::nahimicProfiles[0];
        const auto eq = ananke::nahimicEqualizer(music);
        const auto left = eq["left"].toObject();
        expect(eq["num-bands"].toInt() == 3, "three bands");
        expect(left["band0"].toObject()["gain"].toDouble() == 6 && left["band0"].toObject()["frequency"].toDouble() == 250, "Music bass +6 at 250 Hz");
        expect(left["band1"].toObject()["type"].toString() == "Hi-shelf" && left["band1"].toObject()["gain"].toDouble() == 4, "Music treble shelf +4");
        expect(left["band2"].toObject()["gain"].toDouble() == 0, "Music voice off");
        expect(near(left["band2"].toObject()["frequency"].toDouble(), 1414.2, 0.1), "voice centre 1414 Hz");
        expect(eq["left"] == eq["right"], "both channels alike");

        expect(!ananke::nahimicCompressor(music), "Music does not compress");
        const auto calls = ananke::nahimicCompressor(ananke::nahimicProfiles[3]);
        expect(calls.has_value(), "Calls compresses");
        const auto band1 = (*calls)["band1"].toObject();
        expect(band1["split-frequency"].toDouble() == 200 && band1["release-time"].toDouble() == 50, "high band split and release");
        expect((*calls)["band0"].toObject()["release-time"].toDouble() == 150, "low band release");
        expect((*calls)["band0"].toObject()["makeup"].toDouble() == 12 && (*calls)["band0"].toObject()["ratio"].toDouble() == 2, "makeup and ratio");
        expect((*calls)["band2"].toObject()["enable-band"].toBool() == false, "unused bands off");
        expect(ananke::nahimicCompressor(ananke::nahimicProfiles[1]).has_value(), "Movie compresses");
    } catch (const std::exception& e) {
        std::cerr << e.what() << '\n';
        return 1;
    }
    std::cout << "nahimic profile checks passed\n";
    return 0;
}
