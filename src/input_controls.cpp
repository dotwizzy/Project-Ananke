#include "input_controls.hpp"
#include "fn_lock.hpp"
#include "hardware_bus.hpp"

#include <QDBusConnection>
#include <QDBusConnectionInterface>
#include <QDBusMessage>
#include <QDBusReply>
#include <QDBusVariant>
#include <QJsonArray>
#include <QJsonDocument>
#include <QJsonObject>
#include <QProcess>
#include <QRegularExpression>
#include <QtConcurrentRun>

#include <algorithm>
#include <optional>
#include <utility>

namespace {
constexpr auto devicePath = "/org/kde/KWin/InputDevice";
constexpr auto deviceInterface = "org.kde.KWin.InputDevice";
constexpr auto properties = "org.freedesktop.DBus.Properties";

std::optional<QByteArray> pulse(const QStringList& arguments) {
    QProcess process;
    process.start("/usr/bin/pactl", arguments);
    if (!process.waitForFinished(1500)) {
        if (process.state() != QProcess::NotRunning) {
            process.kill();
            process.waitForFinished(500);
        }
        return {};
    }
    if (process.exitStatus() != QProcess::NormalExit || process.exitCode()) return {};
    return process.readAllStandardOutput();
}

struct Source {
    QString name;
    bool muted;
};

QList<Source> sources() {
    const auto raw = pulse({"--format=json", "list", "sources"});
    if (!raw || raw->size() > 512 * 1024) return {};
    const auto values = QJsonDocument::fromJson(*raw).array();
    QList<Source> devices;
    for (const auto& value : values) {
        const auto item = value.toObject();
        const auto name = item.value("name").toString();
        const auto monitor = item.value("monitor_source");
        const auto muted = item.value("mute");
        if (name.isEmpty() || name.startsWith('-') || !muted.isBool() || !monitor.isString()) return {};
        if (!monitor.toString().isEmpty() || name.endsWith(".monitor")) continue;
        devices.append({name, muted.toBool()});
    }
    return devices;
}

bool hasLiveInput(const QList<Source>& devices) {
    return std::ranges::any_of(devices, [](const Source& device) { return !device.muted; });
}

bool setMute(const Source& device, bool muted) {
    return pulse({"set-source-mute", device.name, muted ? "1" : "0"}).has_value();
}

QDBusMessage get(const QDBusConnection& bus, const QString& owner, const QString& path,
                 const QString& method, const QVariantList& args) {
    auto message = QDBusMessage::createMethodCall(owner, path, properties, method);
    message.setArguments(args);
    return bus.call(message, QDBus::Block, 400);
}

struct Touchpad {
    QString path;
    bool enabled;
};

std::optional<Touchpad> touchpad(const QDBusConnection& bus, const QString& owner) {
    const QDBusReply<QDBusVariant> names = get(bus, owner, devicePath, "Get",
        {QString("org.kde.KWin.InputDeviceManager"), QString("devicesSysNames")});
    if (!names.isValid()) return {};
    const auto ids = names.value().variant().toStringList();
    if (ids.size() > 40) return {};
    static const QRegularExpression validId("^event[0-9]+$");
    std::optional<Touchpad> found;
    for (const auto& id : ids) {
        if (!validId.match(id).hasMatch()) return {};
        const QString path = QString(devicePath) + '/' + id;
        const QDBusReply<QVariantMap> reply = get(bus, owner, path, "GetAll", {QString(deviceInterface)});
        if (!reply.isValid()) return {};
        const auto data = reply.value();
        if (!data.value("touchpad").toBool()) continue;
        if (found || !data.value("enabled").isValid()) return {};
        found = Touchpad{path, data.value("enabled").toBool()};
    }
    return found;
}
}

InputControls::InputControls(bool demo) : demo_(demo) {
    if (demo_) {
        state_ = {1, 0, true, 0};
        return;
    }
    connect(&watcher_, &QFutureWatcher<State>::finished, this, [this] {
        state_ = watcher_.result();
        pending_ = false;
        if (queued_ != Command::Read) {
            const auto command = std::exchange(queued_, Command::Read);
            start(command, expected_);
            return;
        }
        if (writing_ && !state_.confirmed) status_ = tr("The device did not confirm the change.");
        writing_ = false;
        emit changed();
    });
    connect(&timer_, &QTimer::timeout, this, &InputControls::refresh);
    timer_.start(3000);
    refresh();
}

void InputControls::setMonitoring(bool enabled) {
    if (enabled == timer_.isActive()) return;
    if (enabled && !demo_) {
        timer_.start();
        refresh();
    } else {
        timer_.stop();
    }
}

void InputControls::refresh() {
    if (!demo_ && !pending_) start(Command::Read);
}

void InputControls::toggleMicrophone() {
    if (!demo_ && !writing_ && state_.microphone >= 0) start(Command::Microphone, state_.microphone == 1);
}

void InputControls::toggleTouchpad() {
    if (!demo_ && !writing_ && state_.touchpadLock >= 0) start(Command::Touchpad, state_.touchpadLock == 0);
}

void InputControls::toggleFnLock() {
    if (!demo_ && !writing_ && state_.fnLock >= 0) start(Command::FnLock, state_.fnLock == 1);
}

void InputControls::start(Command command, bool expected) {
    if (command != Command::Read) {
        status_.clear();
        writing_ = true;
        emit changed();
    }
    if (pending_) {
        queued_ = command;
        expected_ = expected;
        return;
    }
    pending_ = true;
    watcher_.setFuture(QtConcurrent::run(&InputControls::query, command, expected));
}

InputControls::State InputControls::query(Command command, bool expected) {
    State state;
    if (command == Command::FnLock) {
        auto request = QDBusMessage::createMethodCall(ananke::hardwareServiceName, ananke::hardwareObjectPath,
                                                     ananke::hardwareInterface, ananke::setFnLockMethod);
        request << expected << !expected;
        request.setInteractiveAuthorizationAllowed(false);
        const QDBusReply<bool> reply = QDBusConnection::systemBus().call(request, QDBus::Block, 4000);
        state.fnLock = ananke::readFnLock();
        state.confirmed = reply.isValid() && reply.value() && state.fnLock == int(!expected);
    } else {
        state.fnLock = ananke::readFnLock();
    }
    auto devices = sources();
    if (command == Command::Microphone && !devices.isEmpty() && hasLiveInput(devices) == expected) {
        const bool mute = expected;
        QList<Source> changed;
        bool success = true;
        for (const auto& device : devices) {
            if (device.muted == mute) continue;
            if (!setMute(device, mute)) { success = false; break; }
            changed.append(device);
        }
        devices = sources();
        state.confirmed = success && !devices.isEmpty() &&
            std::ranges::all_of(devices, [mute](const Source& device) { return device.muted == mute; });
        if (!state.confirmed) {
            for (const auto& device : changed) setMute(device, device.muted);
            devices = sources();
        }
    }
    state.microphone = devices.isEmpty() ? -1 : int(hasLiveInput(devices));

    const auto bus = QDBusConnection::sessionBus();
    if (!bus.interface()) return state;
    const QDBusReply<QString> owner = bus.interface()->serviceOwner("org.kde.KWin");
    if (!owner.isValid()) return state;
    auto pad = touchpad(bus, owner.value());
    if (command == Command::Touchpad && pad && pad->enabled == expected) {
        const QDBusReply<void> response = get(bus, owner.value(), pad->path, "Set",
            {QString(deviceInterface), QString("enabled"), QVariant::fromValue(QDBusVariant(!expected))});
        const auto observed = touchpad(bus, owner.value());
        state.confirmed = response.isValid() && observed && observed->path == pad->path
                          && observed->enabled != expected;
        pad = observed;
    }
    state.touchpadLock = pad ? int(!pad->enabled) : -1;
    return state;
}
