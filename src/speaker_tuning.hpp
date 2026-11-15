#pragma once

#include <QByteArray>
#include <QString>

#include <optional>
#include <vector>

namespace ananke {

// Lenovo's factory speaker correction from the Nahimic device file the
// Windows driver installs for this codec (<SUBSYS>_InternalSpeakers.nsx):
// one FIR filter per front channel, at 48 kHz.
struct SpeakerTuning {
    std::vector<float> left, right;
    QString note;        // the file's own comment, e.g. "Laptop / Lenovo / ..."
};

// Parses the XML; empty when the filter is off, missing, malformed, not
// finite, implausibly long or implausibly loud.
std::optional<SpeakerTuning> parseSpeakerTuning(const QByteArray& xml);

// The curve's highest point between 20 Hz and 20 kHz at 48 kHz, in dB.
double firPeakDb(const std::vector<float>& taps);

// The attenuation applied before the filter so its loudest boost cannot
// raise the level above what the speakers get without it: the peak
// rounded up to a whole dB, never less than zero.
int speakerSafetyAttenuation(const SpeakerTuning& tuning);

// A 48 kHz stereo 32-bit float WAV holding the two filters, the file
// Easy Effects' convolver reads as an impulse response.
QByteArray impulseWav(const SpeakerTuning& tuning);

// The codec subsystem id ("17AA3DFA") of the one Realtek HDA codec in
// /proc/asound, empty when there is none or more than one.
QString realtekCodecSubsystem(const QString& procAsound = "/proc/asound");

}  // namespace ananke
