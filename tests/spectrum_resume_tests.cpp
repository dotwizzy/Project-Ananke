#include "spectrum_bus.hpp"
#include "spectrum_client.hpp"

#include <QCoreApplication>
#include <QDBusMessage>
#include <QDBusVirtualObject>
#include <QElapsedTimer>
#include <QThread>

#include <iostream>
#include <stdexcept>

namespace {

void expect(bool value, const char* message) {
    if (!value) throw std::runtime_error(message);
}

template<typename Condition>
void waitFor(Condition condition, const char* message, int timeout = 3000) {
    QElapsedTimer elapsed;
    elapsed.start();
    while (!condition() && elapsed.elapsed() < timeout) {
        QCoreApplication::processEvents();
        QThread::msleep(2);
    }
    expect(condition(), message);
}

void runFor(int milliseconds) {
    QElapsedTimer elapsed;
    elapsed.start();
    while (elapsed.elapsed() < milliseconds) {
        QCoreApplication::processEvents();
        QThread::msleep(2);
    }
}

class SimulatedSpectrum final : public QDBusVirtualObject {
public:
    QString introspect(const QString&) const override { return {}; }
    bool handleMessage(const QDBusMessage& request, const QDBusConnection& connection) override {
        if (request.interface() != ananke::spectrumInterface) return false;
        if (request.member() == "ReadState") {
            ++reads;
            pending = request;
            return true;
        }
        ++writes;
        return connection.send(request.createErrorReply(QDBusError::Failed, "Unexpected Spectrum write"));
    }

    void reply(const QDBusConnection& connection, int slot, int brightness) {
        const QVariantMap state{{"slot", slot}, {"brightness", brightness}, {"confirmed", true}};
        expect(connection.send(pending.createReply(QVariant(state))), "Could not send Spectrum state");
        pending = {};
    }

    void unavailable(const QDBusConnection& connection) {
        expect(connection.send(pending.createErrorReply(QDBusError::Failed, "Keyboard reconnecting")),
               "Could not send Spectrum error");
        pending = {};
    }

    int reads = 0;
    int writes = 0;
    QDBusMessage pending;
};

void sleepSignal(const QDBusConnection& server, bool preparing) {
    auto signal = QDBusMessage::createSignal("/org/freedesktop/login1", "org.freedesktop.login1.Manager", "PrepareForSleep");
    signal << preparing;
    expect(server.send(signal), "Could not send simulated logind signal");
}

}

int main(int argc, char** argv) {
    QCoreApplication app(argc, argv);
    try {
        auto client = QDBusConnection::sessionBus();
        auto server = QDBusConnection::connectToBus(QDBusConnection::SessionBus, "ananke-test-spectrum");
        expect(client.isConnected() && server.isConnected(), "Private D-Bus must be connected");
        SimulatedSpectrum keyboard;
        expect(server.registerService("org.freedesktop.login1"), "Could not register simulated logind");
        expect(server.registerService(ananke::spectrumServiceName), "Could not register simulated Spectrum");
        expect(server.registerVirtualObject(ananke::spectrumObjectPath, &keyboard), "Could not register Spectrum object");

        SpectrumClient spectrum(false, client);
        spectrum.setMonitoring(true);
        waitFor([&] { return keyboard.reads == 1; }, "Initial read missing");
        keyboard.reply(server, 1, 9);
        waitFor([&] { return spectrum.slot() == 1 && spectrum.brightness() == 9; }, "Initial state missing");

        spectrum.setMonitoring(false);
        spectrum.setMonitoring(true);
        waitFor([&] { return keyboard.reads == 2; }, "Second read missing");
        spectrum.selectSlot(3);
        expect(spectrum.busy() && keyboard.writes == 0, "Write should be queued behind the read");
        sleepSignal(server, true);
        waitFor([&] { return spectrum.slot() == -1 && spectrum.brightness() == -1 && spectrum.busy(); },
                "Sleep should invalidate the controls");
        keyboard.reply(server, 1, 9);
        runFor(300);
        expect(spectrum.slot() == -1 && keyboard.reads == 2 && keyboard.writes == 0,
               "Pre-sleep reply or queued write crossed the sleep boundary");

        sleepSignal(server, false);
        waitFor([&] { return keyboard.reads == 3; }, "Resume read missing");
        keyboard.unavailable(server);
        runFor(250);
        expect(spectrum.busy() && keyboard.reads == 3, "Retry should have a delay");
        waitFor([&] { return keyboard.reads == 4; }, "Resume retry missing");
        keyboard.reply(server, 2, 6);
        waitFor([&] { return spectrum.slot() == 2 && spectrum.brightness() == 6 && !spectrum.busy(); },
                "Fresh Spectrum state did not unlock controls");
        expect(spectrum.status().isEmpty() && keyboard.writes == 0, "Recovery left unexpected status or replayed a write");

        spectrum.setMonitoring(false);
        sleepSignal(server, true);
        waitFor([&] { return spectrum.slot() == -1; }, "Sleeping while hidden did not invalidate state");
        sleepSignal(server, false);
        runFor(400);
        expect(keyboard.reads == 4, "A hidden dashboard polled Spectrum after resume");
        spectrum.setMonitoring(true);
        waitFor([&] { return keyboard.reads == 5; }, "Showing the dashboard did not recover Spectrum");
        keyboard.reply(server, 2, 6);
        waitFor([&] { return !spectrum.busy() && spectrum.slot() == 2; }, "Visible state did not recover");
    } catch (const std::exception& error) {
        std::cerr << error.what() << '\n';
        return 1;
    }
}
