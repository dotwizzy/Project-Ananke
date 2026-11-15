#pragma once

#include <QFutureWatcher>
#include <QObject>
#include <QUrl>
#include <QVariantList>

class HdrControl final : public QObject {
    Q_OBJECT
    Q_PROPERTY(int state READ state NOTIFY changed)
    Q_PROPERTY(bool busy READ busy NOTIFY changed)
    Q_PROPERTY(QString status READ status NOTIFY changed)
    Q_PROPERTY(QString colourSource READ colourSource NOTIFY changed)
    Q_PROPERTY(QString activeIcc READ activeIcc NOTIFY changed)
    Q_PROPERTY(QVariantList savedProfiles READ savedProfiles NOTIFY changed)
    Q_PROPERTY(int backlightModulation READ backlightModulation NOTIFY changed)
    Q_PROPERTY(QString vrrPolicy READ vrrPolicy NOTIFY changed)
public:
    explicit HdrControl(bool demo);
    int state() const { return current_.hdr; }
    bool busy() const { return busy_; }
    QString status() const { return status_; }
    QString colourSource() const { return current_.source; }
    QString activeIcc() const;
    QVariantList savedProfiles() const;
    int backlightModulation() const { return current_.abm; }
    QString vrrPolicy() const { return current_.vrr; }
    Q_INVOKABLE void refresh();
    Q_INVOKABLE void toggle();
    Q_INVOKABLE void setColourSource(const QString& source);
    Q_INVOKABLE void applyIcc(const QUrl& file);
    Q_INVOKABLE void setBacklightModulation(int level);

signals:
    void changed();

private:
    enum class Operation { Read, Hdr, Source, Icc, Abm };
    struct Panel {
        QString connector;
        int hdr = -1;
        QString source;
        QString icc;
        int abm = -1;
        QString vrr;
        bool operator==(const Panel&) const = default;
    };
    struct Result { Panel panel; QString status; };
    static Panel readPanel();
    void start(Operation operation, const QString& value = {});
    static Result query(Operation operation, QString value, Panel expected);
    bool available_;
    bool busy_ = false;
    Panel current_;
    QString status_;
    QFutureWatcher<Result> watcher_;
};
