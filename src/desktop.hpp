#pragma once

#include <QIcon>
#include <QObject>
#include <QSystemTrayIcon>
#include <QMenu>
#include <optional>

class PowerProfiles;

class Desktop final : public QObject {
    Q_OBJECT
    Q_PROPERTY(bool trayAvailable READ trayAvailable NOTIFY changed)
    Q_PROPERTY(bool startup READ startup NOTIFY changed)
    Q_PROPERTY(QString startupStatus READ startupStatus NOTIFY changed)
    Q_PROPERTY(bool overlay READ overlay NOTIFY changed)
    Q_PROPERTY(bool awake READ awake NOTIFY changed)
    Q_PROPERTY(bool awakeBusy READ awakeBusy NOTIFY changed)
    Q_PROPERTY(QString awakeStatus READ awakeStatus NOTIFY changed)
    Q_PROPERTY(bool mangoHudAvailable READ mangoHudAvailable CONSTANT)

public:
    explicit Desktop(const QIcon& icon, PowerProfiles& profiles, bool demo);
    bool trayAvailable() const { return tray_.isVisible() && QSystemTrayIcon::isSystemTrayAvailable(); }
    bool startup() const;
    QString startupStatus() const { return startupStatus_; }
    bool overlay() const { return overlay_; }
    bool awake() const { return awakeCookie_.has_value(); }
    bool awakeBusy() const { return awakeBusy_; }
    QString awakeStatus() const { return awakeStatus_; }
    bool mangoHudAvailable() const;
    void setStatus(const QString& status);
    Q_INVOKABLE void toggleStartup();
    Q_INVOKABLE void toggleOverlay();
    Q_INVOKABLE void toggleAwake();
    Q_INVOKABLE void exit();

public slots:
    Q_SCRIPTABLE void Activate();

signals:
    void changed();
    void openRequested();
    void quickRequested();
    void aboutRequested();
    void exitRequested();

private:
    void updateProfiles();
    bool demo_;
    bool overlay_ = false;
    bool awakeBusy_ = false;
    std::optional<uint> awakeCookie_;
    QString awakeStatus_;
    QString startupStatus_;
    PowerProfiles& profiles_;
    QMenu menu_;
    QSystemTrayIcon tray_;
    QAction* startupAction_ = nullptr;
    QAction* overlayAction_ = nullptr;
    QList<QAction*> profileActions_;
};
