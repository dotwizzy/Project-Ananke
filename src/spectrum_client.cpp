#include "spectrum_client.hpp"

#include "spectrum_bus.hpp"
#include "ananke/core.hpp"

#include <QDBusConnection>
#include <QDBusMessage>
#include <QDBusPendingCallWatcher>
#include <QDBusPendingReply>
#include <QVariantMap>
#include <QFile>
#include <QFileInfo>
#include <QSaveFile>

#include <utility>

SpectrumClient::SpectrumClient(bool demo) : SpectrumClient(demo, QDBusConnection::systemBus()) {}

SpectrumClient::SpectrumClient(bool demo, QDBusConnection bus) : demo_(demo), bus_(std::move(bus)) {
    if (demo_) {
        slot_ = 1;
        brightness_ = 9;
        return;
    }
    poll_.setSingleShot(true);
    connect(&poll_, &QTimer::timeout, this, [this] { request("ReadState"); });
    bus_.connect("org.freedesktop.login1", "/org/freedesktop/login1", "org.freedesktop.login1.Manager",
                 "PrepareForSleep", this, SLOT(prepareForSleep(bool)));
}

void SpectrumClient::setMonitoring(bool enabled) {
    if (demo_ || monitoring_ == enabled) return;
    monitoring_ = enabled;
    if (enabled) scheduleRead(resumeAttempts_ > 0 ? 250 : 0);
    else poll_.stop();
}

void SpectrumClient::scheduleRead(int delay) {
    if (monitoring_ && !sleeping_ && !pending_ && !profileBusy_) poll_.start(delay);
}

void SpectrumClient::scheduleNextRead() {
    scheduleRead(resumeAttempts_ > 0 ? 750 : 3000);
}

void SpectrumClient::prepareForSleep(bool sleeping) {
    if (sleeping_ == sleeping) return;
    sleeping_ = sleeping;
    if (sleeping_) {
        ++sleepEpoch_;
        poll_.stop();
        pendingMethod_.clear();
        if (deferredProfileRequest_) {
            deferredProfileRequest_ = {};
            profileBusy_ = false;
        }
        slot_ = brightness_ = -1;
        resumeAttempts_ = 0;
        resumeFailed_ = false;
        status_ = tr("Spectrum paused for sleep.");
    } else {
        resumeAttempts_ = 6;
        status_ = tr("Waiting for Spectrum after resume…");
        scheduleRead(250);
    }
    emit changed();
}

void SpectrumClient::selectSlot(int value) {
    if (slot_ <= 0 || value < 1 || value > 6 || value == slot_) return;
    if (demo_) {
        slot_ = value;
        emit changed();
        return;
    }
    select("SetSlot", slot_, value);
}

void SpectrumClient::setBrightness(int value) {
    if (brightness_ < 0 || value < 0 || value > 9 || value == brightness_) return;
    if (demo_) {
        brightness_ = value;
        emit changed();
        return;
    }
    select("SetBrightness", brightness_, value);
}

void SpectrumClient::select(const QString& method, int expected, int requested) {
    if (busy()) return;
    pendingMethod_ = method;
    pendingExpected_ = expected;
    pendingValue_ = requested;
    status_.clear();
    emit changed();
    request(method, expected, requested);
}

void SpectrumClient::request(const QString& method, int expected, int requested) {
    if (demo_ || sleeping_ || pending_ || profileBusy_) return;
    poll_.stop();
    auto message = QDBusMessage::createMethodCall(ananke::spectrumServiceName, ananke::spectrumObjectPath,
                                                 ananke::spectrumInterface, method);
    const bool writing = requested >= 0;
    if (writing) {
        message.setArguments({expected, requested});
    }
    message.setInteractiveAuthorizationAllowed(false);
    auto* watcher = new QDBusPendingCallWatcher(bus_.asyncCall(message, writing ? 8000 : 4000), this);
    pending_ = true;
    connect(watcher, &QDBusPendingCallWatcher::finished, this, [this, watcher, writing, epoch = sleepEpoch_] {
        const QDBusPendingReply<QVariantMap> reply = *watcher;
        pending_ = false;
        watcher->deleteLater();
        if (epoch != sleepEpoch_) {
            scheduleNextRead();
            return;
        }
        int slot = -1;
        int brightness = -1;
        if (reply.isValid()) {
            const auto state = reply.value();
            bool slotOk = false;
            bool brightnessOk = false;
            const int value = state.value("slot").toInt(&slotOk);
            const int level = state.value("brightness").toInt(&brightnessOk);
            if (slotOk && brightnessOk && value >= 1 && value <= 6 && level >= 0 && level <= 9) {
                slot = value;
                brightness = level;
                if (writing && !state.value("confirmed").toBool())
                    status_ = tr("The keyboard reports a different value. Try again.");
            }
        }
        if (writing) pendingMethod_.clear();
        if (writing && slot < 0)
            status_ = tr("The keyboard change could not be confirmed.");
        const bool stateChanged = slot_ != slot || brightness_ != brightness;
        slot_ = slot;
        brightness_ = brightness;
        const bool recovering = resumeAttempts_ > 0 || resumeFailed_;
        if (recovering && slot_ > 0) {
            resumeAttempts_ = 0;
            resumeFailed_ = false;
            status_.clear();
        } else if (resumeAttempts_ > 0 && --resumeAttempts_ == 0) {
            resumeFailed_ = true;
            status_ = tr("Spectrum unavailable after resume.");
        }
        if (stateChanged || writing || recovering) emit changed();
        if (deferredProfileRequest_) std::exchange(deferredProfileRequest_, {})();
        else if (!writing && !pendingMethod_.isEmpty()) request(pendingMethod_, pendingExpected_, pendingValue_);
        else scheduleNextRead();
    });
}

void SpectrumClient::exportProfiles(const QUrl& file) {
    if (!file.isLocalFile()) return;
    profileRequest("ReadProfiles", {}, [file](const QVariantMap& reply) {
        const auto content = reply.value("profiles").toString().toUtf8();
        if (content.isEmpty() || ananke::parseLighting(content.toStdString()).size() != 6)
            return tr("The keyboard did not return all six profiles.");
        QSaveFile output(file.toLocalFile());
        if (!output.open(QIODevice::WriteOnly) || output.write(content) != content.size() || !output.commit())
            return tr("Could not save the lighting file.");
        return tr("All six slots exported.");
    });
}

void SpectrumClient::importProfiles(const QUrl& file) {
    if (demo_ || busy() || !file.isLocalFile()) return;
    const auto path = file.toLocalFile();
    QFile input(path);
    if (!QFileInfo(path).isFile() || !input.open(QIODevice::ReadOnly)) {
        status_ = tr("Could not open the lighting file.");
        emit changed();
        return;
    }
    constexpr int maxProfileBytes = 32768;
    const auto data = input.read(maxProfileBytes + 1);
    if (data.isEmpty() || data.size() > maxProfileBytes || input.error() != QFile::NoError) {
        status_ = tr("The lighting file is empty, too large, or unreadable.");
        emit changed();
        return;
    }
    try {
        (void)ananke::parseLighting(data.toStdString());
        applyProfiles(QString::fromUtf8(data));
    } catch (const std::exception& error) {
        status_ = QString::fromUtf8(error.what());
        emit changed();
    }
}

void SpectrumClient::writeEffect(int slot, int effect, int speed, int direction, int mode,
                                 const QVariantList& colors) {
    if (demo_ || busy() || slot != slot_) return;
    ananke::LightingProfile profile{slot, effect, speed, direction, mode, {}, {}, {}};
    for (const auto& color : colors) profile.colours.push_back(color.toUInt());
    try {
        applyProfiles(QString::fromStdString(ananke::serializeLighting({profile})));
    } catch (const std::exception& error) {
        status_ = QString::fromUtf8(error.what());
        emit changed();
    }
}

void SpectrumClient::applyProfiles(const QString& source) {
    profileRequest("ApplyProfiles", {source}, [](const QVariantMap& reply) {
        return tr("%1 of %2 profiles confirmed by the keyboard.")
               .arg(reply.value("confirmed").toInt()).arg(reply.value("total").toInt());
    });
}

void SpectrumClient::profileRequest(const QString& method, const QVariantList& arguments,
                                    std::function<QString(const QVariantMap&)> finish) {
    if (demo_ || busy()) return;
    profileBusy_ = true;
    status_.clear();
    emit changed();
    const auto start = [this, method, arguments, finish = std::move(finish)] {
        poll_.stop();
        auto message = QDBusMessage::createMethodCall(ananke::spectrumServiceName, ananke::spectrumObjectPath,
                                                      ananke::spectrumInterface, method);
        message.setArguments(arguments);
        auto* watcher = new QDBusPendingCallWatcher(
            bus_.asyncCall(message, 12000), this);
        connect(watcher, &QDBusPendingCallWatcher::finished, this, [this, watcher, finish, epoch = sleepEpoch_] {
            const QDBusPendingReply<QVariantMap> reply = *watcher;
            if (epoch == sleepEpoch_) {
                try {
                    status_ = reply.isValid() ? finish(reply.value()) : reply.error().message();
                } catch (const std::exception& error) {
                    status_ = QString::fromUtf8(error.what());
                }
            }
            profileBusy_ = false;
            watcher->deleteLater();
            emit changed();
            scheduleRead(resumeAttempts_ > 0 ? 250 : 0);
        });
    };
    if (pending_) deferredProfileRequest_ = start;
    else start();
}
