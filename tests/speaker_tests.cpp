#include "speaker_tuning.hpp"

#include <QDir>
#include <QFile>
#include <QTemporaryDir>
#include <QtEndian>

#include <cmath>
#include <cstring>
#include <iostream>
#include <limits>
#include <stdexcept>
#include <string>
#include <vector>

namespace {
void expect(bool condition, const std::string& message) {
    if (!condition) throw std::runtime_error(message);
}

QByteArray encode(const std::vector<float>& taps) {
    QByteArray raw;
    for (float value : taps) {
        quint32 bits;
        std::memcpy(&bits, &value, sizeof bits);
        char bytes[4];
        qToLittleEndian(bits, bytes);
        raw.append(bytes, 4);
    }
    return raw.toBase64();
}

QByteArray document(const QByteArray& left, const QByteArray& right, const char* use = "1") {
    return "<?xml version=\"1.0\"?>\n<nhSettings>\n<!--FT-NOTE: Laptop / Test / v01-->\n<Settings>\n"
           "<kSet_UseDeviceOptimizationFilter Value=\"" + QByteArray(use) + "\" />\n"
           "<kSet_DeviceOptimizationFilterFL><Value>" + left + "</Value></kSet_DeviceOptimizationFilterFL>\n"
           "<kSet_DeviceOptimizationFilterFR><Value>" + right + "</Value></kSet_DeviceOptimizationFilterFR>\n"
           "<kSet_MasterLimiterState Value=\"1\" />\n</Settings>\n</nhSettings>\n";
}

std::vector<float> impulse(float gain, size_t length = 64) {
    std::vector<float> taps(length, 0.0f);
    taps[0] = gain;
    return taps;
}

void testParse() {
    const auto unit = encode(impulse(1.0f));
    const auto parsed = ananke::parseSpeakerTuning(document(unit, unit));
    expect(parsed && parsed->left.size() == 64 && parsed->note == "Laptop / Test / v01", "valid tuning parsed");
    expect(std::abs(ananke::firPeakDb(parsed->left)) < 1e-6, "unit impulse is flat");
    expect(ananke::speakerSafetyAttenuation(*parsed) == 0, "flat filter needs no attenuation");

    const auto boost = encode(impulse(2.0f));   // +6.02 dB
    const auto loud = ananke::parseSpeakerTuning(document(boost, boost));
    expect(loud && ananke::speakerSafetyAttenuation(*loud) == 7, "attenuation covers the boost, rounded up");

    expect(!ananke::parseSpeakerTuning(document(unit, unit, "0")), "disabled filter ignored");
    expect(!ananke::parseSpeakerTuning(document("not base64 !!", unit)), "invalid base64 refused");
    expect(!ananke::parseSpeakerTuning(document(encode(impulse(1.0f, 16)), encode(impulse(1.0f, 16)))), "too short refused");
    auto nan = impulse(1.0f); nan[5] = std::numeric_limits<float>::quiet_NaN();
    expect(!ananke::parseSpeakerTuning(document(encode(nan), unit)), "NaN refused");
    expect(!ananke::parseSpeakerTuning(document(encode(impulse(12.0f)), encode(impulse(12.0f)))), "implausible gain refused");
    expect(!ananke::parseSpeakerTuning(document(unit, encode(impulse(1.0f, 128)))), "mismatched channels refused");
    expect(!ananke::parseSpeakerTuning(document(unit, unit).left(200)), "truncated XML refused");
}

void testWav() {
    const auto unit = encode(impulse(0.5f));
    const auto tuning = ananke::parseSpeakerTuning(document(unit, unit));
    const auto wav = ananke::impulseWav(*tuning);
    expect(wav.left(4) == "RIFF" && wav.mid(8, 4) == "WAVE", "RIFF header");
    expect(qFromLittleEndian<quint16>(wav.constData() + 20) == 3, "IEEE float format");
    expect(qFromLittleEndian<quint16>(wav.constData() + 22) == 2, "two channels");
    expect(qFromLittleEndian<quint32>(wav.constData() + 24) == 48000, "48 kHz");
    expect(wav.size() == 12 + 24 + 12 + 8 + 64 * 2 * 4, "size matches the frames");
    expect(qFromLittleEndian<quint32>(wav.constData() + 4) == quint32(wav.size() - 8), "RIFF length");
    float first;
    const quint32 bits = qFromLittleEndian<quint32>(wav.constData() + 56);
    std::memcpy(&first, &bits, sizeof first);
    expect(first == 0.5f, "first sample kept");
}

void testCodec() {
    QTemporaryDir root;
    QDir(root.path()).mkpath("card0");
    QDir(root.path()).mkpath("card2");
    auto write = [&](const QString& path, const QByteArray& text) {
        QFile file(root.filePath(path));
        expect(file.open(QIODevice::WriteOnly) && file.write(text) == text.size(), "fixture");
    };
    write("card0/codec#0", "Codec: ATI R6xx HDMI\nVendor Id: 0x1002aa01\nSubsystem Id: 0x00aa0100\n");
    write("card2/codec#0", "Codec: Realtek ALC257\nAddress: 0\nVendor Id: 0x10ec0257\nSubsystem Id: 0x17aa3dfa\n");
    expect(ananke::realtekCodecSubsystem(root.path()) == "17AA3DFA", "Realtek codec id read");
    write("card0/codec#1", "Codec: Realtek ALC287\nSubsystem Id: 0x17aa3846\n");
    expect(ananke::realtekCodecSubsystem(root.path()).isEmpty(), "two Realtek codecs are not guessed");
}
}  // namespace

int main() {
    try {
        testParse();
        testWav();
        testCodec();
    } catch (const std::exception& error) {
        std::cerr << error.what() << '\n';
        return 1;
    }
    std::cout << "speaker tuning checks passed\n";
    return 0;
}
