#include "gui_backend.hpp"

#include <QDBusError>
#include <QDBusMessage>
#include <QDBusPendingCallWatcher>
#include <QDBusPendingReply>
#include <QJsonDocument>
#include <QJsonObject>
#include <QDir>
#include <QLocale>
#include <QStorageInfo>
#include <QtConcurrentRun>

#include <algorithm>
#include <cmath>
#include <utility>

namespace {

std::optional<ananke::ChargeMode> observedMode(const std::optional<ananke::ChargeModes>& modes) {
    if (!modes) return {};
    for (auto mode : {ananke::ChargeMode::Standard, ananke::ChargeMode::Conservation, ananke::ChargeMode::Rapid})
        if (modes->current == ananke::chargeModeName(mode)) return mode;
    return {};
}

QDBusMessage busQuery(const QString& method) {
    return QDBusMessage::createMethodCall("org.freedesktop.DBus", "/org/freedesktop/DBus",
                                          "org.freedesktop.DBus", method);
}

QVariantList localVolumes() {
    const QLocale locale;
    const QStorageInfo root = QStorageInfo::root();
    const QStorageInfo home(QDir::homePath());
    const bool shared = root.isValid() && home.isValid() && !root.device().isEmpty() &&
                        root.device() == home.device();
    QVariantList result;
    const auto add = [&](const QStorageInfo& volume, const QString& name) {
        const auto total = volume.bytesTotal();
        const auto free = volume.bytesFree();
        const auto available = volume.bytesAvailable();
        if (!volume.isReady() || total <= 0 || free < 0 || free > total || available < 0 || available > total)
            return;
        result.append(QVariantMap{
            {"name", name}, {"type", QString::fromUtf8(volume.fileSystemType())},
            {"free", locale.formattedDataSize(available)}, {"total", locale.formattedDataSize(total)},
            {"usedFraction", double(total - free) / double(total)},
        });
    };
    add(root, shared ? QStringLiteral("System & home") : QStringLiteral("System"));
    if (!shared && home.rootPath() != root.rootPath()) add(home, QStringLiteral("Home"));
    return result;
}
}

Backend::Backend(bool demo)
    : Backend(demo,
              demo ? QDBusConnection("ananke-demo") : QDBusConnection::systemBus(),
              [demo] { return demo ? ananke::demoSnapshot() : ananke::Probe().read(); }) {}

Backend::Backend(bool demo, QDBusConnection bus, std::function<ananke::Snapshot()> probe)
    : demo_(demo), bus_(std::move(bus)), probe_(std::move(probe)) {
    sampleClock_.start();
    connect(&watcher_, &QFutureWatcher<ananke::Snapshot>::finished, this, &Backend::finishProbe);
    connect(&timer_, &QTimer::timeout, this, &Backend::refresh);
    connect(&diskWatcher_, &QFutureWatcher<QVariantList>::finished, this, [this] {
        disks_ = diskWatcher_.result();
        emit disksChanged();
    });
    timer_.start(5000);
    refresh();
}

Backend::~Backend() {
    watcher_.waitForFinished();
    diskWatcher_.waitForFinished();
}

bool Backend::canChangeConservation() const {
    return canChangeMode(ananke::ChargeMode::Conservation);
}

bool Backend::canChangeRapidCharge() const {
    return canChangeMode(ananke::ChargeMode::Rapid);
}

bool Backend::canChangeMode(ananke::ChargeMode option) const {
    if (demo_ || !serviceAvailable_ || busy() || !chargeModes_ || !currentMode_) return false;
    if (currentMode_ != ananke::ChargeMode::Standard && currentMode_ != option) return false;
    const auto& choices = chargeModes_->choices;
    return std::find(choices.begin(), choices.end(), ananke::chargeModeName(option)) != choices.end() &&
           std::find(choices.begin(), choices.end(), ananke::chargeModeName(ananke::ChargeMode::Standard)) != choices.end();
}

void Backend::setMonitoring(bool enabled) {
    if (enabled == timer_.isActive()) return;
    if (enabled && !demo_) {
        timer_.start();
        refresh();
    } else {
        timer_.stop();
    }
}

void Backend::refresh() {
    if (busy()) return;
    discoverService();
    startProbe();
}

void Backend::refreshDisks() {
    if (!demo_ && !diskWatcher_.isRunning()) diskWatcher_.setFuture(QtConcurrent::run(localVolumes));
}

void Backend::startProbe() {
    probeRunning_ = true;
    watcher_.setFuture(QtConcurrent::run(probe_));
    emit busyChanged();
    emit chargeChanged();
}

void Backend::finishProbe() {
    const auto result = watcher_.result();
    snapshot_ = QJsonDocument::fromJson(QByteArray::fromStdString(result.json())).object().toVariantMap();
    if (!demo_) updateThermalHistory(result);
    chargeModes_ = result.mode == "live-read-only" && result.targetHardware ? result.chargeModes : std::nullopt;
    currentMode_ = observedMode(chargeModes_);
    probeRunning_ = false;
    if (confirming_) {
        if (confirmedReply_) {
            chargeStatus_ = currentMode_ == confirmedReply_
                ? tr("Change confirmed by the driver")
                : tr("The driver did not confirm the change");
        }
        chargeBusy_ = false;
        confirming_ = false;
        confirmedReply_.reset();
    }
    emit snapshotChanged();
    emit busyChanged();
    emit chargeChanged();
}

void Backend::setRtxTemperature(const QVariant& celsius) {
    bool valid = false;
    const double value = celsius.toDouble(&valid);
    rtxTemperature_ = valid && std::isfinite(value) ? QVariant(value) : QVariant{};
    rtxTime_ = sampleClock_.elapsed();
}

void Backend::updateThermalHistory(const ananke::Snapshot& snapshot) {
    const auto time = sampleClock_.elapsed();
    if (!thermalHistory_.isEmpty() && time - thermalHistory_.last().toMap().value("time").toLongLong() < 1000)
        return;

    const auto reading = [&snapshot](std::string_view name) -> QVariant {
        const auto first = std::ranges::find(snapshot.readings, name, &ananke::Reading::name);
        if (first == snapshot.readings.end()) return {};
        bool valid = false;
        const auto value = QString::fromStdString(first->value).toDouble(&valid);
        return valid && std::isfinite(value) ? QVariant(value) : QVariant{};
    };
    thermalHistory_.append(QVariantMap{
        {"time", time},
        {"fan1", reading("lenovo_wmi_other / fan1_input")},
        {"fan2", reading("lenovo_wmi_other / fan2_input")},
        {"cpu", reading("k10temp / Tctl")},
        {"radeon", reading("amdgpu / edge")},
        {"nvidia", rtxTemperature_.isValid() && time - rtxTime_ <= 15000 ? rtxTemperature_
                                                                          : reading("nvidia / temp1_input")},
    });
    while (thermalHistory_.size() > 121 ||
           time - thermalHistory_.first().toMap().value("time").toLongLong() > 120000)
        thermalHistory_.removeFirst();
}

void Backend::discoverService() {
    if (demo_ || discovering_) return;
    if (!bus_.isConnected()) {
        setServiceAvailable(false);
        return;
    }
    discovering_ = true;
    auto* pending = new QDBusPendingCallWatcher(bus_.asyncCall(busQuery("ListActivatableNames"), 2000), this);
    connect(pending, &QDBusPendingCallWatcher::finished, this, [this](QDBusPendingCallWatcher* call) {
        const QDBusPendingReply<QStringList> names = *call;
        call->deleteLater();
        if (!names.isError() && names.value().contains(ananke::hardwareServiceName)) {
            setServiceAvailable(true);
            return;
        }
        auto query = busQuery("NameHasOwner");
        query << QString(ananke::hardwareServiceName);
        auto* owner = new QDBusPendingCallWatcher(bus_.asyncCall(query, 2000), this);
        connect(owner, &QDBusPendingCallWatcher::finished, this, [this](QDBusPendingCallWatcher* result) {
            const QDBusPendingReply<bool> present = *result;
            result->deleteLater();
            setServiceAvailable(!present.isError() && present.value());
        });
    });
}

void Backend::setServiceAvailable(bool available) {
    discovering_ = false;
    if (serviceAvailable_ == available) return;
    serviceAvailable_ = available;
    emit chargeChanged();
}

void Backend::setConservation(bool enabled) {
    setChargeOption(ananke::ChargeMode::Conservation, enabled);
}

void Backend::setRapidCharge(bool enabled) {
    setChargeOption(ananke::ChargeMode::Rapid, enabled);
}

void Backend::setChargeOption(ananke::ChargeMode option, bool enabled) {
    if (!canChangeMode(option)) return;
    const auto desired = enabled ? option : ananke::ChargeMode::Standard;
    if (currentMode_ == desired) return;

    auto message = QDBusMessage::createMethodCall(ananke::hardwareServiceName, ananke::hardwareObjectPath,
                                                  ananke::hardwareInterface, ananke::setChargeModeMethod);
    message << static_cast<uint>(*currentMode_) << static_cast<uint>(desired);
    message.setInteractiveAuthorizationAllowed(true);
    chargeBusy_ = true;
    chargeStatus_ = tr("Waiting for authorization…");
    emit busyChanged();
    emit chargeChanged();

    auto* pending = new QDBusPendingCallWatcher(bus_.asyncCall(message, 100000), this);
    connect(pending, &QDBusPendingCallWatcher::finished, this,
            [this, desired](QDBusPendingCallWatcher* call) {
        const QDBusPendingReply<uint> result = *call;
        call->deleteLater();
        if (!result.isError() && result.value() == static_cast<uint>(desired)) {
            confirmedReply_ = desired;
            chargeStatus_ = tr("Reading the current mode…");
        } else if (result.error().name() == QString(ananke::hardwareErrorPrefix) + "AuthorizationFailed") {
            chargeStatus_ = tr("Authorization declined or unavailable");
        } else if (result.error().name() == QString(ananke::hardwareErrorPrefix) + "StateChanged") {
            chargeStatus_ = tr("Charge mode changed elsewhere");
        } else {
            chargeStatus_ = tr("The charge request could not be confirmed");
        }
        confirming_ = true;
        startProbe();
        discoverService();
    });
}
