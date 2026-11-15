#pragma once

#include <QObject>
#include <QVariantMap>

class PerformanceClient final : public QObject {
    Q_OBJECT
    Q_PROPERTY(bool busy READ busy NOTIFY changed)
    Q_PROPERTY(QString status READ status NOTIFY changed)
    Q_PROPERTY(int fanMode READ fanMode NOTIFY changed)
    Q_PROPERTY(int fanSeconds READ fanSeconds NOTIFY changed)

public:
    explicit PerformanceClient(bool demo) : demo_(demo) {}
    bool busy() const { return busy_; }
    QString status() const { return status_; }
    int fanMode() const { return fanMode_; }
    int fanSeconds() const { return fanSeconds_; }
    Q_INVOKABLE void select(const QString& expected, const QString& requested);
    Q_INVOKABLE void apply(const QVariantMap& expected, const QVariantMap& requested);
    Q_INVOKABLE void setFanMode(int seconds);
    Q_INVOKABLE void refreshFans();
signals:
    void changed();
    void settled();
    void limitsApplied();
private:
    void request(const QString& method, const QVariantList& arguments);
    bool demo_;
    bool busy_ = false;
    bool readingFans_ = false;
    int fanMode_ = 0;
    int fanSeconds_ = 0;
    QString status_;
};
