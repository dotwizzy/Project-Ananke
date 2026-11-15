#include "display_modes.hpp"

#include <QJsonArray>
#include <QJsonDocument>
#include <QJsonObject>
#include <QRegularExpression>

#include <algorithm>
#include <cmath>
#include <set>

namespace ananke {
namespace {

bool internalConnector(const QString& name) {
    return name.startsWith("eDP-") || name.startsWith("LVDS-") || name.startsWith("DSI-");
}

bool writableConnector(const QString& name) {
    static const QRegularExpression pattern("^(eDP|LVDS|DSI)-[0-9]+$");
    return pattern.match(name).hasMatch();
}

bool uniqueMode(const InternalDisplay& panel, const DisplayMode& mode) {
    static const QRegularExpression idPattern("^[0-9]+$");
    return idPattern.match(mode.id).hasMatch() &&
           std::count_if(panel.modes.begin(), panel.modes.end(),
                         [&mode](const DisplayMode& item) { return item.id == mode.id; }) == 1;
}

}

std::optional<InternalDisplay> readInternalDisplay(const QByteArray& json) {
    const auto outputs = QJsonDocument::fromJson(json).object().value("outputs").toArray();
    QJsonObject output;
    for (const auto& entry : outputs) {
        const auto candidate = entry.toObject();
        if (!candidate.value("connected").toBool() || !candidate.value("enabled").toBool() ||
            !internalConnector(candidate.value("name").toString())) continue;
        if (!output.isEmpty()) return {};
        output = candidate;
    }
    if (output.isEmpty()) return {};

    const auto activeId = output.value("currentModeId").toString();
    if (activeId.isEmpty()) return {};
    InternalDisplay panel;
    panel.connector = output.value("name").toString();
    const auto modes = output.value("modes").toArray();
    bool activeSeen = false;
    for (const auto& entry : modes) {
        const auto item = entry.toObject();
        const auto size = item.value("size").toObject();
        DisplayMode mode{item.value("id").toString(),
                         QSize(size.value("width").toInt(), size.value("height").toInt()),
                         item.value("refreshRate").toDouble()};
        const bool valid = !mode.id.isEmpty() && !mode.size.isEmpty() && std::isfinite(mode.hz) && mode.hz > 0;
        if (mode.id == activeId) {
            if (activeSeen || !valid) return {};
            activeSeen = true;
            panel.active = mode;
        }
        // Keep invalid entries with an ID for duplicate-ID detection.
        if (!mode.id.isEmpty()) panel.modes.append(mode);
    }
    if (!activeSeen) return {};
    return panel;
}

std::optional<DisplayMode> selectRefresh(const InternalDisplay& panel, double hz) {
    if (!writableConnector(panel.connector) || !std::isfinite(hz) || hz <= 0 ||
        hz == panel.active.hz || !uniqueMode(panel, panel.active)) return {};
    std::optional<DisplayMode> selected;
    for (const auto& mode : panel.modes) {
        if (mode.size != panel.active.size || mode.hz != hz) continue;
        if (selected || !uniqueMode(panel, mode)) return {};
        selected = mode;
    }
    return selected;
}

QVariantMap parseInternalDisplay(const QByteArray& json) {
    const auto panel = readInternalDisplay(json);
    if (!panel) return {};

    std::set<double> rates;
    for (const auto& mode : panel->modes)
        if (mode.size == panel->active.size && std::isfinite(mode.hz) && mode.hz > 0)
            rates.insert(mode.hz);

    QVariantList available;
    QVariantList selectable;
    for (double rate : rates) {
        available.append(rate);
        if (selectRefresh(*panel, rate)) selectable.append(rate);
    }
    return {{"connector", panel->connector}, {"modeId", panel->active.id},
            {"width", panel->active.size.width()}, {"height", panel->active.size.height()},
            {"refreshRate", panel->active.hz}, {"refreshRates", available}, {"switchRates", selectable}};
}

std::optional<double> powerRefreshRate(const QVariantMap& panel, bool onBattery) {
    const auto rates = panel.value("refreshRates").toList();
    if (rates.isEmpty()) return {};
    const auto rate = onBattery ? rates.front() : rates.back();
    if (rate == panel.value("refreshRate") || panel.value("switchRates").toList().contains(rate))
        return rate.toDouble();
    return {};
}

DisplayPreviewResult previewRefresh(const QString& connector, const DisplayMode& expected, double hz,
                                    const ReadDisplay& read, const ApplyDisplay& apply,
                                    const std::function<bool()>& decide) {
    using Result = DisplayPreviewResult;
    const auto before = read();
    if (!before) return Result::Unavailable;
    if (before->connector != connector || before->active != expected) return Result::ChangedElsewhere;
    const auto target = selectRefresh(*before, hz);
    if (!target) return Result::Unavailable;

    const bool applied = apply(connector, target->id);
    const auto preview = read();
    if (!preview) return Result::Unconfirmed;
    if (preview->connector != connector) return Result::ChangedElsewhere;
    if (preview->active == expected) return Result::Unavailable;
    if (preview->active != *target) return Result::ChangedElsewhere;

    const bool keep = applied && decide();
    const auto current = read();
    if (!current) return Result::Unconfirmed;
    if (current->connector != connector) return Result::ChangedElsewhere;
    if (current->active == expected) return keep ? Result::ChangedElsewhere : Result::Restored;
    if (current->active != *target) return Result::ChangedElsewhere;
    if (keep) return Result::Kept;

    if (!current->modes.contains(expected) || !uniqueMode(*current, expected))
        return Result::Unconfirmed;
    apply(connector, expected.id);
    const auto restored = read();
    return restored && restored->connector == connector && restored->active == expected
           ? Result::Restored : Result::Unconfirmed;
}

}
