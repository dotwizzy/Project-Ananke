#include "power_automation.hpp"

#include "power_profiles.hpp"

#include <QDBusMessage>
#include <QDBusPendingCallWatcher>
#include <QDBusPendingReply>
#include <QDBusServiceWatcher>
#include <QDBusVariant>
#include <QDir>
#include <QFile>
#include <QFileInfo>
#include <QPointer>
#include <QRegularExpression>
#include <QVariantMap>
#include <QtConcurrentRun>

#include <algorithm>
#include <utility>
#include <unistd.h>

namespace {
constexpr auto service = "org.freedesktop.UPower";
constexpr auto path = "/org/freedesktop/UPower";
constexpr auto properties = "org.freedesktop.DBus.Properties";
constexpr auto section = "PowerAutomation/";
const QStringList ids{"", "power-saver", "balanced", "performance"};
constexpr int maxRules = 24;

QString executableName(QString name) {
    name.replace('\\', '/');
    name = name.section('/', -1).trimmed().toCaseFolded();
    if (name.endsWith(".exe")) name.chop(4);
    return name;
}

bool validName(const QString& name) {
    return !name.isEmpty() && name.size() <= 120 &&
           std::ranges::none_of(name, [](QChar ch) { return ch.category() == QChar::Other_Control; });
}

QSet<QString> scanProcesses(const QString& root, const QSet<QString>& wanted) {
    QSet<QString> matches;
    static const QRegularExpression pid("^[0-9]+$");
    for (const auto& process : QDir(root).entryInfoList(QDir::Dirs | QDir::NoDotAndDotDot)) {
        if (!pid.match(process.fileName()).hasMatch() || process.ownerId() != getuid()) continue;
        const auto base = process.filePath();
        QFile cmdline(base + "/cmdline");
        if (cmdline.open(QIODevice::ReadOnly)) {
            const auto bytes = cmdline.read(4096);
            const auto end = bytes.indexOf('\0');
            if (end >= 0) {
                const auto name = executableName(QString::fromLocal8Bit(bytes.first(end)));
                if (wanted.contains(name)) matches.insert(name);
            }
        }
        const auto executable = executableName(QFileInfo(base + "/exe").symLinkTarget());
        if (wanted.contains(executable)) matches.insert(executable);
        if (matches.size() == wanted.size()) break;
    }
    return matches;
}

int choice(QSettings& settings, const QString& key, int max) {
    bool ok = false;
    const int value = settings.value(QString(section) + key, 0).toInt(&ok);
    return ok && value >= 0 && value <= max ? value : 0;
}
}

PowerAutomation::PowerAutomation(bool demo, PowerProfiles& profiles)
    : demo_(demo), profiles_(profiles), bus_(QDBusConnection::systemBus()), settings_(defaultSettings_), procRoot_("/proc") {
    initialize();
}

PowerAutomation::PowerAutomation(bool demo, PowerProfiles& profiles, QDBusConnection bus, QSettings& settings,
                                 const QString& procRoot)
    : demo_(demo), profiles_(profiles), bus_(std::move(bus)), settings_(settings), procRoot_(procRoot) {
    initialize();
}

void PowerAutomation::initialize() {
    if (demo_) return;
    enabled_ = settings_.value(QString(section) + "enabled", false).toBool();
    batteryChoice_ = choice(settings_, "battery", 2);
    mainsChoice_ = choice(settings_, "mains", 3);
    readGameRules();
    gamesTimer_.setInterval(2500);
    connect(&gamesTimer_, &QTimer::timeout, this, &PowerAutomation::scanGames);
    connect(&gamesWatcher_, &QFutureWatcher<QSet<QString>>::finished, this, [this] {
        if (!enabled_ || gameRules_.isEmpty()) return;
        const auto current = gamesWatcher_.result();
        if (current == runningGames_) return;
        runningGames_ = current;
        pickTarget();
    });
    debounce_.setSingleShot(true);
    debounce_.setInterval(350);
    retry_.setSingleShot(true);
    retry_.setInterval(180);
    connect(&debounce_, &QTimer::timeout, this, &PowerAutomation::readPower);
    connect(&retry_, &QTimer::timeout, this, &PowerAutomation::applyTarget);
    connect(&profiles_, &PowerProfiles::changed, this, [this] {
        if (!activeGame_.isEmpty() && !appliedGameProfile_.isEmpty() &&
            !profiles_.busy() && submitted_.isEmpty() && !profiles_.held() &&
            !profiles_.active().isEmpty() && profiles_.active() != appliedGameProfile_) {
            gameOverride_ = true;
            target_.clear();
            updateStatus(tr("Profile changed manually"));
        }
        if (!target_.isEmpty() && submitted_.isEmpty() && !retry_.isActive()) retry_.start();
    });
    connect(&profiles_, &PowerProfiles::profileSettled, this, [this] {
        if (submitted_.isEmpty()) return;
        const auto finished = std::exchange(submitted_, {});
        const bool confirmed = profiles_.active() == finished;
        if (submittingGame_ && confirmed) appliedGameProfile_ = finished;
        submittingGame_ = false;
        if (enabled_ && target_.isEmpty() && onBattery_) {
            updateStatus(confirmed ? tr("Profile confirmed by the desktop")
                                                        : tr("The desktop did not confirm the profile"));
        }
        if (std::exchange(reevaluateAfterWrite_, false)) pickTarget();
        if (!target_.isEmpty()) retry_.start();
    });
    bus_.connect(service, path, properties, "PropertiesChanged", this,
                 SLOT(propertiesChanged(QString,QVariantMap,QStringList)));
    auto* watcher = new QDBusServiceWatcher(service, bus_, QDBusServiceWatcher::WatchForOwnerChange, this);
    connect(watcher, &QDBusServiceWatcher::serviceOwnerChanged, this, [this] {
        target_.clear();
        onBattery_.reset();
        debounce_.start();
        emit powerSourceChanged();
    });
    updateGamePolling();
    readPower();
}

int PowerAutomation::powerSource() const {
    if (reading_ || debounce_.isActive() || !onBattery_) return -1;
    return *onBattery_ ? 1 : 0;
}

void PowerAutomation::setEnabled(bool enabled) {
    if (demo_ || enabled_ == enabled) return;
    enabled_ = enabled;
    save();
    updateGamePolling();
    pickTarget();
}

void PowerAutomation::setChoice(bool onBattery, int value) {
    if (demo_ || value < 0 || value > (onBattery ? 2 : 3)) return;
    int& stored = onBattery ? batteryChoice_ : mainsChoice_;
    if (stored == value) return;
    stored = value;
    save();
    if (onBattery_ && *onBattery_ == onBattery) pickTarget();
}

void PowerAutomation::readGameRules() {
    const auto stored = settings_.value(QString(section) + "games").toList();
    QSet<QString> seen;
    for (const auto& item : stored) {
        const auto rule = item.toMap();
        const auto name = executableName(rule.value("executable").toString());
        const int profile = rule.value("profile").toInt();
        if (!validName(name) || seen.contains(name) || profile < 1 || profile > 3) continue;
        gameRules_.append(QVariantMap{{"executable", name}, {"profile", profile}});
        seen.insert(name);
        if (gameRules_.size() == maxRules) break;
    }
}

bool PowerAutomation::saveGameRule(const QString& executable, int profile) {
    if (demo_ || profile < 1 || profile > 3) return false;
    const auto name = executableName(executable);
    if (!validName(name)) return false;
    const QVariantMap rule{{"executable", name}, {"profile", profile}};
    for (auto& item : gameRules_) {
        if (item.toMap().value("executable").toString() != name) continue;
        item = rule;
        save();
        pickTarget();
        return true;
    }
    if (gameRules_.size() >= maxRules) return false;
    gameRules_.append(rule);
    save();
    updateGamePolling();
    return true;
}

void PowerAutomation::removeGameRule(int index) {
    if (demo_ || index < 0 || index >= gameRules_.size()) return;
    gameRules_.removeAt(index);
    save();
    updateGamePolling();
    pickTarget();
}

void PowerAutomation::updateGamePolling() {
    if (!enabled_ || gameRules_.isEmpty()) {
        gamesTimer_.stop();
        runningGames_.clear();
    } else {
        gamesTimer_.start();
        scanGames();
    }
}

void PowerAutomation::scanGames() {
    if (!enabled_ || gameRules_.isEmpty() || gamesWatcher_.isRunning()) return;
    QSet<QString> wanted;
    for (const auto& rule : gameRules_) wanted.insert(rule.toMap().value("executable").toString());
    gamesWatcher_.setFuture(QtConcurrent::run(scanProcesses, procRoot_, wanted));
}

void PowerAutomation::save() {
    settings_.setValue(QString(section) + "enabled", enabled_);
    settings_.setValue(QString(section) + "battery", batteryChoice_);
    settings_.setValue(QString(section) + "mains", mainsChoice_);
    settings_.setValue(QString(section) + "games", gameRules_);
    settings_.sync();
    emit changed();
}

void PowerAutomation::propertiesChanged(const QString& interface, const QVariantMap& values,
                                        const QStringList& invalidated) {
    if (interface == service && (values.contains("OnBattery") || invalidated.contains("OnBattery")))
        debounce_.start();
}

void PowerAutomation::readPower() {
    if (reading_) {
        readAgain_ = true;
        return;
    }
    auto message = QDBusMessage::createMethodCall(service, path, properties, "Get");
    message.setAutoStartService(false);
    message << QString(service) << QString("OnBattery");
    auto* pending = new QDBusPendingCallWatcher(bus_.asyncCall(message, 2000), this);
    reading_ = true;
    connect(pending, &QDBusPendingCallWatcher::finished, this, [this, pending] {
        const QDBusPendingReply<QDBusVariant> reply = *pending;
        pending->deleteLater();
        reading_ = false;
        if (std::exchange(readAgain_, false)) {
            readPower();
            return;
        }
        if (debounce_.isActive()) return;
        const auto value = reply.isValid() ? reply.value().variant() : QVariant{};
        const auto detected = value.metaType() == QMetaType::fromType<bool>()
                            ? std::optional<bool>(value.toBool()) : std::nullopt;
        if (detected != onBattery_) {
            onBattery_ = detected;
            pickTarget();
            emit powerSourceChanged();
        } else if (!detected && enabled_) {
            updateStatus(tr("Power source unavailable"));
        }
        if (!target_.isEmpty()) retry_.start();
    });
}

void PowerAutomation::pickTarget() {
    target_.clear();
    targetIsGame_ = false;
    restoreExpected_.clear();
    retry_.stop();
    if (!enabled_) {
        if (!activeGame_.isEmpty()) {
            activeGame_.clear();
            previousGameProfile_.clear();
            appliedGameProfile_.clear();
            gameOverride_ = false;
            emit changed();
        }
        updateStatus({});
        return;
    }
    if (!onBattery_) {
        updateStatus(tr("Waiting for the power source"));
        return;
    }
    const bool onBattery = *onBattery_;
    QString match;
    int gameChoice = 0;
    for (const auto& item : gameRules_) {
        const auto rule = item.toMap();
        const auto executable = rule.value("executable").toString();
        const int profile = rule.value("profile").toInt();
        if (runningGames_.contains(executable) && (!onBattery || profile != 3)) {
            match = executable;
            gameChoice = profile;
            break;
        }
    }
    auto base = ids[onBattery ? batteryChoice_ : mainsChoice_];
    if (match.isEmpty() && !activeGame_.isEmpty()) {
        if (!submitted_.isEmpty()) {
            reevaluateAfterWrite_ = true;
            return;
        }
        const bool overridden = gameOverride_ || (!appliedGameProfile_.isEmpty() &&
                                                profiles_.active() != appliedGameProfile_);
        if (base.isEmpty()) base = std::exchange(previousGameProfile_, {});
        restoreExpected_ = std::exchange(appliedGameProfile_, {});
        activeGame_.clear();
        previousGameProfile_.clear();
        gameOverride_ = false;
        emit changed();
        if (overridden) {
            updateStatus(tr("Kept the manually selected profile"));
            return;
        }
    }
    if (!match.isEmpty()) {
        if (activeGame_.isEmpty()) previousGameProfile_ = profiles_.active();
        if (activeGame_ != match) {
            activeGame_ = match;
            emit changed();
        }
        if (gameOverride_) return;
        target_ = ids[gameChoice];
        targetIsGame_ = true;
    } else if (!onBattery || base != "performance") {
        target_ = base;
    }
    if (target_.isEmpty()) updateStatus(tr("Leave the current profile unchanged"));
    else retry_.start();
}

void PowerAutomation::applyTarget() {
    if (!enabled_ || target_.isEmpty() || !submitted_.isEmpty() || debounce_.isActive() || reading_) return;
    if (profiles_.busy() || profiles_.held() || profiles_.active().isEmpty()) {
        updateStatus(tr("Waiting for the desktop power service"));
        return;
    }
    if (!profiles_.choices().contains(target_)) {
        target_.clear();
        updateStatus(tr("The requested profile is unavailable"));
        return;
    }
    if (!restoreExpected_.isEmpty() && profiles_.active() != restoreExpected_) {
        target_.clear();
        updateStatus(tr("Kept the manually selected profile"));
        return;
    }
    if (profiles_.active() == target_) {
        if (targetIsGame_) appliedGameProfile_ = target_;
        target_.clear();
        updateStatus(tr("The requested profile is already active"));
        return;
    }
    const int source = powerSource();
    if (profiles_.trySelect(target_, false, [automation = QPointer(this), source] {
        return automation && automation->enabled_ && source >= 0 && automation->powerSource() == source;
    })) {
        if (targetIsGame_ && previousGameProfile_.isEmpty()) previousGameProfile_ = profiles_.active();
        submittingGame_ = targetIsGame_;
        submitted_ = std::exchange(target_, {});
        updateStatus(submittingGame_ ? tr("Applying the game profile…") : tr("Applying the power source profile…"));
    } else {
        // Every lasting reason was checked above: the profile service is
        // only reading right now, and a quiet read no longer signals.
        retry_.start();
    }
}

void PowerAutomation::updateStatus(const QString& status) {
    if (status_ == status) return;
    status_ = status;
    emit changed();
}
