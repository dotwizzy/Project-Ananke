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
        return dispatch(false, [] { return stateReply({ananke::readSpectrum(), true}); });
    }
    Q_SCRIPTABLE QVariantMap SetSlot(int expected, int requested) {
        return set(ananke::SpectrumSetting::Slot, expected, requested);
    }
    Q_SCRIPTABLE QVariantMap SetBrightness(int expected, int requested) {
        return set(ananke::SpectrumSetting::Brightness, expected, requested);
    }
    Q_SCRIPTABLE QVariantMap ReadProfiles() {
        return dispatch(false, [] {
            return QVariantMap{{"profiles", QString::fromStdString(ananke::serializeLighting(ananke::readSpectrumProfiles()))}};
        });
    }
    Q_SCRIPTABLE QVariantMap ApplyProfiles(const QString& source) {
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
        if (!calledFromDBus()) return {};
        if (!ananke::validSpectrumValue(setting, expected) || !ananke::validSpectrumValue(setting, requested)) {
            sendErrorReply(QDBusError::InvalidArgs, "Slot must be 1–6 and brightness must be 0–9.");
            return {};
        }
        return dispatch(true, [=] { return stateReply(ananke::changeSpectrum(setting, expected, requested)); });
    }

    QVariantMap dispatch(bool writing, std::function<QVariantMap()> operation) {
        if (!calledFromDBus()) return {};
        if (pending_) {
            sendErrorReply(QString(ananke::spectrumInterface) + ".Busy", "A Spectrum operation is already in progress.");
            return {};
        }

        const auto request = message();
        setDelayedReply(true);
        auto* watcher = new QFutureWatcher<Result>(this);
        pending_ = true;
        connect(watcher, &QFutureWatcherBase::finished, this, [this, watcher, request] {
            const auto result = watcher->result();
            if (result.errorName.isEmpty()) {
                bus_.send(request.createReply(QVariant(result.state)));
            } else {
                bus_.send(request.createErrorReply(QString(ananke::spectrumInterface) + '.' +
                                                   result.errorName, result.errorText));
            }
            pending_ = false;
            watcher->deleteLater();
        });
        watcher->setFuture(QtConcurrent::run(&SpectrumService::perform, writing, request.service(), std::move(operation)));
        return {};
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
    bool pending_ = false;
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
