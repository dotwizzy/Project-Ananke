#include "hdr_safety.hpp"

#include <QJsonArray>
#include <QJsonDocument>
#include <QJsonObject>

#include <algorithm>
#include <cmath>

namespace ananke {

std::optional<OutputLight> readOutputLight(const QByteArray& json, const QString& connector) {
    std::optional<OutputLight> found;
    if (connector.isEmpty()) return found;
    const auto outputs = QJsonDocument::fromJson(json).object().value("outputs").toArray();
    for (const auto& entry : outputs) {
        const auto output = entry.toObject();
        if (output.value("name").toString() != connector) continue;
        if (found) return {};   // listed twice: do not guess
        OutputLight light;
        const auto slider = output.value("brightness");
        if (slider.isDouble() && slider.toDouble() >= 0 && slider.toDouble() <= 1) light.slider = slider.toDouble();
        const auto white = output.value("sdr-brightness");
        if (white.isDouble() && white.toDouble() > 0 && white.toDouble() <= 10000)
            light.hdrWhite = int(std::lround(white.toDouble()));
        found = light;
    }
    return found;
}

bool hdrWhiteAllowed(int nits) {
    return std::find(hdrWhiteLevels.begin(), hdrWhiteLevels.end(), nits) != hdrWhiteLevels.end();
}

bool backlightStuck(double slider, qint64 actual, qint64 maximum) {
    if (slider < 0 || slider > 0.9 || actual < 0 || maximum <= 0) return false;
    return double(actual) >= 0.98 * double(maximum);
}

}
