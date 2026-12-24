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
    Q_PROPERTY(QVariantList factoryProfiles READ factoryProfiles NOTIFY changed)
    Q_PROPERTY(QString hdrSource READ hdrSource NOTIFY changed)
    Q_PROPERTY(QString activeHdrIcc READ activeHdrIcc NOTIFY changed)
    Q_PROPERTY(int backlightModulation READ backlightModulation NOTIFY changed)
    Q_PROPERTY(QString vrrPolicy READ vrrPolicy NOTIFY changed)
    Q_PROPERTY(int hdrWhite READ hdrWhite NOTIFY changed)
    Q_PROPERTY(QVariantList hdrWhiteChoices READ hdrWhiteChoices CONSTANT)
public:
    explicit HdrControl(bool demo);
    int state() const { return current_.hdr; }
    bool busy() const { return busy_; }
    QString status() const { return status_; }
    QString colourSource() const { return current_.source; }
    QString activeIcc() const;
    QVariantList savedProfiles() const;
    // Lenovo's factory profiles for this panel, from Ananke's own folder.
    QVariantList factoryProfiles() const;
    QString hdrSource() const { return current_.hdrSource; }
    QString activeHdrIcc() const;
    int backlightModulation() const { return current_.abm; }
    QString vrrPolicy() const { return current_.vrr; }
    int hdrWhite() const { return current_.hdrWhite; }
    QVariantList hdrWhiteChoices() const;
    Q_INVOKABLE void refresh();
    Q_INVOKABLE void toggle();
    Q_INVOKABLE void setColourSource(const QString& source);
    Q_INVOKABLE void applyIcc(const QUrl& file);
    // The profile KWin uses while HDR is on: "EDID" or a local ICC file.
    Q_INVOKABLE void setHdrProfile(const QString& sourceOrFile);
    Q_INVOKABLE void setBacklightModulation(int level);
    // Nits given to desktop white while HDR is on; only the offered levels.
    Q_INVOKABLE void setHdrWhite(int nits);

signals:
    void changed();

private:
    enum class Operation { Read, Hdr, Source, Icc, HdrProfile, Abm, HdrWhite };
    struct Panel {
        QString connector;
        int hdr = -1;
        QString source;
        QString icc;
        int wideGamut = -1;
        int abm = -1;
        int hdrWhite = -1;
        QString vrr;
        QString hdrSource;
        QString hdrIcc;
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
