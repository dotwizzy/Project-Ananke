#include "performance_client.hpp"
#include "hardware_bus.hpp"

#include <QDBusConnection>
#include <QDBusMessage>
#include <QDBusPendingCallWatcher>
#include <QDBusPendingReply>

void PerformanceClient::select(const QString& expected, const QString& requested) {
    request("SetPerformanceProfile", {expected, requested});
}

void PerformanceClient::apply(const QVariantMap& expected, const QVariantMap& requested) {
    if (!expected.isEmpty() && expected.size() == requested.size())
        request("SetPerformanceLimits", {expected, requested});
}

void PerformanceClient::setFanMode(int seconds) { request("SetFanMode", {seconds}); }

void PerformanceClient::refreshFans() {
    if (demo_ || readingFans_) return;
    auto message = QDBusMessage::createMethodCall(ananke::hardwareServiceName, ananke::hardwareObjectPath,
                                                  ananke::hardwareInterface, "ReadFanMode");
    auto* watcher = new QDBusPendingCallWatcher(QDBusConnection::systemBus().asyncCall(message, 2500), this);
    readingFans_ = true;
    connect(watcher, &QDBusPendingCallWatcher::finished, this, [this, watcher] {
        const QDBusPendingReply<QVariantMap> reply = *watcher;
        readingFans_ = false;
        watcher->deleteLater();
        if (!reply.isValid()) return;
        const auto state = reply.value();
        const int mode = state.value("mode").toInt();
        const int seconds = state.value("seconds").toInt();
        if (fanMode_ == mode && fanSeconds_ == seconds) return;
        fanMode_ = mode;
        fanSeconds_ = seconds;
        emit changed();
    });
}

void PerformanceClient::request(const QString& method, const QVariantList& arguments) {
    if (demo_ || busy_) return;
    auto message = QDBusMessage::createMethodCall(ananke::hardwareServiceName, ananke::hardwareObjectPath,
                                                  ananke::hardwareInterface, method);
    message.setArguments(arguments);
    message.setInteractiveAuthorizationAllowed(true);
    auto* watcher = new QDBusPendingCallWatcher(QDBusConnection::systemBus().asyncCall(message, 100000), this);
    busy_ = true;
    status_ = tr("Waiting for administrator authorization…");
    emit changed();
    connect(watcher, &QDBusPendingCallWatcher::finished, this, [this, watcher, method] {
        const QDBusPendingReply<bool> result = *watcher;
        const bool confirmed = result.isValid() && result.value();
        status_ = confirmed ? tr("Change confirmed by the driver")
                  : result.isError() ? result.error().message() : tr("The driver did not confirm the change");
        busy_ = false;
        watcher->deleteLater();
        if (confirmed && method == "SetPerformanceLimits") emit limitsApplied();
        emit changed();
        emit settled();
        if (method == "SetFanMode") refreshFans();
    });
}
