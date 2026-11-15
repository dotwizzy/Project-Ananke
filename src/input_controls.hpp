#pragma once

#include <QFutureWatcher>
#include <QObject>
#include <QTimer>

class InputControls final : public QObject {
    Q_OBJECT
    Q_PROPERTY(int microphone READ microphone NOTIFY changed)
    Q_PROPERTY(int touchpadLock READ touchpadLock NOTIFY changed)
    Q_PROPERTY(int fnLock READ fnLock NOTIFY changed)
    Q_PROPERTY(bool busy READ busy NOTIFY changed)
    Q_PROPERTY(QString status READ status NOTIFY changed)

public:
    explicit InputControls(bool demo);
    int microphone() const { return state_.microphone; }
    int touchpadLock() const { return state_.touchpadLock; }
    int fnLock() const { return state_.fnLock; }
    bool busy() const { return writing_; }
    QString status() const { return status_; }
    Q_INVOKABLE void setMonitoring(bool enabled);
    Q_INVOKABLE void refresh();
    Q_INVOKABLE void toggleMicrophone();
    Q_INVOKABLE void toggleTouchpad();
    Q_INVOKABLE void toggleFnLock();

signals:
    void changed();

private:
    enum class Command { Read, Microphone, Touchpad, FnLock };
    struct State {
        int microphone = -1;
        int touchpadLock = -1;
        bool confirmed = false;
        int fnLock = -1;
    };
    static State query(Command command, bool expected);
    void start(Command command, bool expected = false);

    bool demo_;
    bool writing_ = false;
    bool pending_ = false;
    Command queued_ = Command::Read;
    bool expected_ = false;
    State state_;
    QString status_;
    QTimer timer_;
    QFutureWatcher<State> watcher_;
};
