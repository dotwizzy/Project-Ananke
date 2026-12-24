#pragma once

#include <QByteArray>
#include <QString>

#include <array>
#include <optional>

namespace ananke {

// Brightness KDE keeps for one output, from `kscreen-doctor --json`.
struct OutputLight {
    double slider = -1;   // 0..1, the KDE brightness slider
    int hdrWhite = -1;    // nits given to desktop white while HDR is on
};
std::optional<OutputLight> readOutputLight(const QByteArray& json, const QString& connector);

// Desktop white offered while HDR is on, in nits. All well under the 507 nits
// the panel declares for a full white screen; peaks are not affected.
constexpr std::array hdrWhiteLevels{203, 300, 400};
bool hdrWhiteAllowed(int nits);

// KWin before 6.8.4 left the backlight at its HDR maximum after going back to
// SDR (KDE bug 526345). True when the slider is clearly lower than that but
// the hardware is still at the top; unknown values are never called stuck.
bool backlightStuck(double slider, qint64 actual, qint64 maximum);

}
