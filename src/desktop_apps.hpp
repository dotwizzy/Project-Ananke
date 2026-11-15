#pragma once

#include <QFutureWatcher>
#include <QObject>
#include <QTimer>
#include <QVariantList>

class DesktopApps final : public QObject {
    Q_OBJECT
    Q_PROPERTY(QVariantList startupEntries READ startupEntries NOTIFY changed)
    Q_PROPERTY(QVariantList gpuClients READ gpuClients NOTIFY changed)
    Q_PROPERTY(QString runtime READ runtime NOTIFY changed)
    Q_PROPERTY(QVariantList graphicsDevices READ graphicsDevices NOTIFY changed)
    Q_PROPERTY(QString status READ status NOTIFY changed)
    Q_PROPERTY(bool busy READ busy NOTIFY changed)

public:
    explicit DesktopApps(bool demo);
    QVariantList startupEntries() const { return state_.startup; }
    QVariantList gpuClients() const { return state_.clients; }
    QString runtime() const { return state_.runtime; }
    QVariantList graphicsDevices() const { return state_.devices; }
    QString status() const { return state_.status; }
    bool busy() const { return pending_; }

    Q_INVOKABLE void monitor(bool enabled);
    Q_INVOKABLE void refresh();
    Q_INVOKABLE void toggleStartup(const QString& id, bool enabled);
    Q_INVOKABLE void openAutostart();

signals:
    void changed();

private:
    struct State {
        QVariantList startup, clients, devices;
        QString runtime, status;
    };
    static State query(bool includeApps, const QString& id, bool expected);
    void start(const QString& id = {}, bool expected = false);

    bool demo_;
    bool pending_ = false;
    bool refreshPending_ = false;
    State state_;
    QTimer timer_;
    QFutureWatcher<State> watcher_;
};
