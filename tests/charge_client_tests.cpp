#include "gui_backend.hpp"

#include <QCoreApplication>
#include <QDBusMessage>
#include <QDBusVirtualObject>
#include <QElapsedTimer>
#include <QThread>

#include <atomic>
#include <iostream>
#include <stdexcept>

namespace {
void expect(bool value, const char* message) {
    if (!value) throw std::runtime_error(message);
}

template<typename Predicate>
void waitFor(Predicate predicate, const char* message) {
    QElapsedTimer deadline;
    deadline.start();
    while (!predicate() && deadline.elapsed() < 3000) {
        QCoreApplication::processEvents();
        QThread::msleep(2);
    }
    expect(predicate(), message);
}

class SimulatedHardware final : public QDBusVirtualObject {
public:
    QString introspect(const QString&) const override { return {}; }
    bool handleMessage(const QDBusMessage& message, const QDBusConnection&) override {
        if (message.interface() != ananke::hardwareInterface ||
            message.member() != ananke::setChargeModeMethod) return false;
        ++calls;
        request = message;
        return true;
    }

    int calls = 0;
    QDBusMessage request;
};

QString modeIn(const Backend& backend) {
    return backend.snapshot().value("chargeModes").toMap().value("current").toString();
}
}

int main(int argc, char** argv) {
    QCoreApplication app(argc, argv);
    try {
        auto client = QDBusConnection::sessionBus();
        auto server = QDBusConnection::connectToBus(QDBusConnection::SessionBus, "ananke-test-hardware");
        expect(client.isConnected() && server.isConnected(), "Private D-Bus must be connected");
        SimulatedHardware hardware;
        std::atomic<unsigned> mode{0};
        auto read = [&mode] {
            ananke::Snapshot snapshot;
            snapshot.mode = "live-read-only";
            snapshot.targetHardware = true;
            const auto value = mode.load();
            snapshot.chargeModes = ananke::ChargeModes{
                {"Fast", "Standard", "Long_Life"},
                value == 0 ? "Standard" : value == 1 ? "Long_Life" : "Fast"
            };
            return snapshot;
        };
        {
            Backend unavailable(false, client, read);
            waitFor([&] { return !unavailable.busy(); }, "Initial probe did not finish");
            expect(!unavailable.canChangeConservation(), "Missing service enabled writes");
            unavailable.setConservation(true);
            expect(!unavailable.chargeBusy(), "Missing service allowed a request");
        }

        expect(server.registerVirtualObject(ananke::hardwareObjectPath, &hardware), "Register test object");
        expect(server.registerService(ananke::hardwareServiceName), "Register test service");
        Backend backend(false, client, read);
        waitFor([&] { return backend.canChangeConservation(); }, "Available service not detected");

        backend.setConservation(true);
        waitFor([&] { return hardware.calls == 1; }, "Expected a charge command");
        const auto args = hardware.request.arguments();
        expect(hardware.request.signature() == "uu" && args.at(0).toUInt() == 0 && args.at(1).toUInt() == 1,
               "Wrong expected or requested mode sent");
        expect(hardware.request.isInteractiveAuthorizationAllowed(), "Polkit prompt was not requested");
        expect(backend.chargeBusy() && modeIn(backend) == "Standard", "State changed before authorization");
        backend.setConservation(false);
        backend.refresh();
        expect(hardware.calls == 1 && !backend.canChangeConservation(), "A pending request must lock the control");

        server.send(hardware.request.createErrorReply(
            QString(ananke::hardwareErrorPrefix) + "AuthorizationFailed", "Cancelled"));
        waitFor([&] { return !backend.busy(); }, "Authorization error did not refresh the state");
        expect(modeIn(backend) == "Standard" && backend.chargeStatus().contains("Authorization"),
               "Cancellation changed the displayed state");

        backend.setConservation(true);
        waitFor([&] { return hardware.calls == 2; }, "Expected another charge command");
        server.send(hardware.request.createReply(QVariant::fromValue(1u)));
        waitFor([&] { return !backend.busy(); }, "Missing readback did not finish");
        expect(modeIn(backend) == "Standard" && backend.chargeStatus().contains("did not confirm"),
               "A reply alone was treated as a change");

        backend.setConservation(true);
        waitFor([&] { return hardware.calls == 3; }, "Expected a third charge command");
        mode = 1;
        server.send(hardware.request.createReply(QVariant::fromValue(1u)));
        waitFor([&] { return !backend.busy(); }, "Readback did not finish");
        expect(modeIn(backend) == "Long_Life" && backend.chargeStatus() == "Change confirmed by the driver",
               "Confirmed readback did not update the UI snapshot");

        backend.setConservation(false);
        waitFor([&] { return hardware.calls == 4; }, "Expected a restore command");
        expect(hardware.request.arguments().at(0).toUInt() == 1 &&
               hardware.request.arguments().at(1).toUInt() == 0, "Restore used stale parameters");
        mode = 2;
        server.send(hardware.request.createErrorReply(
            QString(ananke::hardwareErrorPrefix) + "StateChanged", "Changed elsewhere"));
        waitFor([&] { return !backend.busy(); }, "External change did not finish");
        expect(modeIn(backend) == "Fast" && !backend.canChangeConservation(),
               "Fast mode must prevent a conservation request");

        expect(backend.canChangeRapidCharge(), "Fast mode should permit returning to Standard");
        backend.setRapidCharge(false);
        waitFor([&] { return hardware.calls == 5; }, "Expected a rapid restore command");
        expect(hardware.request.arguments().at(0).toUInt() == 2 &&
               hardware.request.arguments().at(1).toUInt() == 0, "Rapid restore used stale parameters");
        mode = 0;
        server.send(hardware.request.createReply(QVariant::fromValue(0u)));
        waitFor([&] { return !backend.busy(); }, "Rapid restore readback did not finish");
        expect(modeIn(backend) == "Standard" && backend.canChangeConservation(),
               "Returning to Standard did not unlock conservation");

        backend.setRapidCharge(true);
        waitFor([&] { return hardware.calls == 6; }, "Expected a rapid charge command");
        expect(hardware.request.arguments().at(0).toUInt() == 0 &&
               hardware.request.arguments().at(1).toUInt() == 2, "Rapid charge used wrong parameters");
        mode = 2;
        server.send(hardware.request.createReply(QVariant::fromValue(2u)));
        waitFor([&] { return !backend.busy(); }, "Rapid charge readback did not finish");
        expect(modeIn(backend) == "Fast" && backend.canChangeRapidCharge() &&
               !backend.canChangeConservation(), "Fast charge must keep conservation locked");

        mode = 0;
        Backend demo(true, client, read);
        waitFor([&] { return !demo.busy(); }, "Demo probe did not finish");
        demo.setConservation(true);
        demo.setRapidCharge(true);
        expect(!demo.chargeBusy() && !demo.canChangeConservation() && !demo.canChangeRapidCharge(), "Demo attempted a hardware command");
        std::cout << "Charge client checks passed\n";
        return 0;
    } catch (const std::exception& error) {
        std::cerr << error.what() << '\n';
        return 1;
    }
}
