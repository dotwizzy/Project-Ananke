#pragma once

#include <QObject>
#include <QDBusConnection>
#include <QTimer>
#include <QUrl>
#include <QVariantList>

#include <functional>

class SpectrumClient final : public QObject {
    Q_OBJECT
    Q_PROPERTY(int slot READ slot NOTIFY changed)
    Q_PROPERTY(int brightness READ brightness NOTIFY changed)
    Q_PROPERTY(bool busy READ busy NOTIFY changed)
    Q_PROPERTY(QString status READ status NOTIFY changed)

public:
    explicit SpectrumClient(bool demo);
    SpectrumClient(bool demo, QDBusConnection bus);
    int slot() const { return slot_; }
    int brightness() const { return brightness_; }
    bool busy() const { return !pendingMethod_.isEmpty() || profileBusy_ || sleeping_ || resumeAttempts_ > 0; }
    QString status() const { return status_; }
    Q_INVOKABLE void setMonitoring(bool enabled);
    Q_INVOKABLE void selectSlot(int value);
    Q_INVOKABLE void setBrightness(int value);
    Q_INVOKABLE void exportProfiles(const QUrl& file);
    Q_INVOKABLE void importProfiles(const QUrl& file);
    Q_INVOKABLE void writeEffect(int slot, int effect, int speed, int direction, int mode, const QVariantList& colors);

signals:
    void changed();

private slots:
    void prepareForSleep(bool sleeping);

private:
    void scheduleRead(int delay);
    void scheduleNextRead();
    void select(const QString& method, int expected, int requested);
    void request(const QString& method, int expected = -1, int requested = -1);
    void applyProfiles(const QString& source);
    void profileRequest(const QString& method, const QVariantList& arguments,
                        std::function<QString(const QVariantMap&)> finish);
    std::function<void()> deferredProfileRequest_;
    bool profileBusy_ = false;
    QString pendingMethod_;
    int pendingExpected_ = -1;
    int pendingValue_ = -1;
    QString status_;
    bool demo_;
    QDBusConnection bus_;
    QTimer poll_;
    bool monitoring_ = false;
    bool sleeping_ = false;
    bool resumeFailed_ = false;
    int resumeAttempts_ = 0;
    quint64 sleepEpoch_ = 0;
    bool pending_ = false;
    int slot_ = -1;
    int brightness_ = -1;
};
