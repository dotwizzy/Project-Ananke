#include "power_profiles.hpp"

#include <QDBusArgument>
#include <QDBusMessage>
#include <QDBusPendingCallWatcher>
#include <QDBusPendingReply>
#include <QDBusVariant>

#include <optional>
#include <tuple>
#include <utility>

namespace {
constexpr auto service = "org.freedesktop.UPower.PowerProfiles";
constexpr auto path = "/org/freedesktop/UPower/PowerProfiles";

QDBusMessage propertiesCall(const char* method) {
    auto message = QDBusMessage::createMethodCall(service, path, "org.freedesktop.DBus.Properties", method);
    message.setAutoStartService(false);
    message << QString(service);
    return message;
}

const QStringList desktopProfiles{"power-saver", "balanced", "performance"};

std::optional<QList<QVariantMap>> profileArray(const QVariant& value) {
    if (value.metaType() != QMetaType::fromType<QDBusArgument>()) return {};
    const auto argument = value.value<QDBusArgument>();
    if (argument.currentSignature() != "aa{sv}") return {};
    return qdbus_cast<QList<QVariantMap>>(argument);
}
}

PowerProfiles::PowerProfiles(bool demo)
    : PowerProfiles(demo, demo ? QDBusConnection("ananke-demo-profiles") : QDBusConnection::systemBus()) {}

PowerProfiles::PowerProfiles(bool demo, QDBusConnection bus)
    : demo_(demo), bus_(std::move(bus)) {
    if (demo_) {
        active_ = "balanced";
        choices_ = desktopProfiles;
        return;
    }
    // The daemon announces profile and hold changes; the timer is only a
    // fallback for a missed signal or a daemon restart.
    bus_.connect(service, path, "org.freedesktop.DBus.Properties", "PropertiesChanged", this,
                 SLOT(propertiesChanged(QString,QVariantMap,QStringList)));
    connect(&timer_, &QTimer::timeout, this, &PowerProfiles::refresh);
    timer_.start(30000);
    refresh();
}

void PowerProfiles::propertiesChanged(const QString&, const QVariantMap&, const QStringList&) {
    if (demo_) return;
    if (reading_ || busy()) readAgain_ = true;
    else read(false);
}

bool PowerProfiles::allowed(const QString& profile) const {
    return !demo_ && !held_ && choices_.contains(active_) &&
           choices_.contains(profile) && profile != active_;
}

void PowerProfiles::refresh() {
    if (!demo_ && !busy() && !reading_) read(false);
}

void PowerProfiles::select(const QString& profile) {
    trySelect(profile, true);
}

bool PowerProfiles::trySelect(const QString& profile, bool interactive, std::function<bool()> approve) {
    if (reading_ || busy() || !allowed(profile)) return false;
    requested_ = profile;
    expected_ = active_;
    interactive_ = interactive;
    approve_ = std::move(approve);
    status_ = tr("Checking the current profile…");
    emit changed();
    read(true);
    return true;
}

void PowerProfiles::read(bool forChange) {
    reading_ = true;
    auto* pending = new QDBusPendingCallWatcher(bus_.asyncCall(propertiesCall("GetAll"), 2500), this);
    connect(pending, &QDBusPendingCallWatcher::finished, this, [this, forChange](QDBusPendingCallWatcher* call) {
        const QDBusPendingReply<QVariantMap> reply = *call;
        call->deleteLater();
        reading_ = false;
        const auto before = std::make_tuple(active_, choices_, held_, status_);
        const auto values = reply.isError() ? QVariantMap{} : reply.value();
        const auto profiles = profileArray(values.value("Profiles"));
        const auto holds = profileArray(values.value("ActiveProfileHolds"));
        QStringList offered;
        if (profiles && holds) {
            for (const auto& profile : *profiles) {
                const auto id = profile.value("Profile").toString();
                if (desktopProfiles.contains(id) && !offered.contains(id)) offered.append(id);
            }
        }
        const auto current = values.value("ActiveProfile").toString();
        active_ = offered.contains(current) ? current : QString{};
        choices_ = offered;
        held_ = holds && !holds->isEmpty();
        bool settled = false;
        if (forChange) {
            const auto approval = std::exchange(approve_, {});
            if (active_ == expected_ && allowed(requested_) && (!approval || approval())) {
                apply();
                return;
            }
            status_ = tr("The current profile changed or is unavailable. Check the profile and try again.");
            requested_.clear();
            settled = true;
            emit profileSettled();
        } else if (busy()) {
            if (active_ == requested_) {
                status_ = tr("System profile confirmed");
            } else if (status_.isEmpty()) {
                status_ = tr("The system did not confirm the requested profile");
            }
            requested_.clear();
            settled = true;
            emit profileSettled();
        }
        // A periodic read that found nothing new stays silent.
        if (settled || before != std::make_tuple(active_, choices_, held_, status_)) emit changed();
        if (std::exchange(readAgain_, false) && !busy() && !reading_) read(false);
    });
}

void PowerProfiles::apply() {
    auto message = propertiesCall("Set");
    message << QString("ActiveProfile") << QVariant::fromValue(QDBusVariant(requested_));
    message.setInteractiveAuthorizationAllowed(interactive_);
    status_ = tr("Changing the system profile…");
    emit changed();
    auto* pending = new QDBusPendingCallWatcher(bus_.asyncCall(message, 100000), this);
    connect(pending, &QDBusPendingCallWatcher::finished, this, [this](QDBusPendingCallWatcher* call) {
        const QDBusPendingReply<> reply = *call;
        call->deleteLater();
        status_ = reply.isError() ? tr("The profile request failed or was declined") : QString{};
        read(false);
    });
}
