#pragma once

#include <QProcessEnvironment>
#include <QString>
#include <QStringList>
#include <QVariantMap>

namespace ananke {

// What UDisks2 reports for one NVMe drive. Negative numbers are unknown.
struct NvmeReport {
    QString model;
    bool hasSmart = false;
    QStringList criticalWarnings;
    int percentUsed = -1;
    int availableSpare = -1;
    int spareThreshold = -1;
    qint64 mediaErrors = -1;
    int temperatureKelvin = -1;
    qint64 powerOnHours = -1;
};

// The drive as the Disks card shows it: model, verdict ("Healthy", "Check"
// or "Unknown"), a detail line and the reasons behind a "Check".
QVariantMap driveHealth(const NvmeReport& report);

enum class NvidiaAccess {
    Read,       // the RTX is awake and reading it cannot keep it awake longer
    Asleep,     // runtime suspended: do not touch it
    LetSleep,   // awake but could sleep; a query would hold it up
};

// Whether nvidia-smi may be asked for readings. runtimeStatus is the PCI
// device's power/runtime_status, powerInfo the text of
// /proc/driver/nvidia/gpus/<id>/power, otherHolders the number of other
// processes with the GPU's device node open.
NvidiaAccess nvidiaAccess(const QString& runtimeStatus, const QString& powerInfo, int otherHolders);

// One line of `nvidia-smi --query-gpu=temperature.gpu,utilization.gpu,
// clocks.gr,power.draw --format=csv,noheader,nounits`. Fields the driver
// reports as N/A are left out; a malformed line gives an empty map.
QVariantMap parseNvidiaSmi(const QString& line);

// Mesa's shader cache folders for this user, the ones the Radeon uses.
// Steam's per-game caches and NVIDIA's are not included.
QStringList mesaShaderCacheDirs(const QProcessEnvironment& environment);

// vkBasalt configuration for one built-in effect ("cas", "smaa", "fxaa"),
// using only keys documented in vkBasalt's sample config; empty for any
// other name. Values not written keep vkBasalt's defaults.
QByteArray vkBasaltConfig(const QString& effect);

}  // namespace ananke
