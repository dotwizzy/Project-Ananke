#pragma once

#include <QList>
#include <QSize>
#include <QString>
#include <QVariantMap>

#include <functional>
#include <optional>

namespace ananke {

struct DisplayMode {
    QString id;
    QSize size;
    double hz = 0;
    bool operator==(const DisplayMode&) const = default;
};

struct InternalDisplay {
    QString connector;
    DisplayMode active;
    QList<DisplayMode> modes;
};

std::optional<InternalDisplay> readInternalDisplay(const QByteArray& json);
QVariantMap parseInternalDisplay(const QByteArray& json);
std::optional<DisplayMode> selectRefresh(const InternalDisplay& panel, double hz);
std::optional<double> powerRefreshRate(const QVariantMap& panel, bool onBattery);

enum class DisplayPreviewResult { Kept, Restored, Unavailable, ChangedElsewhere, Unconfirmed };
using ReadDisplay = std::function<std::optional<InternalDisplay>()>;
using ApplyDisplay = std::function<bool(const QString&, const QString&)>;

// decide returns true only when the user chooses to keep a verified preview.
DisplayPreviewResult previewRefresh(const QString& connector, const DisplayMode& expected, double hz,
                                    const ReadDisplay& read, const ApplyDisplay& apply,
                                    const std::function<bool()>& decide);

}
