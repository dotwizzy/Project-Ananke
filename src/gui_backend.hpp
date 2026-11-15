#pragma once

#include "ananke/probe.hpp"
#include "hardware_bus.hpp"

#include <QDBusConnection>
#include <QElapsedTimer>
#include <QFutureWatcher>
#include <QObject>
#include <QTimer>
#include <QVariantMap>

#include <functional>
#include <optional>

class Backend final : public QObject {
    Q_OBJECT
    Q_PROPERTY(QVariantMap snapshot READ snapshot NOTIFY snapshotChanged)
    Q_PROPERTY(QVariantList thermalHistory READ thermalHistory NOTIFY snapshotChanged)
    Q_PROPERTY(QVariantList disks READ disks NOTIFY disksChanged)
    Q_PROPERTY(bool busy READ busy NOTIFY busyChanged)
    Q_PROPERTY(bool canChangeConservation READ canChangeConservation NOTIFY chargeChanged)
    Q_PROPERTY(bool canChangeRapidCharge READ canChangeRapidCharge NOTIFY chargeChanged)
    Q_PROPERTY(bool chargeBusy READ chargeBusy NOTIFY chargeChanged)
    Q_PROPERTY(QString chargeStatus READ chargeStatus NOTIFY chargeChanged)

public:
    explicit Backend(bool demo);
    Backend(bool demo, QDBusConnection bus, std::function<ananke::Snapshot()> probe);
    ~Backend() override;

    QVariantMap snapshot() const { return snapshot_; }
    QVariantList thermalHistory() const { return thermalHistory_; }
    QVariantList disks() const { return disks_; }
    bool busy() const { return probeRunning_ || chargeBusy_; }
    bool canChangeConservation() const;
    bool canChangeRapidCharge() const;
    bool chargeBusy() const { return chargeBusy_; }
    QString chargeStatus() const { return chargeStatus_; }

    void setMonitoring(bool enabled);
    // The latest RTX temperature read by nvidia-smi, or an invalid value.
    void setRtxTemperature(const QVariant& celsius);
    Q_INVOKABLE void refresh();
    Q_INVOKABLE void refreshDisks();
    Q_INVOKABLE void setConservation(bool enabled);
    Q_INVOKABLE void setRapidCharge(bool enabled);

signals:
    void snapshotChanged();
    void disksChanged();
    void busyChanged();
    void chargeChanged();

private:
    void startProbe();
    void finishProbe();
    void updateThermalHistory(const ananke::Snapshot& snapshot);
    void discoverService();
    void setServiceAvailable(bool available);
    bool canChangeMode(ananke::ChargeMode option) const;
    void setChargeOption(ananke::ChargeMode option, bool enabled);

    bool demo_;
    QDBusConnection bus_;
    std::function<ananke::Snapshot()> probe_;
    QVariantMap snapshot_;
    QElapsedTimer sampleClock_;
    QVariantList thermalHistory_;
    QVariant rtxTemperature_;
    qint64 rtxTime_ = 0;
    QFutureWatcher<ananke::Snapshot> watcher_;
    QFutureWatcher<QVariantList> diskWatcher_;
    QVariantList disks_;
    QTimer timer_;
    bool probeRunning_ = false;
    bool discovering_ = false;
    bool serviceAvailable_ = false;
    bool chargeBusy_ = false;
    bool confirming_ = false;
    std::optional<ananke::ChargeModes> chargeModes_;
    std::optional<ananke::ChargeMode> currentMode_;
    std::optional<ananke::ChargeMode> confirmedReply_;
    QString chargeStatus_;
};
