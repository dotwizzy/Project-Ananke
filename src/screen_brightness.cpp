#include "screen_brightness.hpp"

#include <QDBusConnection>
#include <QDBusMessage>
#include <QDBusReply>
#include <QDBusVariant>
#include <QRegularExpression>
#include <QtConcurrentRun>

#include <cmath>
#include <optional>
#include <utility>

namespace {
constexpr auto service = "org.kde.ScreenBrightness";
constexpr auto root = "/org/kde/ScreenBrightness";
constexpr auto display = "org.kde.ScreenBrightness.Display";
constexpr auto properties = "org.freedesktop.DBus.Properties";
constexpr int callTimeoutMs = 750;

QDBusMessage call(const QDBusConnection& bus, const QString& owner, const QString& path,
                  const QString& interface, const QString& method, const QVariantList& arguments) {
    auto message = QDBusMessage::createMethodCall(owner, path, interface, method);
    message.setAutoStartService(false);
    message.setArguments(arguments);
    return bus.call(message, QDBus::Block, callTimeoutMs);
}

struct Panel {
    QString path;
    int level;
    int maximum;

    int percent() const { return static_cast<int>(std::lround(100.0 * level / maximum)); }
};

std::optional<Panel> internalPanel(const QDBusConnection& bus, const QString& owner) {
    const QDBusReply<QDBusVariant> names = call(bus, owner, root, properties, "Get", {QString(service), QString("DisplaysDBusNames")});
    if (!names.isValid()) return {};
    const auto ids = names.value().variant().toStringList();
    if (ids.size() > 8) return {};
    static const QRegularExpression validId("^display[0-9]+$");
    std::optional<Panel> panel;
    for (const auto& id : ids) {
        if (!validId.match(id).hasMatch()) return {};
        const QString path = QString(root) + '/' + id;
        const QDBusReply<QVariantMap> reply = call(bus, owner, path, properties, "GetAll", {QString(display)});
        if (!reply.isValid()) return {};
        const auto values = reply.value();
        const auto internal = values.value("IsInternal");
        if (internal.metaType() != QMetaType::fromType<bool>()) return {};
        if (!internal.toBool()) continue;
        const auto level = values.value("Brightness");
        const auto maximum = values.value("MaxBrightness");
        if (panel || level.metaType() != QMetaType::fromType<int>() ||
            maximum.metaType() != QMetaType::fromType<int>() ||
            maximum.toInt() <= 0 || level.toInt() < 0 || level.toInt() > maximum.toInt()) return {};
        panel = Panel{path, level.toInt(), maximum.toInt()};
    }
    return panel;
}
}

ScreenBrightness::ScreenBrightness(bool demo) : demo_(demo) {
    if (demo_) return;
    connect(&watcher_, &QFutureWatcher<Result>::finished, this, [this] {
        const auto result = watcher_.result();
        percent_ = result.percent;
        running_ = false;
        const int queued = std::exchange(queuedPercent_, -1);
        if (queued >= 0 && percent_ >= 0) {
            start(queued);
            emit changed();
            return;
        }
        if (busy_) status_ = result.status;
        busy_ = false;
        emit changed();
    });
    connect(&timer_, &QTimer::timeout, this, &ScreenBrightness::refresh);
    timer_.start(3000);
    refresh();
}

ScreenBrightness::~ScreenBrightness() {
    watcher_.waitForFinished();
}

void ScreenBrightness::setMonitoring(bool enabled) {
    if (enabled == timer_.isActive()) return;
    if (enabled && !demo_) {
        timer_.start();
        refresh();
    } else {
        timer_.stop();
    }
}

void ScreenBrightness::refresh() {
    if (!demo_ && !running_ && !busy_) start(-1);
}

void ScreenBrightness::setPercent(int percent) {
    if (demo_ || busy_ || percent_ < 0 || percent < 5 || percent > 100) return;
    if (percent == percent_) return;
    busy_ = true;
    status_.clear();
    if (running_) queuedPercent_ = percent;
    else start(percent);
    emit changed();
}

void ScreenBrightness::start(int requested) {
    running_ = true;
    watcher_.setFuture(QtConcurrent::run(&ScreenBrightness::query, requested));
}

ScreenBrightness::Result ScreenBrightness::query(int requested) {
    const auto bus = QDBusConnection::sessionBus();
    const QDBusReply<QString> owner = call(bus, "org.freedesktop.DBus", "/org/freedesktop/DBus",
                                          "org.freedesktop.DBus", "GetNameOwner", {QString(service)});
    if (!owner.isValid()) return {-1, tr("Screen brightness unavailable")};
    const auto panel = internalPanel(bus, owner.value());
    if (!panel) return {-1, tr("Screen brightness unavailable")};
    if (requested < 0 || requested == panel->percent()) return {panel->percent(), {}};

    const int level = static_cast<int>(std::lround(requested * (panel->maximum / 100.0)));
    constexpr uint suppressIndicator = 1;
    const QDBusReply<void> changed = call(bus, owner.value(), panel->path, display, "SetBrightness",
                                          {level, suppressIndicator});
    const auto observed = internalPanel(bus, owner.value());
    if (!observed || observed->path != panel->path)
        return {-1, tr("KDE did not confirm the brightness")};
    const auto status = changed.isValid() && observed->level == level
        ? QString{} : tr("KDE reports %1% brightness").arg(observed->percent());
    return {observed->percent(), status};
}
