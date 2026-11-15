#include "desktop.hpp"

#include "power_profiles.hpp"

#include <QAction>
#include <QDBusConnection>
#include <QDBusMessage>
#include <QDBusPendingCallWatcher>
#include <QDBusPendingReply>
#include <QDBusServiceWatcher>
#include <QDir>
#include <QFile>
#include <QFileInfo>
#include <QSaveFile>
#include <QStandardPaths>

namespace {
constexpr auto desktopId = "io.github.dotwizzy.AnankeLinux";
constexpr auto powerAgent = "org.kde.Solid.PowerManagement.PolicyAgent";
constexpr auto startupEntry =
    "[Desktop Entry]\nType=Application\nName=Project Ananke\n"
    "Exec=ananke-linux --tray\nIcon=io.github.dotwizzy.AnankeLinux\nTerminal=false\n";
const QStringList profileIds{"power-saver", "balanced", "performance"};

QString startupFile() {
    return QStandardPaths::writableLocation(QStandardPaths::ConfigLocation)
           + "/autostart/" + desktopId + ".desktop";
}
}

bool Desktop::mangoHudAvailable() const {
    return !QStandardPaths::findExecutable("mangohud").isEmpty();
}

Desktop::Desktop(const QIcon& icon, PowerProfiles& profiles, bool demo)
    : demo_(demo), profiles_(profiles), tray_(icon) {
    menu_.addAction(tr("Open Project Ananke"), this, &Desktop::Activate);
    menu_.addAction(tr("Quick panel"), this, &Desktop::quickRequested);
    overlayAction_ = menu_.addAction(tr("In-game overlay"), this, &Desktop::toggleOverlay);
    overlayAction_->setCheckable(true);
    menu_.addSeparator();
    const QStringList names{tr("Quiet"), tr("Balanced"), tr("Performance")};
    for (qsizetype i = 0; i < names.size(); ++i) {
        auto* action = menu_.addAction(names[i], this, [this, i] { profiles_.select(profileIds[i]); });
        action->setCheckable(true);
        profileActions_.append(action);
    }
    menu_.addSeparator();
    startupAction_ = menu_.addAction(tr("Start with Linux"), this, &Desktop::toggleStartup);
    startupAction_->setCheckable(true);
    startupAction_->setEnabled(!demo_);
    menu_.addSeparator();
    menu_.addAction(tr("About this machine"), this, &Desktop::aboutRequested);
    menu_.addSeparator();
    menu_.addAction(tr("Exit"), this, &Desktop::exit);

    connect(&menu_, &QMenu::aboutToShow, this, [this] {
        startupAction_->setChecked(startup());
        profiles_.refresh();
        updateProfiles();
    });
    connect(&profiles_, &PowerProfiles::changed, this, &Desktop::updateProfiles);
    connect(&tray_, &QSystemTrayIcon::activated, this, [this](auto reason) {
        if (reason == QSystemTrayIcon::Trigger || reason == QSystemTrayIcon::DoubleClick) Activate();
    });
    updateProfiles();
    auto* powerWatcher = new QDBusServiceWatcher(powerAgent, QDBusConnection::sessionBus(),
                                                  QDBusServiceWatcher::WatchForOwnerChange, this);
    connect(powerWatcher, &QDBusServiceWatcher::serviceOwnerChanged, this,
            [this](const QString&, const QString&, const QString&) {
        if (!awake()) return;
        awakeCookie_.reset();
        awakeStatus_ = tr("KDE released Keep awake.");
        emit changed();
    });
    setStatus({});
    tray_.setContextMenu(&menu_);
    tray_.show();
}

bool Desktop::startup() const {
    QFile file(startupFile());
    return file.open(QIODevice::ReadOnly) && file.read(qstrlen(startupEntry) + 1) == startupEntry;
}

void Desktop::toggleStartup() {
    if (demo_) return;
    startupStatus_.clear();
    const auto path = startupFile();
    const QFileInfo location(path);
    if (location.isSymLink() || (location.exists() && !startup())) {
        startupStatus_ = tr("An existing autostart entry needs to be managed in KDE settings.");
    } else if (startup()) {
        if (!QFile::remove(path)) startupStatus_ = tr("Could not disable autostart.");
    } else if (!QDir().mkpath(location.absolutePath())) {
        startupStatus_ = tr("Could not create the autostart folder.");
    } else {
        QSaveFile file(path);
        const QByteArray content(startupEntry);
        if (!file.open(QIODevice::WriteOnly) || file.write(content) != content.size() || !file.commit())
            startupStatus_ = tr("Could not enable autostart.");
    }
    startupAction_->setChecked(startup());
    emit changed();
}

void Desktop::toggleOverlay() {
    overlay_ = !overlay_;
    overlayAction_->setChecked(overlay_);
    emit changed();
}

void Desktop::toggleAwake() {
    if (demo_ || awakeBusy_) return;
    const bool enable = !awake();
    auto message = QDBusMessage::createMethodCall(powerAgent,
        "/org/kde/Solid/PowerManagement/PolicyAgent", powerAgent,
        enable ? "AddInhibition" : "ReleaseInhibition");
    message.setAutoStartService(false);
    constexpr uint keepSystemAndScreen = 1 | 4; // PowerDevil InterruptSession | ChangeScreenSettings
    message.setArguments(enable ? QVariantList{keepSystemAndScreen, tr("Project Ananke"), tr("Keep awake")}
                                : QVariantList{*awakeCookie_});
    auto* watcher = new QDBusPendingCallWatcher(QDBusConnection::sessionBus().asyncCall(message, 1800), this);
    awakeBusy_ = true;
    awakeStatus_.clear();
    emit changed();
    connect(watcher, &QDBusPendingCallWatcher::finished, this, [this, watcher, enable] {
        if (enable) {
            const QDBusPendingReply<uint> reply = *watcher;
            if (reply.isValid()) awakeCookie_ = reply.value();
            else awakeStatus_ = tr("KDE could not enable Keep awake.");
        } else {
            const QDBusPendingReply<> reply = *watcher;
            if (reply.isValid()) awakeCookie_.reset();
            else awakeStatus_ = tr("KDE could not release Keep awake.");
        }
        awakeBusy_ = false;
        watcher->deleteLater();
        emit changed();
    });
}

void Desktop::updateProfiles() {
    for (qsizetype i = 0; i < profileActions_.size(); ++i) {
        auto* action = profileActions_[i];
        action->setChecked(profiles_.active() == profileIds[i]);
        action->setEnabled(!demo_ && !profiles_.held() && !profiles_.busy() &&
                           !profiles_.active().isEmpty() && profiles_.choices().contains(profileIds[i]));
    }
}

void Desktop::setStatus(const QString& status) {
    tray_.setToolTip(status.isEmpty() ? tr("Project Ananke")
                                    : tr("Project Ananke · %1").arg(status));
}

void Desktop::Activate() { emit openRequested(); }
void Desktop::exit() { emit exitRequested(); }
