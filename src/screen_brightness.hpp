#pragma once

#include <QFutureWatcher>
#include <QObject>
#include <QTimer>

class ScreenBrightness final : public QObject {
    Q_OBJECT
    Q_PROPERTY(int percent READ percent NOTIFY changed)
    Q_PROPERTY(bool busy READ busy NOTIFY changed)
    Q_PROPERTY(QString status READ status NOTIFY changed)

public:
    explicit ScreenBrightness(bool demo);
    ~ScreenBrightness() override;
    int percent() const { return percent_; }
    bool busy() const { return busy_; }
    QString status() const { return status_; }

    Q_INVOKABLE void setMonitoring(bool enabled);
    Q_INVOKABLE void refresh();
    Q_INVOKABLE void setPercent(int percent);

signals:
    void changed();

private:
    struct Result {
        int percent = -1;
        QString status;
    };
    static Result query(int requested);
    void start(int requested);

    bool demo_;
    int percent_ = -1;
    int queuedPercent_ = -1;
    bool running_ = false;
    bool busy_ = false;
    QString status_;
    QFutureWatcher<Result> watcher_;
    QTimer timer_;
};
