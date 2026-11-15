#include "refresh_automation.hpp"

#include "display_info.hpp"
#include "power_automation.hpp"

#include <QPointer>

namespace ananke {
namespace {
constexpr auto setting = "PowerAutomation/refreshEnabled";
}

RefreshAutomation::RefreshAutomation(bool demo, PowerAutomation& power, DisplayInfo& display,
                                     const QString& settingsFile)
    : demo_(demo), power_(power), display_(display),
      settings_(settingsFile.isEmpty()
          ? std::make_unique<QSettings>("Project Ananke", "Ananke Linux")
          : std::make_unique<QSettings>(settingsFile, QSettings::IniFormat)) {
    if (demo_) return;
    enabled_ = settings_->value(setting, false).toBool();
    connect(&power_, &PowerAutomation::powerSourceChanged, this, &RefreshAutomation::schedule);
    connect(&display_, &DisplayInfo::panelRefreshed, this, &RefreshAutomation::apply);
    connect(&display_, &DisplayInfo::automatedRefreshFinished, this, &RefreshAutomation::result);
    schedule();
}

bool RefreshAutomation::available() const {
    return !demo_ && display_.switchAvailable();
}

void RefreshAutomation::setEnabled(bool enabled) {
    if (!available() || enabled_ == enabled) return;
    enabled_ = enabled;
    settings_->setValue(setting, enabled);
    settings_->sync();
    emit changed();
    schedule();
}

void RefreshAutomation::schedule() {
    if (!enabled_) {
        reading_ = false;
        queued_ = false;
        report({});
        return;
    }
    if (!available()) {
        report(tr("KDE refresh control unavailable"));
        return;
    }
    if (running_) {
        queued_ = true;
        return;
    }
    if (power_.powerSource() < 0) {
        reading_ = false;
        report(tr("Waiting for the power source"));
        return;
    }
    if (display_.changeBusy()) {
        reading_ = false;
        report(tr("Skipped while a manual refresh preview is active"));
        return;
    }
    reading_ = true;
    display_.refresh();
}

void RefreshAutomation::apply() {
    if (!reading_) return;
    reading_ = false;
    if (!enabled_ || display_.changeBusy() || power_.powerSource() < 0) return;
    const auto panel = display_.panel();
    const int source = power_.powerSource();
    const auto target = powerRefreshRate(panel, source == 1);
    if (!target) {
        report(tr("No unambiguous refresh rate for the current resolution"));
        return;
    }
    if (*target == panel.value("refreshRate").toDouble()) {
        report(tr("Refresh rate already set for this power source"));
        return;
    }
    requestedSource_ = source;
    running_ = display_.requestAutomatedRefresh(*target, [rule = QPointer(this), source] {
        return rule && rule->enabled_ && rule->power_.powerSource() == source;
    });
    if (running_) report(tr("Checking the refresh rate for this power source…"));
}

void RefreshAutomation::result(DisplayPreviewResult result) {
    running_ = false;
    if (enabled_) {
        switch (result) {
        case DisplayPreviewResult::Kept: report(tr("Refresh rate confirmed by KDE")); break;
        case DisplayPreviewResult::Restored: report(tr("Previous refresh rate restored")); break;
        case DisplayPreviewResult::ChangedElsewhere: report(tr("KDE mode changed elsewhere")); break;
        default: report(tr("Could not confirm the refresh rate")); break;
        }
    }
    const bool rerun = queued_ || (power_.powerSource() >= 0 && power_.powerSource() != requestedSource_);
    queued_ = false;
    if (rerun) schedule();
}

void RefreshAutomation::report(const QString& status) {
    if (status_ == status) return;
    status_ = status;
    emit changed();
}

}
