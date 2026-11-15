#include "display_info.hpp"

#include <QCoreApplication>
#include <QGuiApplication>
#include <QJsonArray>
#include <QJsonDocument>
#include <QJsonObject>

#include <iostream>
#include <stdexcept>
#include <string_view>

namespace {
void expect(bool condition, const char* message) {
    if (!condition) throw std::runtime_error(message);
}

QByteArray outputList(const QJsonArray& outputs) {
    return QJsonDocument(QJsonObject{{"outputs", outputs}}).toJson(QJsonDocument::Compact);
}

void testPreview() {
    using namespace ananke;
    using Result = DisplayPreviewResult;
    const DisplayMode original{"1", QSize(2560, 1600), 165};
    const DisplayMode target{"2", QSize(2560, 1600), 60};
    const DisplayMode unrelated{"3", QSize(1920, 1080), 120};
    const InternalDisplay initial{"eDP-1", original, {original, target, unrelated}};
    auto panel = initial;
    QStringList writes;
    bool failApply = false;
    auto read = [&] { return std::optional(panel); };
    auto apply = [&](const QString& connector, const QString& id) {
        expect(connector == "eDP-1", "Preview wrote to a different connector");
        writes.append(id);
        panel.active = id == target.id ? target : original;
        return !failApply;
    };

    expect(previewRefresh("eDP-1", original, 60, read, apply, [] { return false; }) == Result::Restored &&
           writes == QStringList{"2", "1"} && panel.active == original,
           "Declined or expired preview must restore the old mode");
    writes.clear();
    expect(previewRefresh("eDP-1", original, 60, read, apply, [] { return true; }) == Result::Kept &&
           writes == QStringList{"2"} && panel.active == target,
           "Confirmed preview must keep the new mode");
    writes.clear();
    expect(previewRefresh("eDP-1", original, 60, read, apply, [] { return true; }) == Result::ChangedElsewhere &&
           writes.isEmpty(), "Stale selection must not write");

    panel = initial;
    expect(previewRefresh("eDP-1", original, 120, read, apply, [] { return true; }) == Result::Unavailable &&
           writes.isEmpty(), "Preview cannot change resolution");
    panel.modes.append({"4", target.size, target.hz});
    expect(!selectRefresh(panel, 60), "Ambiguous refresh rate must not be selected");

    panel = initial;
    expect(previewRefresh("eDP-1", original, 60, read, apply, [&] {
        panel.active = unrelated;
        return false;
    }) == Result::ChangedElsewhere && writes == QStringList{"2"} && panel.active == unrelated,
           "Rollback must respect a different mode chosen in KDE");

    panel = initial;
    writes.clear();
    failApply = true;
    expect(previewRefresh("eDP-1", original, 60, read, apply, [] { return true; }) == Result::Restored &&
           writes == QStringList{"2", "1"}, "An apply error with changed readback must restore");
}

int liveDisplay(int argc, char** argv) {
    QGuiApplication app(argc, argv);
    ananke::DisplayInfo display(false);
    QObject::connect(&display, &ananke::DisplayInfo::panelChanged, &app, &QCoreApplication::quit);
    QTimer::singleShot(4000, &app, &QCoreApplication::quit);
    app.exec();
    if (display.panel().isEmpty()) return 1;
    std::cout << QJsonDocument::fromVariant(display.panel()).toJson(QJsonDocument::Compact).constData() << '\n';
    return 0;
}
}

int main(int argc, char** argv) {
    if (argc == 2 && std::string_view(argv[1]) == "--live") return liveDisplay(argc, argv);
    QCoreApplication app(argc, argv);
    try {
        const QByteArray fixture = R"({"outputs":[
            {"name":"DP-1","connected":true,"enabled":true,"currentModeId":"1",
             "modes":[{"id":"1","size":{"width":1920,"height":1080},"refreshRate":240}]},
            {"name":"eDP-2","connected":true,"enabled":false},
            {"name":"eDP-1","connected":true,"enabled":true,"currentModeId":"8",
             "modes":[
                {"id":"8","size":{"width":2560,"height":1600},"refreshRate":165},
                {"id":"4","size":{"width":2560,"height":1600},"refreshRate":59.94},
                {"id":"7","size":{"width":1920,"height":1080},"refreshRate":144},
                {"id":"9","size":{"width":2560,"height":1600},"refreshRate":165},
                {"id":"bad","size":{"width":2560,"height":1600},"refreshRate":-5}
             ]}
        ]})";
        const auto panel = ananke::parseInternalDisplay(fixture);
        expect(panel.value("connector").toString() == "eDP-1", "External or disabled screen selected");
        expect(panel.value("width").toInt() == 2560 && panel.value("height").toInt() == 1600,
               "Wrong current mode size");
        expect(panel.value("refreshRate").toDouble() == 165, "Wrong current refresh rate");
        expect(panel.value("refreshRates").toList() == QVariantList{59.94, 165.0},
               "Rates must preserve fractional values, ignore other resolutions and remove duplicates");
        expect(ananke::powerRefreshRate(panel, true) == 59.94 &&
               ananke::powerRefreshRate(panel, false) == 165.0, "Wrong battery or mains refresh rate");
        auto ambiguous = panel;
        ambiguous["switchRates"] = QVariantList{};
        expect(!ananke::powerRefreshRate(ambiguous, true), "Automatic rule accepted an ambiguous mode");
        expect(ananke::parseInternalDisplay("broken json").isEmpty(), "Invalid JSON accepted");

        auto outputs = QJsonDocument::fromJson(fixture).object().value("outputs").toArray();
        auto internal = outputs.at(2).toObject();
        auto other = internal;
        other.insert("name", "eDP-3");
        outputs.append(other);
        expect(ananke::parseInternalDisplay(outputList(outputs)).isEmpty(), "Ambiguous internal outputs accepted");
        outputs.removeLast();

        internal.insert("currentModeId", "bad");
        outputs.replace(2, internal);
        expect(ananke::parseInternalDisplay(outputList(outputs)).isEmpty(), "Invalid current rate accepted");

        internal.insert("currentModeId", "missing");
        outputs.replace(2, internal);
        expect(ananke::parseInternalDisplay(outputList(outputs)).isEmpty(), "Missing current mode guessed");

        internal.insert("currentModeId", "8");
        auto modes = internal.value("modes").toArray();
        const QJsonValue duplicate = modes.at(0);
        modes.append(duplicate);
        internal.insert("modes", modes);
        outputs.replace(2, internal);
        expect(ananke::parseInternalDisplay(outputList(outputs)).isEmpty(), "Duplicate current mode accepted");

        outputs.removeLast();
        expect(ananke::parseInternalDisplay(outputList(outputs)).isEmpty(), "External-only setup guessed");
        testPreview();
        std::cout << "Internal display checks passed\n";
        return 0;
    } catch (const std::exception& error) {
        std::cerr << error.what() << '\n';
        return 1;
    }
}
