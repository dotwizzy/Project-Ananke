#pragma once

#include "display_modes.hpp"

#include <QObject>
#include <QElapsedTimer>
#include <QProcess>
#include <QTimer>
#include <QVariantMap>

class QScreen;

namespace ananke {

class DisplayInfo final : public QObject {
    Q_OBJECT
    Q_PROPERTY(QVariantMap panel READ panel NOTIFY panelChanged)
    Q_PROPERTY(bool switchAvailable READ switchAvailable CONSTANT)
    Q_PROPERTY(bool changeBusy READ changeBusy NOTIFY changeChanged)
    Q_PROPERTY(bool automatedChange READ automatedChange NOTIFY changeChanged)
    Q_PROPERTY(bool awaitingConfirmation READ awaitingConfirmation NOTIFY changeChanged)
    Q_PROPERTY(int secondsLeft READ secondsLeft NOTIFY changeChanged)
    Q_PROPERTY(QString changeStatus READ changeStatus NOTIFY changeChanged)

public:
    explicit DisplayInfo(bool demo);
    ~DisplayInfo() override;

    QVariantMap panel() const { return panel_; }
    bool switchAvailable() const { return !previewProgram_.isEmpty(); }
    bool changeBusy() const { return changeBusy_; }
    bool automatedChange() const { return bool(automaticApproval_); }
    bool awaitingConfirmation() const { return awaitingConfirmation_; }
    int secondsLeft() const;
    QString changeStatus() const { return changeStatus_; }
    Q_INVOKABLE void refresh();
    Q_INVOKABLE void requestRefreshRate(double hz);
    Q_INVOKABLE void keepRefreshRate();
    Q_INVOKABLE void revertRefreshRate();
    bool requestAutomatedRefresh(double hz, std::function<bool()> approve);

signals:
    void panelChanged();
    void panelRefreshed();
    void changeChanged();
    void automatedRefreshFinished(ananke::DisplayPreviewResult result);

private:
    void observe(QScreen* screen);
    void finish(QVariantMap panel);
    void finishChange(DisplayPreviewResult result);
    void sendDecision(char decision);
    void startRefreshChange(double hz);

    bool available_ = false;
    bool refreshPending_ = false;
    QProcess reader_;
    QTimer timeout_;
    QTimer debounce_;
    QVariantMap panel_;
    QString previewProgram_;
    QProcess preview_;
    QTimer countdown_;
    QElapsedTimer confirmationStarted_;
    bool changeBusy_ = false;
    bool awaitingConfirmation_ = false;
    bool decisionSent_ = false;
    QString changeStatus_;
    std::function<bool()> automaticApproval_;
};

}
