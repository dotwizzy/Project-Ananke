#include "charge_control.hpp"
#include "fn_lock.hpp"
#include "idle_exit.hpp"
#include "performance_control.hpp"

#include <QCoreApplication>
#include <QDBusConnection>
#include <QDBusConnectionInterface>
#include <QDBusContext>
#include <QDBusMessage>
#include <QDBusReply>
#include <QDBusServiceWatcher>
#include <QDeadlineTimer>
#include <QProcess>
#include <QSocketNotifier>
#include <QTimer>
#include <QVariant>

#include <cmath>
#include <functional>
#include <csignal>
#include <sys/signalfd.h>
#include <unistd.h>

namespace {
constexpr auto action = "io.github.dotwizzy.ananke-linux.set-charge-mode";
constexpr auto performanceAction = "io.github.dotwizzy.ananke-linux.set-performance";
constexpr auto fnLockAction = "io.github.dotwizzy.ananke-linux.set-fn-lock";

class HardwareService final : public QObject, protected QDBusContext {
    Q_OBJECT
    Q_CLASSINFO("D-Bus Interface", "io.github.dotwizzy.AnankeLinux.Hardware1")

public:
    explicit HardwareService(const QDBusConnection& bus) : bus_(bus) {
        fanTimer_.setInterval(500);
        connect(&fanTimer_, &QTimer::timeout, this, [this] {
            if (fanDeadline_.hasExpired() || !performance_.fanOverrideAllowed()) stopFans();
        });
    }
    ~HardwareService() override { stopFans(); }

public slots:
    Q_SCRIPTABLE uint SetChargeMode(uint expected, uint requested) {
        idle_.touch();
        if (!calledFromDBus()) return 0;
        const auto before = ananke::chargeMode(expected);
        const auto after = ananke::chargeMode(requested);
        if (!before || !after) {
            sendErrorReply(QDBusError::InvalidArgs, "Expected charge modes 0 (Standard), 1 (Conservation) or 2 (Rapid).");
            return 0;
        }
        authorize(action, "Charge mode authorization was denied or unavailable.", [=, this]() -> Outcome {
            using ananke::ChargeResult;
            switch (control_.setMode(*before, *after)) {
            case ChargeResult::Confirmed: return {QVariant::fromValue(requested)};
            case ChargeResult::Unavailable: return {{}, "Unavailable", "The requested mode is unavailable on this device."};
            case ChargeResult::StateChanged: return {{}, "StateChanged", "The charge mode changed. Read it again before retrying."};
            case ChargeResult::WriteFailed: return {{}, "WriteFailed", "The write did not complete. Read the current mode before retrying."};
            case ChargeResult::ReadbackFailed: return {{}, "ReadbackFailed", "The driver did not confirm the requested charge mode."};
            }
            return {{}, "Unavailable", "Unknown charge result."};
        });
        return 0;
    }

    Q_SCRIPTABLE bool SetPerformanceProfile(const QString& expected, const QString& requested) {
        idle_.touch();
        if (!calledFromDBus()) return false;
        if (!ananke::PerformanceControl::profileSupported(expected.toStdString()) ||
            !ananke::PerformanceControl::profileSupported(requested.toStdString())) {
            sendErrorReply(QDBusError::InvalidArgs, "Unknown Lenovo profile.");
            return false;
        }
        authorize(performanceAction, "Performance authorization was denied or unavailable.", [=, this] {
            if (requested != expected && !stopFans())
                return Outcome{{}, "RestoreFailed", "Could not release the fan override."};
            return performanceOutcome(performance_.setProfile(expected.toStdString(), requested.toStdString()));
        });
        return false;
    }

    Q_SCRIPTABLE bool SetFnLock(bool expected, bool requested) {
        idle_.touch();
        if (!calledFromDBus()) return false;
        if (expected == requested) {
            sendErrorReply(QDBusError::InvalidArgs, "Choose a different Fn Lock state.");
            return false;
        }
        authorize(fnLockAction, "Fn Lock can only be changed from an active local session.", [=]() -> Outcome {
            const int before = ananke::readFnLock();
            if (before < 0) return {{}, "Unavailable", "The Lenovo Fn Lock interface is unavailable."};
            if (before != int(expected)) return {{}, "StateChanged", "Fn Lock changed. Read it again before retrying."};
            QFile file(ananke::fnLockBrightness);
            if (!file.open(QIODevice::WriteOnly | QIODevice::Unbuffered) ||
                file.write(requested ? "1\n" : "0\n") != 2)
                return {{}, "WriteFailed", "Could not change the Lenovo Fn Lock state."};
            file.close();
            if (ananke::readFnLock() != int(requested))
                return {{}, "ReadbackFailed", "The driver did not confirm Fn Lock."};
            return {true};
        });
        return false;
    }

    Q_SCRIPTABLE QVariantMap ReadFanMode() {
        idle_.touch();
        return {{"mode", fanMode_}, {"seconds", int((qMax<qint64>(0, fanDeadline_.remainingTime()) + 999) / 1000)}};
    }

    Q_SCRIPTABLE bool SetFanMode(int seconds) {
        idle_.touch();
        if (!calledFromDBus()) return false;
        if (seconds != 0 && seconds != 30 && seconds != 120) {
            sendErrorReply(QDBusError::InvalidArgs, "Fan mode must be Stop, 30 seconds or 120 seconds.");
            return false;
        }
        const auto caller = message().service();
        if (!seconds && (!fanOverride_ || caller == fanOwner_)) {
            if (!stopFans()) {
                sendErrorReply(QString(ananke::hardwareErrorPrefix) + "RestoreFailed", "Could not restore automatic fan control.");
                return false;
            }
            return true;
        }
        authorize(performanceAction, "Fan override authorization was denied or unavailable.", [=, this]() -> Outcome {
            if (!seconds) return performanceOutcome(stopFans() ? ananke::PerformanceResult::Confirmed
                                                               : ananke::PerformanceResult::RestoreFailed);
            if (fanOverride_) return {{}, "Busy", "A fan override is already active."};
            fanOverride_ = performance_.startFanOverride();
            if (!fanOverride_) return {{}, "Unavailable", "Custom on mains with both fans in Automatic is required."};
            fanOwner_ = caller;
            fanMode_ = seconds;
            fanDeadline_.setRemainingTime(fanOverride_->confirmed ? seconds * 1000 : 0);
            fanOwnerWatcher_ = new QDBusServiceWatcher(caller, bus_, QDBusServiceWatcher::WatchForUnregistration, this);
            connect(fanOwnerWatcher_, &QDBusServiceWatcher::serviceUnregistered, this, [this] { stopFans(); });
            fanTimer_.start();
            if (!fanOverride_->confirmed)
                return {{}, "RestoreFailed", "The fan targets could not be confirmed. Automatic recovery is retrying."};
            return {true};
        });
        return false;
    }

    Q_SCRIPTABLE bool SetPerformanceLimits(const QVariantMap& expected, const QVariantMap& requested) {
        idle_.touch();
        if (!calledFromDBus()) return false;
        const auto before = parseLimits(expected);
        const auto after = parseLimits(requested);
        if (before.empty() || before.size() != after.size()) {
            sendErrorReply(QDBusError::InvalidArgs, "Expected matching CPU/GPU limit integers.");
            return false;
        }
        authorize(performanceAction, "Performance authorization was denied or unavailable.", [=, this] {
            return performanceOutcome(performance_.setLimits(before, after));
        });
        return false;
    }

private:
    bool stopFans() {
        if (!fanOverride_) return true;
        if (!performance_.restoreFanAuto(*fanOverride_)) {
            fanDeadline_.setRemainingTime(0);
            return false;
        }
        fanTimer_.stop();
        fanOverride_.reset();
        fanMode_ = 0;
        fanOwner_.clear();
        if (fanOwnerWatcher_) {
            fanOwnerWatcher_->deleteLater();
            fanOwnerWatcher_ = nullptr;
        }
        idle_.touch();
        return true;
    }

    struct Outcome {
        QVariant value;
        const char* error = nullptr;
        const char* message = nullptr;
    };

    static ananke::LimitValues parseLimits(const QVariantMap& values) {
        if (values.size() > 4) return {};
        ananke::LimitValues result;
        for (auto item = values.cbegin(); item != values.cend(); ++item) {
            const auto id = item.key().toStdString();
            const auto type = item.value().metaType().id();
            if (!ananke::PerformanceControl::limitSupported(id) ||
                (type != QMetaType::Int && type != QMetaType::Double && type != QMetaType::LongLong))
                return {};
            const auto value = item.value().toDouble();
            if (!std::isfinite(value) || value < 0 || value > 1000 || std::floor(value) != value) return {};
            result.emplace(id, static_cast<int>(value));
        }
        return result;
    }

    static Outcome performanceOutcome(ananke::PerformanceResult result) {
        using ananke::PerformanceResult;
        switch (result) {
        case PerformanceResult::Confirmed: return {true};
        case PerformanceResult::Unavailable: return {{}, "Unavailable", "Check mains power and the limits offered by the driver."};
        case PerformanceResult::StateChanged: return {{}, "StateChanged", "The profile or values changed. Read them before retrying."};
        case PerformanceResult::WriteFailed: return {{}, "WriteFailed", "The driver did not confirm the change."};
        case PerformanceResult::RestoreFailed: return {{}, "RestoreFailed", "Could not restore every previous limit. Read the current values."};
        }
        return {{}, "Unavailable", "Unknown performance result."};
    }

    void authorize(const char* policy, const char* denied, std::function<Outcome()> operation) {
        const auto caller = message().service();
        if (!caller.startsWith(QLatin1Char(':'))) {
            sendErrorReply(QDBusError::InvalidArgs, "Invalid D-Bus caller.");
            return;
        }
        if (active_) {
            sendErrorReply(QString(ananke::hardwareErrorPrefix) + "Busy", "A hardware request is already in progress.");
            return;
        }

        const auto request = message();
        setDelayedReply(true);
        auto* process = new QProcess(this);
        active_ = process;
        process->setStandardOutputFile(QProcess::nullDevice());
        process->setStandardErrorFile(QProcess::nullDevice());

        auto* watcher = new QDBusServiceWatcher(caller, bus_, QDBusServiceWatcher::WatchForUnregistration, process);
        connect(watcher, &QDBusServiceWatcher::serviceUnregistered, process, [process] { process->kill(); });
        QTimer::singleShot(90000, process, [process] { process->kill(); });
        connect(process, &QProcess::errorOccurred, this, [this, request, process](QProcess::ProcessError error) {
            if (error == QProcess::FailedToStart)
                reply(process, request, "AuthorizationFailed", "Could not start the authorization check.");
        });
        connect(process, &QProcess::finished, this,
                [this, request, caller, process, denied, operation = std::move(operation)](int code, QProcess::ExitStatus status) {
            if (active_ != process) return;
            if (status != QProcess::NormalExit || code != 0) {
                reply(process, request, "AuthorizationFailed", denied);
                return;
            }
            const QDBusReply<bool> stillConnected = bus_.interface()->isServiceRegistered(caller);
            if (!stillConnected.isValid() || !stillConnected.value()) {
                reply(process, request, "AuthorizationFailed", "The requesting client disconnected.");
                return;
            }
            const auto result = operation();
            if (result.error) reply(process, request, result.error, result.message);
            else {
                bus_.send(request.createReply(result.value));
                finish(process);
            }
        });
        QStringList args{"--action-id", policy, "--system-bus-name", caller};
        if (request.isInteractiveAuthorizationAllowed()) args << "--allow-user-interaction";
        process->start("/usr/bin/pkcheck", args);
    }

    void finish(QProcess* process) {
        active_ = nullptr;
        process->deleteLater();
        idle_.touch();
    }

    void reply(QProcess* process, const QDBusMessage& request, const char* name, const char* message) {
        if (active_ != process) return;
        bus_.send(request.createErrorReply(QString(ananke::hardwareErrorPrefix) + name, message));
        finish(process);
    }

    QDBusConnection bus_;
    QProcess* active_ = nullptr;
    ananke::ChargeControl control_;
    ananke::PerformanceControl performance_;
    std::optional<ananke::FanOverride> fanOverride_;
    QTimer fanTimer_;
    QDeadlineTimer fanDeadline_;
    int fanMode_ = 0;
    QString fanOwner_;
    QDBusServiceWatcher* fanOwnerWatcher_ = nullptr;
    // Never leave with an authorization pending or the fans held.
    ananke::IdleExit idle_{bus_, ananke::hardwareServiceName, [this] { return active_ || fanOverride_; }};
};
}

int main(int argc, char** argv) {
    sigset_t stopSignals;
    sigemptyset(&stopSignals);
    sigaddset(&stopSignals, SIGTERM);
    sigaddset(&stopSignals, SIGINT);
    if (sigprocmask(SIG_BLOCK, &stopSignals, nullptr) != 0) return 1;
    const int signalFd = signalfd(-1, &stopSignals, SFD_NONBLOCK | SFD_CLOEXEC);
    if (signalFd < 0) return 1;
    QCoreApplication app(argc, argv);
    if (argc != 1) return 2;
    QSocketNotifier stopNotifier(signalFd, QSocketNotifier::Read, &app);
    QObject::connect(&stopNotifier, &QSocketNotifier::activated, &app, [&] {
        signalfd_siginfo info{};
        if (read(signalFd, &info, sizeof info) == sizeof info) app.quit();
    });
    auto bus = QDBusConnection::systemBus();
    HardwareService service(bus);
    if (!bus.registerObject(ananke::hardwareObjectPath, &service, QDBusConnection::ExportScriptableSlots) ||
        !bus.registerService(ananke::hardwareServiceName)) {
        qCritical("Could not register the Ananke hardware service.");
        return 1;
    }
    const int result = app.exec();
    stopNotifier.setEnabled(false);
    close(signalFd);
    return result;
}

#include "hardware_service.moc"
