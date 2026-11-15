#pragma once

#include <QObject>
#include <QSettings>
#include <memory>

#include "display_modes.hpp"

class PowerAutomation;

namespace ananke {

class DisplayInfo;

class RefreshAutomation final : public QObject {
    Q_OBJECT
    Q_PROPERTY(bool enabled READ enabled NOTIFY changed)
    Q_PROPERTY(bool available READ available CONSTANT)
    Q_PROPERTY(QString status READ status NOTIFY changed)

public:
    RefreshAutomation(bool demo, PowerAutomation& power, DisplayInfo& display,
                      const QString& settingsFile = {});
    bool enabled() const { return enabled_; }
    bool available() const;
    QString status() const { return status_; }
    Q_INVOKABLE void setEnabled(bool enabled);

signals:
    void changed();

private:
    void schedule();
    void apply();
    void result(DisplayPreviewResult result);
    void report(const QString& status);

    bool demo_;
    PowerAutomation& power_;
    DisplayInfo& display_;
    std::unique_ptr<QSettings> settings_;
    bool enabled_ = false;
    bool reading_ = false;
    bool running_ = false;
    bool queued_ = false;
    int requestedSource_ = -1;
    QString status_;
};

}
