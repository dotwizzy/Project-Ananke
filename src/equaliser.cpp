#include "equaliser.hpp"

#include <algorithm>
#include <cmath>

namespace ananke {

double eqResponse(const std::array<int, 10>& gain, double frequency) {
    constexpr double rate = 48000.0;
    const double pi = std::acos(-1.0);
    double db = 0;
    for (std::size_t i = 0; i < eqBands.size(); ++i) {
        if (gain[i] == 0) continue;
        const double a = std::pow(10.0, gain[i] / 40.0);
        const double w0 = 2 * pi * eqBands[i] / rate;
        const double alpha = std::sin(w0) / (2 * eqQuality);
        const double c = std::cos(w0);
        const double b0 = 1 + alpha * a, b1 = -2 * c, b2 = 1 - alpha * a;
        const double a0 = 1 + alpha / a, a1 = -2 * c, a2 = 1 - alpha / a;
        const double w = 2 * pi * frequency / rate;
        const double cr = std::cos(w), ci = -std::sin(w), c2r = std::cos(2 * w), c2i = -std::sin(2 * w);
        const double nr = b0 + b1 * cr + b2 * c2r, ni = b1 * ci + b2 * c2i;
        const double dr = a0 + a1 * cr + a2 * c2r, di = a1 * ci + a2 * c2i;
        db += 10 * std::log10((nr * nr + ni * ni) / (dr * dr + di * di));
    }
    return db;
}

double eqPeak(const std::array<int, 10>& gain) {
    double top = 0;
    for (int k = 0; k <= 240; ++k) top = std::max(top, eqResponse(gain, 20 * std::pow(1000.0, k / 240.0)));
    return top;
}

double eqHeadroom(const std::array<int, 10>& gain) {
    return std::ceil(eqPeak(gain) * 2 - 1e-9) / 2;
}

}  // namespace ananke
