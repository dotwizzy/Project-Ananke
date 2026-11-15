#pragma once

#include <QFutureWatcher>
#include <QObject>
#include <QVariantList>
#include <QVariantMap>

// Drive health, RTX telemetry, KDE's quiet-in-full-screen setting and the
// Radeon shader cache. Everything slow runs off the GUI thread.
class SystemHealth final : public QObject {
    Q_OBJECT
    Q_PROPERTY(QVariantList drives READ drives NOTIFY drivesChanged)
    Q_PROPERTY(QVariantMap rtx READ rtx NOTIFY rtxChanged)
    Q_PROPERTY(int fullscreenQuiet READ fullscreenQuiet NOTIFY fullscreenChanged)
    Q_PROPERTY(bool fullscreenBusy READ fullscreenBusy NOTIFY fullscreenChanged)
    Q_PROPERTY(double shaderCacheBytes READ shaderCacheBytes NOTIFY shaderCacheChanged)
    Q_PROPERTY(bool shaderCacheBusy READ shaderCacheBusy NOTIFY shaderCacheChanged)
    Q_PROPERTY(QString shaderCacheStatus READ shaderCacheStatus NOTIFY shaderCacheChanged)
    Q_PROPERTY(bool vkBasaltAvailable READ vkBasaltAvailable CONSTANT)

public:
    explicit SystemHealth(bool demo);
    QVariantList drives() const { return drives_; }
    QVariantMap rtx() const { return rtx_; }
    int fullscreenQuiet() const { return fullscreenQuiet_; }
    bool fullscreenBusy() const { return fullscreenWatcher_.isRunning(); }
    double shaderCacheBytes() const { return double(shaderCacheBytes_); }
    bool shaderCacheBusy() const { return cacheWatcher_.isRunning(); }
    QString shaderCacheStatus() const { return shaderCacheStatus_; }

    Q_INVOKABLE void refreshDrives();
    Q_INVOKABLE void refreshRtx();
    Q_INVOKABLE void refreshFullscreen();
    Q_INVOKABLE void setFullscreenQuiet(bool enabled);
    Q_INVOKABLE void refreshShaderCache();
    Q_INVOKABLE void resetShaderCache();
    Q_INVOKABLE bool openHdrCalibration();
    bool vkBasaltAvailable() const;
    // Ananke's own vkBasalt config for one effect, passed to a game through
    // VKBASALT_CONFIG_FILE; a file the user edited is kept. Empty on error.
    Q_INVOKABLE QString vkBasaltConfigPath(const QString& effect);

signals:
    void drivesChanged();
    void rtxChanged();
    void fullscreenChanged();
    void shaderCacheChanged();

private:
    struct CacheResult {
        qint64 bytes = -1;
        QString status;
    };
    bool demo_;
    QVariantList drives_;
    QVariantMap rtx_;
    int fullscreenQuiet_ = -1;
    qint64 shaderCacheBytes_ = -1;
    QString shaderCacheStatus_;
    QFutureWatcher<QVariantList> drivesWatcher_;
    QFutureWatcher<QVariantMap> rtxWatcher_;
    QFutureWatcher<int> fullscreenWatcher_;
    QFutureWatcher<CacheResult> cacheWatcher_;
};
