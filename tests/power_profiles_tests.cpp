#include "power_profiles.hpp"
#include "power_automation.hpp"

#include <QCoreApplication>
#include <QDBusMessage>
#include <QDBusMetaType>
#include <QDBusVariant>
#include <QDBusVirtualObject>
#include <QElapsedTimer>
#include <QDir>
#include <QFile>
#include <QThread>
#include <QTimer>
#include <QTemporaryDir>

#include <functional>
#include <iostream>
#include <stdexcept>
#include <string_view>

namespace {

constexpr auto name = "org.freedesktop.UPower.PowerProfiles";
constexpr auto path = "/org/freedesktop/UPower/PowerProfiles";

void require(bool condition, const char* message) {
    if (!condition) throw std::runtime_error(message);
}

void waitFor(const std::function<bool()>& predicate, const char* message) {
    QElapsedTimer timer;
    timer.start();
    while (!predicate() && timer.elapsed() < 4000) {
        QCoreApplication::processEvents();
        QThread::msleep(2);
    }
    require(predicate(), message);
}

class FakeProfiles final : public QDBusVirtualObject {
public:
    QString introspect(const QString&) const override { return {}; }

    bool handleMessage(const QDBusMessage& message, const QDBusConnection& bus) override {
        if (message.interface() != "org.freedesktop.DBus.Properties") return false;
        if (message.member() == "GetAll") {
            QList<QVariantMap> profiles{{{"Profile", QString("balanced")}}, {{"Profile", QString("power-saver")}}};
            if (offerPerformance) profiles.append(QVariantMap{{"Profile", QString("performance")}});
            QList<QVariantMap> holds;
            if (held) holds.append(QVariantMap{{"Profile", QString("balanced")}});
            const QVariantMap props{{"ActiveProfile", active},
                                    {"Profiles", QVariant::fromValue(profiles)},
                                    {"ActiveProfileHolds", QVariant::fromValue(holds)}};
            return bus.send(message.createReply(QVariant(props)));
        }
        if (message.member() != "Set") return false;
        ++writes;
        const auto args = message.arguments();
        correctlyAddressed = message.signature() == "ssv" && args.at(0).toString() == name &&
                             args.at(1).toString() == "ActiveProfile";
        interactive = message.isInteractiveAuthorizationAllowed();
        if (acceptChange) active = qvariant_cast<QDBusVariant>(args.at(2)).variant().toString();
        return bus.send(message.createReply());
    }

    QString active = "balanced";
    bool held = false;
    bool acceptChange = false;
    bool correctlyAddressed = false;
    bool interactive = false;
    bool offerPerformance = false;
    int writes = 0;
};

constexpr auto powerName = "org.freedesktop.UPower";
constexpr auto powerPath = "/org/freedesktop/UPower";
constexpr auto properties = "org.freedesktop.DBus.Properties";

class FakePower final : public QDBusVirtualObject {
public:
    QString introspect(const QString&) const override { return {}; }

    bool handleMessage(const QDBusMessage& message, const QDBusConnection& bus) override {
        if (message.interface() != properties || message.member() != "Get" ||
            message.arguments() != QVariantList{QString(powerName), QString("OnBattery")}) return false;
        return bus.send(message.createReply(QVariant::fromValue(QDBusVariant(onBattery))));
    }

    void setBattery(bool value, const QDBusConnection& bus) {
        onBattery = value;
        auto signal = QDBusMessage::createSignal(powerPath, properties, "PropertiesChanged");
        signal << QString(powerName) << QVariantMap{{"OnBattery", value}} << QStringList{};
        bus.send(signal);
    }

    bool onBattery = false;
};

}

int main(int argc, char** argv) {
    QCoreApplication app(argc, argv);
    qDBusRegisterMetaType<QList<QVariantMap>>();
    try {
        if (argc == 2 && std::string_view(argv[1]) == "--live") {
            PowerProfiles profiles(false);
            waitFor([&] { return !profiles.active().isEmpty(); }, "System profiles unavailable");
            std::cout << profiles.active().toStdString() << " / "
                      << profiles.choices().join(", ").toStdString() << '\n';
            return 0;
        }
        auto server = QDBusConnection::connectToBus(QDBusConnection::SessionBus, "ananke-test-profiles");
        FakeProfiles fake;
        require(server.registerVirtualObject(path, &fake) && server.registerService(name), "Could not register fixture");
        PowerProfiles profiles(false, QDBusConnection::sessionBus());
        waitFor([&] { return profiles.active() == "balanced"; }, "Initial profile not read");
        require(!profiles.choices().contains("performance"), "Unsupported profile offered");

        fake.held = true;
        profiles.select("power-saver");
        waitFor([&] { return !profiles.busy(); }, "Hold check did not finish");
        require(profiles.held() && fake.writes == 0, "New hold was overridden");

        fake.held = false;
        profiles.refresh();
        waitFor([&] { return !profiles.held(); }, "Hold release not read");
        profiles.select("power-saver");
        require(profiles.busy() && profiles.active() == "balanced", "Optimistic profile update");
        waitFor([&] { return !profiles.busy(); }, "Request did not finish");
        require(fake.writes == 1 && fake.correctlyAddressed && fake.interactive && profiles.active() == "balanced" &&
                profiles.status().contains("did not confirm"), "Readback mismatch not reported");

        fake.acceptChange = true;
        profiles.select("power-saver");
        waitFor([&] { return !profiles.busy(); }, "Change did not finish");
        require(fake.writes == 2 && profiles.active() == "power-saver" &&
                profiles.status() == "System profile confirmed", "Confirmed profile not shown");

        // A read that finds nothing new does not wake the interface.
        int notifications = 0;
        const auto counter = QObject::connect(&profiles, &PowerProfiles::changed, [&] { ++notifications; });
        bool reading = true;
        const auto settledRead = [&] { reading = false; };
        QTimer::singleShot(300, settledRead);
        profiles.refresh();
        waitFor([&] { return !reading; }, "Quiet read did not finish");
        require(notifications == 0, "An unchanged profile was announced");

        // A change made elsewhere arrives through PropertiesChanged, long
        // before the fallback poll.
        fake.active = "balanced";
        auto announced = QDBusMessage::createSignal(path, "org.freedesktop.DBus.Properties", "PropertiesChanged");
        announced << QString(name) << QVariantMap{{"ActiveProfile", QString("balanced")}} << QStringList{};
        server.send(announced);
        waitFor([&] { return profiles.active() == "balanced"; }, "Profile change signal not followed");
        require(notifications == 1, "Profile change not announced once");
        fake.active = "power-saver";
        server.send(announced);
        waitFor([&] { return profiles.active() == "power-saver"; }, "Second profile signal not followed");
        require(notifications == 2, "Second profile change not announced once");
        QObject::disconnect(counter);

        PowerProfiles demo(true, QDBusConnection::sessionBus());
        demo.select("power-saver");
        require(!demo.busy() && demo.active() == "balanced", "Demo attempted a real change");

        FakePower source;
        require(server.registerVirtualObject(powerPath, &source) && server.registerService(powerName),
                "Could not register power source fixture");
        QTemporaryDir folder;
        require(folder.isValid(), "Could not create settings fixture");
        QSettings settings(folder.filePath("settings.ini"), QSettings::IniFormat);
        PowerAutomation automation(false, profiles, QDBusConnection::sessionBus(), settings, folder.path());
        require(!automation.enabled(), "Automation enabled by default");
        automation.setChoice(false, 1);
        automation.setChoice(true, 2);
        automation.setChoice(true, 3);
        require(automation.batteryChoice() == 2, "Performance accepted on battery");
        automation.setEnabled(true);
        waitFor([&] { return automation.status() == "The requested profile is already active"; },
                "Initial mains rule did not settle");
        require(fake.writes == 2, "Automation wrote an already active profile");

        fake.held = true;
        profiles.refresh();
        waitFor([&] { return profiles.held(); }, "Hold fixture did not activate");
        source.setBattery(true, server);
        waitFor([&] { return automation.status() == "Waiting for the desktop power service"; },
                "Battery event did not queue a profile");
        require(fake.writes == 2, "Automation overrode a held profile");
        fake.held = false;
        profiles.refresh();
        waitFor([&] { return automation.status() == "Profile confirmed by the desktop"; },
                "Battery profile did not settle after hold release");
        require(fake.writes == 3 && !fake.interactive && profiles.active() == "balanced",
                "Battery profile not applied silently");

        source.setBattery(false, server);
        waitFor([&] { return profiles.active() == "power-saver"; }, "Mains profile not applied");
        automation.setEnabled(false);
        source.setBattery(true, server);
        QElapsedTimer idle;
        idle.start();
        while (idle.elapsed() < 700) {
            QCoreApplication::processEvents();
            QThread::msleep(2);
        }
        require(fake.writes == 4 && !settings.value("PowerAutomation/enabled").toBool(),
                "Disabled automation applied a new profile");

        automation.setChoice(false, 0);
        automation.setChoice(true, 0);
        source.setBattery(false, server);
        waitFor([&] { return automation.powerSource() == 0; }, "Mains not available for game test");
        fake.offerPerformance = true;
        profiles.select("balanced");
        waitFor([&] { return profiles.active() == "balanced"; }, "Initial game baseline not confirmed");
        require(automation.saveGameRule("TestGame.EXE", 1), "Could not store a valid game rule");
        require(automation.gameRules().size() == 1, "Unexpected number of game rules");
        require(!automation.saveGameRule("bad", 4), "Unrecognized game profile was accepted");

        const QString process = folder.filePath("1234");
        require(QDir().mkpath(process), "Could not initialize fake process");
        const auto spawn = [&] {
            QFile input(process + "/cmdline");
            require(input.open(QIODevice::WriteOnly) &&
                    input.write(QByteArray("Z:\\games\\TESTGAME.exe\0", 22)) == 22,
                    "Could not write fake process");
        };
        spawn();
        automation.setEnabled(true);
        waitFor([&] { return profiles.active() == "power-saver" && automation.activeGame() == "testgame"; },
                "Game did not select its own profile");
        require(QFile::remove(process + "/cmdline"), "Could not close fake game");
        waitFor([&] { return profiles.active() == "balanced" && automation.activeGame().isEmpty(); },
                "Game profile was not restored on exit");

        spawn();
        waitFor([&] { return profiles.active() == "power-saver"; }, "Second game start not detected");
        profiles.select("performance");
        waitFor([&] { return profiles.active() == "performance"; }, "Manual profile not applied");
        require(QFile::remove(process + "/cmdline"), "Could not close second fake game");
        waitFor([&] { return automation.activeGame().isEmpty(); }, "Second game exit not detected");
        require(profiles.active() == "performance", "Game exit undid a manual profile selection");
        automation.setEnabled(false);
        std::cout << "Power profile checks passed\n";
        return 0;
    } catch (const std::exception& error) {
        std::cerr << error.what() << '\n';
        return 1;
    }
}
