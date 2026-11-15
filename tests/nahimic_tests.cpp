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

void testAutoload() {
    const QByteArray sinks = R"([
      {"name":"alsa_output.pci-0000_65_00.6.analog-stereo","description":"Audio interno","active_port":"analog-output-speaker",
       "properties":{"device.api":"alsa"},
       "ports":[{"name":"analog-output-speaker","description":"Altoparlanti"},
                {"name":"analog-output-headphones","description":"Cuffie analogiche"}]},
      {"name":"bluez_output.AA_BB","description":"Cuffie BT","active_port":null,"properties":{"device.api":"bluez5"},
       "ports":[{"name":"headset-output","description":"Altoparlanti"}]}
    ])";
    const auto speakers = ananke::builtinSpeakers(sinks);
    expect(speakers && speakers->sink == "alsa_output.pci-0000_65_00.6.analog-stereo", "built-in sink found");
    expect(speakers->speakerRoute == "Altoparlanti" && speakers->otherRoutes == QStringList{"Cuffie analogiche"}, "routes");
    expect(speakers->speakerActive, "speakers active");
    QByteArray headphones = sinks;
    headphones.replace(R"("active_port":"analog-output-speaker")", R"("active_port":"analog-output-headphones")");
    expect(!ananke::builtinSpeakers(headphones)->speakerActive, "headphones active");
    QByteArray two = sinks;
    two.replace("bluez5", "alsa");
    two.replace("headset-output", "analog-output-speaker");
    expect(!ananke::builtinSpeakers(two), "two speaker sinks: none is trusted");
    expect(!ananke::builtinSpeakers("not json"), "bad input");
    expect(ananke::autoloadFileName("a/b", "HDMI / DisplayPort") == "a_b:HDMI _ DisplayPort.json", "slashes replaced as Easy Effects does");
    const auto rule = ananke::autoloadDocument("sink", "Audio", "Altoparlanti", "Ananke Music + Lenovo Music");
    expect(QJsonDocument::fromJson(rule)["device-profile"].toString() == "Altoparlanti", "rule route");
    expect(ananke::autoloadOwned(rule) && ananke::autoloadOwned({}), "own or missing rule");
    expect(!ananke::autoloadOwned(ananke::autoloadDocument("sink", "Audio", "Altoparlanti", "My preset")), "user rule kept");
    expect(!ananke::autoloadOwned("{broken"), "unreadable rule kept");
    expect(ananke::presetFromName("Ananke Gaming + Lenovo Movie") == std::pair{2, 3}, "name parsed");
    const QByteArray mixed = R"([
      {"name":"alsa_output.pci-0000_65_00.6.analog-stereo","description":"Audio interno","properties":{"device.api":"alsa"},
       "ports":[{"name":"analog-output-speaker","description":"Altoparlanti"}]},
      {"name":"alsa_output.pci-0000_65_00.1.hdmi-stereo","description":"HDMI","properties":{"device.api":"alsa"},
       "ports":[{"name":"hdmi-output-0","description":"HDMI / DisplayPort"}]},
      {"name":"bluez_output.AA_BB.1","description":"Cuffie BT","properties":{"device.api":"bluez5"},
       "ports":[{"name":"headphone-output","description":"Cuffie"},{"name":"headphone-output","description":"Cuffie"}]},
      {"name":"easyeffects_sink","description":"Easy Effects Sink","properties":{"media.class":"Audio/Sink"},"ports":[]},
      {"name":"ananke_measure","description":"Virtual","properties":{"device.api":"alsa"},"ports":[]}
    ])";
    const auto others = ananke::otherOutputs(mixed);
    expect(others.size() == 2, "HDMI and Bluetooth only");
    expect(others[0].sink.endsWith("hdmi-stereo") && others[0].routes == QStringList{"HDMI / DisplayPort"}, "HDMI route");
    expect(others[1].sink.startsWith("bluez_output") && others[1].routes == QStringList{"Cuffie"}, "Bluetooth route, once");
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
        testAutoload();
        expect(near(ananke::qForOctaves(1), 1.414, 0.001), "one octave is Q 1.414");
        expect(near(ananke::qForOctaves(0.707), 2.02, 0.01), "bass bandwidth Q");
        expect(near(ananke::qForOctaves(3), 0.404, 0.001), "voice band 500-4000 Hz Q");

        const auto& music = ananke::nahimicProfiles[0];
        const auto eq = ananke::nahimicEqualizer(music);
        const auto left = eq["left"].toObject();
        expect(eq["num-bands"].toInt() == 2, "bass and voice only");
        expect(left["band0"].toObject()["gain"].toDouble() == 6 && left["band0"].toObject()["frequency"].toDouble() == 250, "Music bass +6 at 250 Hz");
        expect(!left.contains("band2"), "no undeclared treble band");
        expect(left["band1"].toObject()["gain"].toDouble() == 0, "Music voice off");
        expect(near(left["band1"].toObject()["frequency"].toDouble(), 1414.2, 0.1), "voice centre 1414 Hz");
        expect(eq["left"] == eq["right"], "both channels alike");

        expect(!ananke::nahimicCompressor(music), "Music does not compress");
        const auto calls = ananke::nahimicCompressor(ananke::nahimicProfiles[3]);
        expect(calls.has_value(), "Calls compresses");
        const auto band1 = (*calls)["band1"].toObject();
        expect(band1["split-frequency"].toDouble() == 200 && band1["release-time"].toDouble() == 50, "high band split and release");
        expect((*calls)["band0"].toObject()["release-time"].toDouble() == 150, "low band release");
        expect((*calls)["band0"].toObject()["makeup"].toDouble() == 0 && (*calls)["band0"].toObject()["ratio"].toDouble() == 2, "no makeup, ratio 2");
        expect(!(*calls)["band0"].toObject().contains("attack-time") && !(*calls)["band0"].toObject().contains("knee"),
               "undeclared settings left to Easy Effects");
        expect((*calls)["band2"].toObject()["enable-band"].toBool() == false, "unused bands off");
        expect(ananke::nahimicCompressor(ananke::nahimicProfiles[1]).has_value(), "Movie compresses");
    } catch (const std::exception& e) {
        std::cerr << e.what() << '\n';
        return 1;
    }
    std::cout << "nahimic profile checks passed\n";
    return 0;
}
