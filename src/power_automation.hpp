#pragma once

#include <QDBusConnection>
#include <QFutureWatcher>
#include <QObject>
#include <QSet>
#include <QSettings>
#include <QTimer>
#include <QVariantList>

#include <optional>

class PowerProfiles;

class PowerAutomation final : public QObject {
    Q_OBJECT
    Q_PROPERTY(bool enabled READ enabled NOTIFY changed)
    Q_PROPERTY(int batteryChoice READ batteryChoice NOTIFY changed)
    Q_PROPERTY(int mainsChoice READ mainsChoice NOTIFY changed)
    Q_PROPERTY(QString status READ status NOTIFY changed)
    Q_PROPERTY(QVariantList gameRules READ gameRules NOTIFY changed)
    Q_PROPERTY(QString activeGame READ activeGame NOTIFY changed)

public:
    PowerAutomation(bool demo, PowerProfiles& profiles);
    PowerAutomation(bool demo, PowerProfiles& profiles, QDBusConnection bus, QSettings& settings,
                    const QString& procRoot = "/proc");

    bool enabled() const { return enabled_; }
    int batteryChoice() const { return batteryChoice_; }
    int mainsChoice() const { return mainsChoice_; }
    QString status() const { return status_; }
    QVariantList gameRules() const { return gameRules_; }
    QString activeGame() const { return activeGame_; }
    int powerSource() const;
    Q_INVOKABLE void setEnabled(bool enabled);
    Q_INVOKABLE void setChoice(bool onBattery, int value);
    Q_INVOKABLE bool saveGameRule(const QString& executable, int profile);
    Q_INVOKABLE void removeGameRule(int index);

signals:
    void changed();
    void powerSourceChanged();

private slots:
    void propertiesChanged(const QString& interface, const QVariantMap& values, const QStringList& invalidated);

private:
    void initialize();
    void readPower();
    void pickTarget();
    void updateGamePolling();
    void scanGames();
    void readGameRules();
    void applyTarget();
    void save();
    void updateStatus(const QString& status);

    bool demo_;
    PowerProfiles& profiles_;
    QDBusConnection bus_;
    QSettings defaultSettings_{"Project Ananke", "Ananke Linux"};
    QSettings& settings_;
    QString procRoot_;
    QTimer debounce_;
    QTimer retry_;
    QTimer gamesTimer_;
    QFutureWatcher<QSet<QString>> gamesWatcher_;
    std::optional<bool> onBattery_;
    bool enabled_ = false;
    int batteryChoice_ = 0;
    int mainsChoice_ = 0;
    bool reading_ = false;
    bool readAgain_ = false;
    QString target_;
    QString submitted_;
    bool submittingGame_ = false;
    bool targetIsGame_ = false;
    QVariantList gameRules_;
    QSet<QString> runningGames_;
    QString activeGame_;
    QString previousGameProfile_;
    QString appliedGameProfile_;
    QString restoreExpected_;
    bool gameOverride_ = false;
    bool reevaluateAfterWrite_ = false;
    QString status_;
};
