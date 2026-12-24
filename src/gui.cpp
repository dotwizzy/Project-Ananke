#include "gui_backend.hpp"
#include "power_profiles.hpp"
#include "power_automation.hpp"
#include "performance_client.hpp"
#include "refresh_automation.hpp"
#include "screen_brightness.hpp"
#include "spectrum_client.hpp"
#include "display_info.hpp"
#include "desktop.hpp"
#include "desktop_apps.hpp"
#include "input_controls.hpp"
#include "hdr_control.hpp"
#include "audio_control.hpp"
#include "system_health.hpp"

#include <QApplication>
#include <QDBusConnection>
#include <QDBusMessage>
#include <QQmlApplicationEngine>
#include <QQmlContext>
#include <QQuickStyle>
#include <QQuickWindow>
#include <QTimer>
#include <QWindow>

#include <malloc.h>

int main(int argc,char** argv) {
    QApplication app(argc,argv);
    QCoreApplication::setApplicationName("Ananke Linux");
    QCoreApplication::setApplicationVersion("0.1.0");
    QGuiApplication::setDesktopFileName("io.github.dotwizzy.AnankeLinux");
    QQuickStyle::setStyle("Basic");
    const auto arguments = app.arguments().mid(1);
    const bool demo = arguments.contains("--demo");
    const bool startup = arguments == QStringList{"--tray"};
    const bool keyboardPreview = arguments == QStringList{"--demo", "--keyboard"};
    const bool systemPreview = arguments == QStringList{"--demo", "--system"};
    const bool audioPreview = arguments == QStringList{"--demo", "--audio"};
    const bool radeonPreview = arguments == QStringList{"--demo", "--radeon"};
    const bool appsPreview = arguments == QStringList{"--demo", "--apps"};
    const bool fansPreview = arguments == QStringList{"--demo", "--fans"};
    if (!arguments.isEmpty() && arguments != QStringList{"--demo"} && !keyboardPreview && !systemPreview &&
        !audioPreview && !radeonPreview && !appsPreview && !fansPreview && !startup)
        return 1;
    const QString desktopName = "io.github.dotwizzy.AnankeLinux";
    auto sessionBus = QDBusConnection::sessionBus();
    const bool ownsName = sessionBus.registerService(desktopName);
    if (sessionBus.isConnected() && !ownsName) {
        if (startup) return 0;
        const auto activate = QDBusMessage::createMethodCall(desktopName, "/Ananke", desktopName, "Activate");
        return sessionBus.call(activate, QDBus::Block, 4000).type() == QDBusMessage::ReplyMessage ? 0 : 1;
    }

    const QIcon icon(":/packaging/icons/ananke-256.png");
    app.setWindowIcon(icon);
    Backend backend(demo);
    ananke::DisplayInfo displayInfo(demo);
    PowerProfiles powerProfiles(demo);
    PowerAutomation automation(demo, powerProfiles);
    PerformanceClient performance(demo);
    QObject::connect(&performance, &PerformanceClient::settled, &backend, &Backend::refresh);
    QObject::connect(&performance, &PerformanceClient::settled, &powerProfiles, &PowerProfiles::refresh);
    ananke::RefreshAutomation refreshAutomation(demo, automation, displayInfo);
    ScreenBrightness screenBrightness(demo);
    SpectrumClient spectrum(demo);
    InputControls inputControls(demo);
    HdrControl hdr(demo);
    AudioControl audio(demo);
    SystemHealth systemHealth(demo);
    Desktop desktop(icon, powerProfiles, demo);
    DesktopApps desktopApps(demo);
    desktopApps.refresh();
    if (ownsName && !sessionBus.registerObject("/Ananke", desktopName, &desktop, QDBusConnection::ExportScriptableSlots))
        return 1;
    QObject::connect(&backend, &Backend::snapshotChanged, &desktop, [&] {
        const auto snapshot = backend.snapshot();
        const auto profile = snapshot.value("profile").toString();
        const auto labels = QVariantMap{{"low-power", "Quiet"}, {"balanced", "Balanced"},
                                        {"performance", "Performance"}, {"max-power", "Extreme"}, {"custom", "Custom"}};
        desktop.setStatus(labels.value(profile).toString());
    });
    QObject::connect(&powerProfiles, &PowerProfiles::profileSettled, &backend, &Backend::refresh);
    // The NVIDIA driver has no hwmon sensor: the RTX line of the fan chart
    // takes the temperature nvidia-smi gave, when it was allowed to ask.
    QObject::connect(&systemHealth, &SystemHealth::rtxChanged, &backend, [&] {
        const auto rtx = systemHealth.rtx();
        backend.setRtxTemperature(rtx.value("access") == "read" ? rtx.value("temperature") : QVariant{});
    });
    QQmlApplicationEngine engine;
    engine.rootContext()->setContextProperty("backend",&backend);
    engine.rootContext()->setContextProperty("displayInfo", &displayInfo);
    engine.rootContext()->setContextProperty("powerProfiles", &powerProfiles);
    engine.rootContext()->setContextProperty("screenBrightness", &screenBrightness);
    engine.rootContext()->setContextProperty("spectrum", &spectrum);
    engine.rootContext()->setContextProperty("desktop", &desktop);
    engine.rootContext()->setContextProperty("desktopApps", &desktopApps);
    engine.rootContext()->setContextProperty("inputControls", &inputControls);
    engine.rootContext()->setContextProperty("automation", &automation);
    engine.rootContext()->setContextProperty("refreshAutomation", &refreshAutomation);
    engine.rootContext()->setContextProperty("performanceControl", &performance);
    engine.rootContext()->setContextProperty("hdrControl", &hdr);
    engine.rootContext()->setContextProperty("audioControl", &audio);
    engine.rootContext()->setContextProperty("systemHealth", &systemHealth);
    engine.setInitialProperties({{"showAtStartup", !startup || !desktop.trayAvailable()}});
    engine.loadFromModule("Ananke","Main");
    if(engine.rootObjects().isEmpty()) return 1;
    auto* window = qobject_cast<QWindow*>(engine.rootObjects().first());
    if (!window) return 1;
    // A hidden window keeps no graphics context or scene: both are rebuilt
    // when it opens again, a fraction of a second, instead of holding the
    // driver's memory for as long as Ananke sits in the tray.
    if (auto* scene = qobject_cast<QQuickWindow*>(window)) {
        scene->setPersistentGraphics(false);
        scene->setPersistentSceneGraph(false);
    }
    auto* quickPanel = window->findChild<QWindow*>("quickPanelWindow");
    auto* overlay = window->findChild<QWindow*>("telemetryOverlayWindow");
    QObject monitoringContext;
    const auto anyVisible = [&] {
        return (window->isVisible() && window->visibility() != QWindow::Minimized) ||
               (quickPanel && quickPanel->isVisible()) || (overlay && overlay->isVisible());
    };
    // Back in the tray, hand back what the closed pages used: the scene's
    // render caches, unreachable JavaScript objects and the free heap the
    // allocator kept. Without it the process stayed at its largest size.
    QTimer releaseTimer;
    releaseTimer.setSingleShot(true);
    releaseTimer.setInterval(1000);
    QObject::connect(&releaseTimer, &QTimer::timeout, &monitoringContext, [&] {
        if (anyVisible()) return;
        if (auto* scene = qobject_cast<QQuickWindow*>(window)) scene->releaseResources();
        engine.collectGarbage();
#ifdef __GLIBC__   // musl, as in Alpine, has no such call
        malloc_trim(0);
#endif
    });
    const auto updateMonitoring = [&] {
        const bool mainVisible = window->isVisible() && window->visibility() != QWindow::Minimized;
        const bool quickVisible = quickPanel && quickPanel->isVisible();
        // Brightness and input follow the page that shows them, from Main.qml.
        backend.setMonitoring(mainVisible || quickVisible || (overlay && overlay->isVisible()));
        if (anyVisible()) releaseTimer.stop();
        else releaseTimer.start();
    };
    QObject::connect(window, &QWindow::visibilityChanged, &monitoringContext, updateMonitoring);
    if (quickPanel) QObject::connect(quickPanel, &QWindow::visibleChanged, &monitoringContext, updateMonitoring);
    if (overlay) QObject::connect(overlay, &QWindow::visibleChanged, &monitoringContext, updateMonitoring);
    updateMonitoring();
    if (keyboardPreview) window->setProperty("currentPage", 3);
    if (systemPreview) window->setProperty("currentPage", 7);
    if (audioPreview) window->setProperty("currentPage", 5);
    if (appsPreview) window->setProperty("currentPage", 8);
    if (fansPreview) window->setProperty("currentPage", 2);
    if (radeonPreview) {
        window->setProperty("currentPage", 6);
        window->setProperty("radeonSection", 1);
    }
    return app.exec();
}
