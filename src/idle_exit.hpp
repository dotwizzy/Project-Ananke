#pragma once

#include <QCoreApplication>
#include <QDBusConnection>
#include <QObject>
#include <QTimer>

#include <functional>
#include <utility>

namespace ananke {

// A D-Bus activated service leaves after a quiet period and the bus starts
// it again on the next call, so nothing stays resident while no window
// needs it. The name is released first: a call sent from then on activates
// a new instance, and calls already queued here still get their answer.
// ANANKE_IDLE_EXIT_MS shortens the period for tests.
class IdleExit final : public QObject {
public:
    IdleExit(QDBusConnection bus, QString name, std::function<bool()> busy)
        : bus_(std::move(bus)), name_(std::move(name)), busy_(std::move(busy)) {
        bool valid = false;
        const int period = qEnvironmentVariableIntValue("ANANKE_IDLE_EXIT_MS", &valid);
        timer_.setSingleShot(true);
        timer_.setInterval(valid && period >= 100 && period <= 3600000 ? period : 120000);
        connect(&timer_, &QTimer::timeout, this, &IdleExit::expire);
        timer_.start();
    }

    // Any request, and the end of any work, restarts the quiet period.
    void touch() {
        if (!leaving_) timer_.start();
    }

private:
    void expire() {
        if (!leaving_) {
            if (busy_()) {
                timer_.start();
                return;
            }
            leaving_ = true;
            bus_.unregisterService(name_);
        }
        QTimer::singleShot(250, this, [this] {
            if (busy_()) expire();
            else QCoreApplication::quit();
        });
    }

    QDBusConnection bus_;
    QString name_;
    std::function<bool()> busy_;
    QTimer timer_;
    bool leaving_ = false;
};

}
