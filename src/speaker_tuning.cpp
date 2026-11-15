#include "speaker_tuning.hpp"

#include <QDir>
#include <QFile>
#include <QRegularExpression>
#include <QXmlStreamReader>
#include <QtEndian>

#include <cmath>
#include <complex>
#include <cstring>

namespace ananke {
namespace {
std::optional<std::vector<float>> decodeTaps(const QString& text) {
    const auto raw = QByteArray::fromBase64(text.trimmed().toLatin1(), QByteArray::AbortOnBase64DecodingErrors);
    if (raw.isEmpty() || raw.size() % 4 != 0) return {};
    const auto count = raw.size() / 4;
    if (count < 64 || count > 65536) return {};
    std::vector<float> taps(count);
    for (qsizetype i = 0; i < count; ++i) {
        const quint32 bits = qFromLittleEndian<quint32>(raw.constData() + 4 * i);
        float value;
        std::memcpy(&value, &bits, sizeof value);
        if (!std::isfinite(value) || std::abs(value) > 16.0f) return {};
        taps[i] = value;
    }
    return taps;
}

void appendLe32(QByteArray& out, quint32 value) {
    char bytes[4];
    qToLittleEndian(value, bytes);
    out.append(bytes, 4);
}
}  // namespace

std::optional<SpeakerTuning> parseSpeakerTuning(const QByteArray& xml) {
    QXmlStreamReader reader(xml);
    SpeakerTuning tuning;
    bool enabled = false;
    QString current;
    while (!reader.atEnd()) {
        reader.readNext();
        if (reader.isComment() && tuning.note.isEmpty()) {
            tuning.note = reader.text().toString().remove("FT-NOTE:").simplified();
        } else if (reader.isStartElement()) {
            const auto name = reader.name();
            if (name == u"kSet_UseDeviceOptimizationFilter") enabled = reader.attributes().value("Value") == u"1";
            else if (name == u"kSet_DeviceOptimizationFilterFL" || name == u"kSet_DeviceOptimizationFilterFR") current = name.toString();
            else if (name == u"Value" && !current.isEmpty()) {
                const auto taps = decodeTaps(reader.readElementText());
                if (!taps) return {};
                (current.endsWith("FL") ? tuning.left : tuning.right) = *taps;
                current.clear();
            }
        }
    }
    if (reader.hasError() || !enabled || tuning.left.empty() || tuning.left.size() != tuning.right.size()) return {};
    if (firPeakDb(tuning.left) > 18 || firPeakDb(tuning.right) > 18) return {};
    return tuning;
}

double firPeakDb(const std::vector<float>& taps) {
    const double pi = std::acos(-1.0);
    double top = -1e9;
    for (int k = 0; k <= 240; ++k) {
        const double frequency = 20 * std::pow(1000.0, k / 240.0);
        const double w = 2 * pi * frequency / 48000.0;
        std::complex<double> sum = 0;
        for (size_t n = 0; n < taps.size(); ++n) sum += double(taps[n]) * std::polar(1.0, -w * double(n));
        top = std::max(top, 20 * std::log10(std::max(std::abs(sum), 1e-12)));
    }
    return top;
}

int speakerSafetyAttenuation(const SpeakerTuning& tuning) {
    const double peak = std::max(firPeakDb(tuning.left), firPeakDb(tuning.right));
    return std::max(0, int(std::ceil(peak - 1e-9)));
}

QByteArray impulseWav(const SpeakerTuning& tuning) {
    const quint32 frames = quint32(tuning.left.size());
    const quint32 dataSize = frames * 2 * 4;
    QByteArray out;
    out.append("RIFF"); appendLe32(out, 36 + 12 + dataSize); out.append("WAVE");
    out.append("fmt "); appendLe32(out, 16);
    const quint16 format = 3, channels = 2, bits = 32;
    char half[2];
    qToLittleEndian(format, half); out.append(half, 2);
    qToLittleEndian(channels, half); out.append(half, 2);
    appendLe32(out, 48000); appendLe32(out, 48000 * 2 * 4);
    qToLittleEndian(quint16(channels * 4), half); out.append(half, 2);
    qToLittleEndian(bits, half); out.append(half, 2);
    out.append("fact"); appendLe32(out, 4); appendLe32(out, frames);
    out.append("data"); appendLe32(out, dataSize);
    for (quint32 i = 0; i < frames; ++i)
        for (float sample : {tuning.left[i], tuning.right[i]}) {
            quint32 raw;
            std::memcpy(&raw, &sample, sizeof raw);
            appendLe32(out, raw);
        }
    return out;
}

QString realtekCodecSubsystem(const QString& procAsound) {
    static const QRegularExpression subsystem("^Subsystem Id: 0x([0-9a-fA-F]{8})$", QRegularExpression::MultilineOption);
    QStringList found;
    for (const auto& card : QDir(procAsound).entryList({"card*"}, QDir::Dirs | QDir::NoDotAndDotDot))
        for (const auto& codec : QDir(procAsound + "/" + card).entryList({"codec#*"}, QDir::Files)) {
            QFile file(procAsound + "/" + card + "/" + codec);
            if (!file.open(QIODevice::ReadOnly)) continue;
            const auto text = QString::fromUtf8(file.read(16384));
            if (!text.startsWith("Codec: Realtek")) continue;
            const auto match = subsystem.match(text);
            if (match.hasMatch()) found << match.captured(1).toUpper();
        }
    return found.size() == 1 ? found.constFirst() : QString{};
}

}  // namespace ananke
