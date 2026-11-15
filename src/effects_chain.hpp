#pragma once

#include <QByteArray>
#include <QString>
#include <QList>
#include <QStringList>

#include <array>
#include <optional>
#include <utility>

namespace ananke {

// Easy Effects output presets written by Ananke. Speaker modes: 0 off,
// 1 Lenovo's factory filter only, 2.. the filter plus a Nahimic profile
// rebuilt from Lenovo's declared values (nahimic_profiles.hpp).
inline constexpr auto speakerKernelName = "Ananke Lenovo speakers";
inline constexpr int speakerModeCount = 6;

// Chain: convolver#0 (factory filter) -> equalizer#1 (profile) ->
// multiband_compressor#0 (Movie, Calls) -> equalizer#0 (Ananke preset) ->
// limiter#0 at -1 dBFS. Without the filter only equalizer#0 remains.
// correctionAttenuation is negative without the filter.
QByteArray presetDocument(const std::array<int, 10>& gains, double inputGain, bool empty, int correctionAttenuation, int mode);
// Preset index in eqPresets, or eqPresets.size() for the custom curve.
QByteArray presetDocument(int index, const std::array<int, 10>& custom, int correctionAttenuation, int mode);
// "<preset>", "<preset> + Lenovo speakers" or "<preset> + Lenovo <profile>".
QByteArray presetName(int index, int mode);
// The Ananke preset and speaker mode a name stands for, or {-1, 0}.
std::pair<int, int> presetFromName(const QByteArray& name);

// The built-in speakers as PipeWire reports them: the one ALSA sink with an
// "analog-output-speaker" port. Route descriptions are what Easy Effects
// matches its autoload rules against (localised, e.g. "Altoparlanti").
struct BuiltinSpeakers {
    QString sink;
    QString description;
    QString speakerRoute;
    QStringList otherRoutes;
    bool speakerActive = false;
};
std::optional<BuiltinSpeakers> builtinSpeakers(const QByteArray& pactlSinksJson);

// Every other hardware output (ALSA such as HDMI, Bluetooth) with the route
// descriptions Easy Effects matches. Virtual sinks are left out.
struct OutputRoutes {
    QString sink;
    QString description;
    QStringList routes;
};
QList<OutputRoutes> otherOutputs(const QByteArray& pactlSinksJson);

// Easy Effects 8 autoload rule file name and content for a device route.
QString autoloadFileName(QString device, QString route);
QByteArray autoloadDocument(const QString& device, const QString& description, const QString& route,
                            const QByteArray& preset);
// True when the rule is missing or names a preset Ananke writes.
bool autoloadOwned(const QByteArray& existing);

}  // namespace ananke
