#include "idle_exit.hpp"
#include "spectrum.hpp"
#include "spectrum_bus.hpp"

#include <QCoreApplication>
#include <QDBusConnection>
#include <QDBusContext>
#include <QDBusMessage>
#include <QFutureWatcher>
#include <QProcess>
#include <QtConcurrentRun>
#include <QVariantMap>

#include <deque>

#include <exception>
#include <functional>
#include <utility>

namespace {
class SpectrumService final : public QObject, protected QDBusContext {
    Q_OBJECT
    Q_CLASSINFO("D-Bus Interface", "io.github.dotwizzy.AnankeLinux.Spectrum1")

public:
    explicit SpectrumService(QDBusConnection bus) : bus_(std::move(bus)) {}

public slots:
    Q_SCRIPTABLE QVariantMap ReadState() {
        idle_.touch();
        return dispatch(false, [] { return stateReply({ananke::readSpectrum(), true}); });
    }
    Q_SCRIPTABLE QVariantMap SetSlot(int expected, int requested) {
        return set(ananke::SpectrumSetting::Slot, expected, requested);
    }
    Q_SCRIPTABLE QVariantMap SetBrightness(int expected, int requested) {
        return set(ananke::SpectrumSetting::Brightness, expected, requested);
    }
    Q_SCRIPTABLE QVariantMap ReadProfiles() {
        idle_.touch();
        return dispatch(false, [] {
            return QVariantMap{{"profiles", QString::fromStdString(ananke::serializeLighting(ananke::readSpectrumProfiles()))}};
        });
    }
    Q_SCRIPTABLE QVariantMap ApplyProfiles(const QString& source) {
        idle_.touch();
        if (!calledFromDBus()) return {};
        if (source.isEmpty() || source.size() > 32768) {
            sendErrorReply(QDBusError::InvalidArgs, "Invalid Spectrum profile data.");
            return {};
        }
        return dispatch(true, [source] {
            const auto profiles = ananke::parseLighting(source.toStdString());
            return QVariantMap{{"confirmed", ananke::writeSpectrumProfiles(profiles)},
                               {"total", int(profiles.size())}};
        });
    }

private:
    struct Result {
        QVariantMap state;
        QString errorName;
        QString errorText;
    };

    static QVariantMap stateReply(const ananke::SpectrumChange& result) {
        return {{"slot", result.state.slot}, {"brightness", result.state.brightness},
                {"confirmed", result.confirmed}};
    }

    QVariantMap set(ananke::SpectrumSetting setting, int expected, int requested) {
        idle_.touch();
        if (!calledFromDBus()) return {};
        if (!ananke::validSpectrumValue(setting, expected) || !ananke::validSpectrumValue(setting, requested)) {
            sendErrorReply(QDBusError::InvalidArgs, "Slot must be 1–6 and brightness must be 0–9.");
            return {};
        }
        return dispatch(true, [=] { return stateReply(ananke::changeSpectrum(setting, expected, requested)); });
    }

    // Requests run one at a time, in arrival order: the keyboard is only
    // ever touched by one operation. A short queue absorbs the reads and
    // writes the GUI sends together (for example after resume); writes still
    // compare against the expected value, so a stale one is not confirmed.
    static constexpr std::size_t queueLimit = 4;
    struct Request {
        bool writing;
        QDBusMessage message;
        std::function<QVariantMap()> operation;
    };

    QVariantMap dispatch(bool writing, std::function<QVariantMap()> operation) {
        if (!calledFromDBus()) return {};
        if (queue_.size() >= queueLimit) {
            sendErrorReply(QString(ananke::spectrumInterface) + ".Busy", "Too many Spectrum operations are waiting.");
            return {};
        }
        setDelayedReply(true);
        queue_.push_back({writing, message(), std::move(operation)});
        if (queue_.size() == 1) runNext();
        return {};
    }

    void runNext() {
        if (queue_.empty()) return;
        auto& next = queue_.front();
        auto* watcher = new QFutureWatcher<Result>(this);
        connect(watcher, &QFutureWatcherBase::finished, this, [this, watcher] {
            const auto result = watcher->result();
            const auto request = queue_.front().message;
            if (result.errorName.isEmpty()) {
                bus_.send(request.createReply(QVariant(result.state)));
            } else {
                bus_.send(request.createErrorReply(QString(ananke::spectrumInterface) + '.' +
                                                   result.errorName, result.errorText));
            }
            queue_.pop_front();
            watcher->deleteLater();
            idle_.touch();
            runNext();
        });
        watcher->setFuture(QtConcurrent::run(&SpectrumService::perform, next.writing, next.message.service(),
                                             next.operation));
    }

    static Result perform(bool writing, QString caller, std::function<QVariantMap()> operation) {
        if (writing) {
            QProcess authorization;
            authorization.setStandardOutputFile(QProcess::nullDevice());
            authorization.setStandardErrorFile(QProcess::nullDevice());
            if (caller.startsWith(':')) {
                authorization.start("/usr/bin/pkcheck",
                    {"--action-id", "io.github.dotwizzy.ananke-linux.change-spectrum",
                     "--system-bus-name", caller});
            }
            if (!authorization.waitForFinished(3000) || authorization.exitStatus() != QProcess::NormalExit ||
                authorization.exitCode() != 0) {
                if (authorization.state() != QProcess::NotRunning) {
                    authorization.kill();
                    authorization.waitForFinished(1000);
                }
                return {{}, "AuthorizationFailed", "An active local session is required to change Spectrum."};
            }
        }
        try {
            return {operation(), {}, {}};
        } catch (const std::exception& error) {
            return {{}, "Unavailable", QString::fromUtf8(error.what())};
        }
    }

    QDBusConnection bus_;
    std::deque<Request> queue_;
    // Never leave with a keyboard request queued or running.
    ananke::IdleExit idle_{bus_, ananke::spectrumServiceName, [this] { return !queue_.empty(); }};
};
}

int main(int argc, char** argv) {
    QCoreApplication app(argc, argv);
    if (argc != 1) return 2;
    auto bus = QDBusConnection::systemBus();
    SpectrumService service(bus);
    if (!bus.registerObject(ananke::spectrumObjectPath, &service, QDBusConnection::ExportScriptableSlots) ||
        !bus.registerService(ananke::spectrumServiceName)) {
        qCritical("Could not register the Ananke Spectrum service.");
        return 1;
    }
    return app.exec();
}

#include "spectrum_service.moc"
