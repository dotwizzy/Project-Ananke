#pragma once

#include <QDBusConnection>
#include <QObject>
#include <QStringList>
#include <QTimer>
#include <functional>

class PowerProfiles final : public QObject {
    Q_OBJECT
    Q_PROPERTY(QString active READ active NOTIFY changed)
    Q_PROPERTY(QStringList choices READ choices NOTIFY changed)
    Q_PROPERTY(bool held READ held NOTIFY changed)
    Q_PROPERTY(bool busy READ busy NOTIFY changed)
    Q_PROPERTY(QString status READ status NOTIFY changed)

public:
    explicit PowerProfiles(bool demo);
    PowerProfiles(bool demo, QDBusConnection bus);

    QString active() const { return active_; }
    QStringList choices() const { return choices_; }
    bool held() const { return held_; }
    bool busy() const { return !requested_.isEmpty(); }
    QString status() const { return status_; }

    Q_INVOKABLE void refresh();
    Q_INVOKABLE void select(const QString& profile);
    bool trySelect(const QString& profile, bool interactive, std::function<bool()> approve = {});

signals:
    void changed();
    void profileSettled();

private slots:
    void propertiesChanged(const QString& interface, const QVariantMap& values, const QStringList& invalidated);

private:
    void read(bool forChange);
    void apply();
    bool allowed(const QString& profile) const;

    bool demo_;
    QDBusConnection bus_;
    QTimer timer_;
    bool reading_ = false;
    bool readAgain_ = false;
    bool held_ = false;
    bool interactive_ = true;
    std::function<bool()> approve_;
    QString active_;
    QStringList choices_;
    QString requested_;
    QString expected_;
    QString status_;
};
