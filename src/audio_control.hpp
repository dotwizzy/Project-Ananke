#pragma once

#include <QFutureWatcher>
#include <QObject>
#include <QVariantList>

class AudioControl final : public QObject {
    Q_OBJECT
    Q_PROPERTY(int volume READ volume NOTIFY changed)
    Q_PROPERTY(bool muted READ muted NOTIFY changed)
    Q_PROPERTY(bool busy READ busy NOTIFY changed)
    Q_PROPERTY(QString output READ output NOTIFY changed)
    Q_PROPERTY(QString outputName READ outputName NOTIFY changed)
    Q_PROPERTY(QVariantList outputs READ outputs NOTIFY changed)
    Q_PROPERTY(QString status READ status NOTIFY changed)
    Q_PROPERTY(bool effectsAvailable READ effectsAvailable NOTIFY changed)
    Q_PROPERTY(int preset READ preset NOTIFY changed)
    Q_PROPERTY(QVariantList presetGains READ presetGains CONSTANT)
    Q_PROPERTY(QVariantList presetPeaks READ presetPeaks CONSTANT)
    Q_PROPERTY(int inputGain READ inputGain CONSTANT)

public:
    explicit AudioControl(bool demo);
    int volume() const { return state_.volume; }
    bool muted() const { return state_.muted; }
    bool busy() const { return busy_; }
    QString output() const { return state_.output; }
    QString outputName() const { return state_.name; }
    QVariantList outputs() const { return state_.outputs; }
    QString status() const { return status_; }
    bool effectsAvailable() const;
    int preset() const { return preset_; }
    QVariantList presetGains() const;
    QVariantList presetPeaks() const;
    int inputGain() const;
    // The preset's curve sampled across the ten band columns, in dB.
    Q_INVOKABLE QVariantList presetCurve(int index, int points) const;
    Q_INVOKABLE void refresh();
    Q_INVOKABLE void setVolume(int percent);
    Q_INVOKABLE void toggleMute();
    Q_INVOKABLE void selectOutput(const QString& name);
    Q_INVOKABLE void openEffects();
    Q_INVOKABLE void applyPreset(int index);

signals:
    void changed();

private:
    struct State {
        QString id;
        int volume = -1;
        bool muted = false;
        QString output;
        bool confirmed = false;
        QString name;
        QVariantList outputs;
    };
    enum class Operation { Read, Volume, Mute, Output };
    struct EffectsState {
        int preset = -1;
        QString status;
    };
    static EffectsState queryEffects(int index);
    static State query(Operation operation, int value, QString expectedId, QString outputName);
    void start(Operation operation, int value = 0, const QString& outputName = {});
    bool demo_;
    bool busy_ = false;
    bool writing_ = false;
    State state_;
    QString status_;
    QFutureWatcher<State> watcher_;
    int preset_ = -1;
    QFutureWatcher<EffectsState> effectsWatcher_;
};
