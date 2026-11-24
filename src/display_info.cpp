#include "display_info.hpp"

#include <QDir>
#include <QFileInfo>
#include <QGuiApplication>
#include <QScreen>

#include <utility>

namespace ananke {
namespace {
constexpr auto kscreenDoctor = "/usr/bin/kscreen-doctor";
}

DisplayInfo::DisplayInfo(bool demo) {
    const auto desktop = qEnvironmentVariable("XDG_CURRENT_DESKTOP").split(':');
    available_ = !demo && desktop.contains("KDE", Qt::CaseInsensitive) &&
                 QGuiApplication::platformName().startsWith("wayland") &&
                 QFileInfo(kscreenDoctor).isExecutable();
    if (!available_) return;

    const QDir appDir(QCoreApplication::applicationDirPath());
#ifndef ANANKE_LIBEXECDIR
#define ANANKE_LIBEXECDIR "/usr/libexec"
#endif
#ifndef ANANKE_LIBEXECDIR_RELATIVE
#define ANANKE_LIBEXECDIR_RELATIVE "libexec"
#endif
    // The build directory, then beside bin/ (a relocated prefix), then where
    // CMake installed the helper.
    for (const auto& path : {appDir.filePath("ananke-display-preview"),
                             appDir.filePath(QStringLiteral("../" ANANKE_LIBEXECDIR_RELATIVE "/ananke-display-preview")),
                             QStringLiteral(ANANKE_LIBEXECDIR "/ananke-display-preview")}) {
        const QFileInfo candidate(path);
        if (candidate.isFile() && candidate.isExecutable()) {
            previewProgram_ = candidate.absoluteFilePath();
            break;
        }
    }
    preview_.setStandardErrorFile(QProcess::nullDevice());
    countdown_.setInterval(250);
    connect(&countdown_, &QTimer::timeout, this, &DisplayInfo::changeChanged);
    connect(&preview_, &QProcess::readyReadStandardOutput, this, [this] {
        while (preview_.canReadLine()) {
            if (preview_.readLine().trimmed() != "preview" || decisionSent_) continue;
            if (automaticApproval_) {
                sendDecision(automaticApproval_() ? 'k' : 'r');
                continue;
            }
            awaitingConfirmation_ = true;
            confirmationStarted_.start();
            countdown_.start();
            changeStatus_ = tr("Confirm the new refresh rate");
            refresh();
            emit changeChanged();
        }
    });
    connect(&preview_, &QProcess::finished, this, [this](int code, QProcess::ExitStatus status) {
        finishChange(status == QProcess::NormalExit ? static_cast<DisplayPreviewResult>(code)
                                                   : DisplayPreviewResult::Unconfirmed);
    });
    connect(&preview_, &QProcess::errorOccurred, this, [this](QProcess::ProcessError error) {
        if (error == QProcess::FailedToStart) finishChange(DisplayPreviewResult::Unavailable);
    });

    reader_.setStandardErrorFile(QProcess::nullDevice());
    timeout_.setSingleShot(true);
    timeout_.setInterval(2500);
    connect(&timeout_, &QTimer::timeout, &reader_, &QProcess::kill);
    debounce_.setSingleShot(true);
    debounce_.setInterval(150);
    connect(&debounce_, &QTimer::timeout, this, &DisplayInfo::refresh);
    connect(&reader_, &QProcess::finished, this, [this](int code, QProcess::ExitStatus status) {
        const auto json = reader_.readAllStandardOutput();
        finish(status == QProcess::NormalExit && code == 0 ? parseInternalDisplay(json) : QVariantMap{});
    });
    connect(&reader_, &QProcess::errorOccurred, this, [this](QProcess::ProcessError error) {
        if (error == QProcess::FailedToStart) finish({});
    });
    for (auto* screen : QGuiApplication::screens()) observe(screen);
    connect(qGuiApp, &QGuiApplication::screenAdded, this, [this](QScreen* screen) {
        observe(screen);
        debounce_.start();
    });
    connect(qGuiApp, &QGuiApplication::screenRemoved, this, [this] { debounce_.start(); });
    refresh();
}

DisplayInfo::~DisplayInfo() {
    preview_.disconnect(this);
    if (preview_.state() != QProcess::NotRunning) {
        preview_.closeWriteChannel();
        if (!preview_.waitForFinished(20000)) {
            preview_.kill();
            preview_.waitForFinished(500);
        }
    }
    reader_.disconnect(this);
    if (reader_.state() != QProcess::NotRunning) {
        reader_.kill();
        reader_.waitForFinished(500);
    }
}

int DisplayInfo::secondsLeft() const {
    return awaitingConfirmation_ ? qMax(0, 15 - static_cast<int>(confirmationStarted_.elapsed() / 1000)) : 0;
}

void DisplayInfo::requestRefreshRate(double hz) {
    if (!switchAvailable() || changeBusy_ || !panel_.value("switchRates").toList().contains(hz)) return;
    startRefreshChange(hz);
}

bool DisplayInfo::requestAutomatedRefresh(double hz, std::function<bool()> approve) {
    if (!switchAvailable() || changeBusy_ || !approve || !panel_.value("switchRates").toList().contains(hz))
        return false;
    automaticApproval_ = std::move(approve);
    startRefreshChange(hz);
    return true;
}

void DisplayInfo::startRefreshChange(double hz) {
    changeBusy_ = true;
    decisionSent_ = false;
    changeStatus_ = tr("Applying refresh rate…");
    emit changeChanged();
    preview_.start(previewProgram_, {panel_.value("connector").toString(), panel_.value("modeId").toString(),
        panel_.value("width").toString(), panel_.value("height").toString(),
        QString::number(panel_.value("refreshRate").toDouble(), 'g', 17), QString::number(hz, 'g', 17)});
}

void DisplayInfo::keepRefreshRate() {
    if (awaitingConfirmation_ && secondsLeft() > 0) sendDecision('k');
}

void DisplayInfo::revertRefreshRate() {
    if (changeBusy_) sendDecision('r');
}

void DisplayInfo::sendDecision(char decision) {
    if (decisionSent_) return;
    decisionSent_ = true;
    preview_.write(&decision, 1);
    preview_.closeWriteChannel();
    awaitingConfirmation_ = false;
    countdown_.stop();
    changeStatus_ = decision == 'k' ? tr("Verifying refresh rate…") : tr("Restoring refresh rate…");
    emit changeChanged();
}

void DisplayInfo::finishChange(DisplayPreviewResult result) {
    const bool automatic = bool(std::exchange(automaticApproval_, {}));
    changeBusy_ = false;
    awaitingConfirmation_ = false;
    countdown_.stop();
    switch (result) {
    case DisplayPreviewResult::Kept: changeStatus_ = tr("Refresh rate confirmed"); break;
    case DisplayPreviewResult::Restored: changeStatus_ = tr("Previous refresh rate restored"); break;
    case DisplayPreviewResult::Unavailable: changeStatus_ = tr("Refresh rate change unavailable"); break;
    case DisplayPreviewResult::ChangedElsewhere: changeStatus_ = tr("KDE mode changed elsewhere"); break;
    default: changeStatus_ = tr("Check the current mode in KDE Display Configuration"); break;
    }
    refresh();
    emit changeChanged();
    if (automatic) emit automatedRefreshFinished(result);
}

void DisplayInfo::observe(QScreen* screen) {
    connect(screen, &QScreen::refreshRateChanged, this, [this] { debounce_.start(); });
    connect(screen, &QScreen::geometryChanged, this, [this] { debounce_.start(); });
}

void DisplayInfo::refresh() {
    if (!available_) return;
    if (reader_.state() != QProcess::NotRunning) {
        refreshPending_ = true;
        return;
    }
    timeout_.start();
    reader_.start(kscreenDoctor, {"--json"});
}

void DisplayInfo::finish(QVariantMap panel) {
    timeout_.stop();
    if (panel_ != panel) {
        panel_ = std::move(panel);
        emit panelChanged();
    }
    emit panelRefreshed();
    if (std::exchange(refreshPending_, false)) debounce_.start();
}

}
