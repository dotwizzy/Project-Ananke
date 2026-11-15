#include "health_rules.hpp"

#include <QDir>
#include <QRegularExpression>

namespace ananke {

QVariantMap driveHealth(const NvmeReport& report) {
    QString model = report.model;
    model.replace('_', ' ');
    model = model.simplified();
    if (model.startsWith("SKHynix ")) model.replace(0, 8, "SK hynix ");
    if (model.isEmpty()) model = QStringLiteral("NVMe drive");

    QStringList details;
    if (report.percentUsed >= 0) details << QString::number(report.percentUsed) + "% worn";
    if (report.temperatureKelvin > 0) details << QString::number(report.temperatureKelvin - 273) + " °C";
    if (report.powerOnHours >= 0) details << QString::number(report.powerOnHours) + " h on";

    if (!report.hasSmart)
        return {{"model", model}, {"verdict", "Unknown"}, {"detail", "Health data unavailable"}, {"reasons", QStringList{}}};

    QStringList reasons;
    for (const auto& warning : report.criticalWarnings) reasons << "warning: " + warning;
    if (report.availableSpare >= 0 && report.spareThreshold >= 0 && report.availableSpare < report.spareThreshold)
        reasons << "spare below threshold";
    if (report.mediaErrors > 0) reasons << QString::number(report.mediaErrors) + " media errors";
    if (report.percentUsed >= 100) reasons << "rated endurance used";

    return {{"model", model},
            {"verdict", reasons.isEmpty() ? "Healthy" : "Check"},
            {"detail", details.isEmpty() ? QStringLiteral("SMART data") : details.join(" · ")},
            {"reasons", reasons}};
}

NvidiaAccess nvidiaAccess(const QString& runtimeStatus, const QString& powerInfo, int otherHolders) {
    if (runtimeStatus.trimmed() != "active") return NvidiaAccess::Asleep;
    static const QRegularExpression d3(R"(^\s*Runtime D3 status:\s*(.+?)\s*$)", QRegularExpression::MultilineOption);
    const auto match = d3.match(powerInfo);
    // With runtime D3 disabled the RTX stays powered whatever happens, so a
    // reading does not change its power state. Otherwise, or when the
    // driver does not say, read only while another program keeps it awake.
    if (match.hasMatch() && match.captured(1).startsWith("Disabled")) return NvidiaAccess::Read;
    return otherHolders > 0 ? NvidiaAccess::Read : NvidiaAccess::LetSleep;
}

QVariantMap parseNvidiaSmi(const QString& line) {
    const auto fields = line.trimmed().split(',');
    if (fields.size() != 4) return {};
    static const char* names[] = {"temperature", "load", "clock", "power"};
    QVariantMap result;
    for (int i = 0; i < 4; ++i) {
        const auto text = fields[i].trimmed();
        if (text.startsWith('[') || text.isEmpty()) continue;
        bool ok = false;
        const double value = text.toDouble(&ok);
        if (!ok || value < 0) return {};
        result.insert(names[i], value);
    }
    return result;
}

QStringList mesaShaderCacheDirs(const QProcessEnvironment& environment) {
    QStringList bases;
    const auto mesa = environment.value("MESA_SHADER_CACHE_DIR");
    if (QDir::isAbsolutePath(mesa)) bases << QDir::cleanPath(mesa);
    const auto xdg = environment.value("XDG_CACHE_HOME");
    const auto home = environment.value("HOME");
    if (QDir::isAbsolutePath(xdg)) bases << QDir::cleanPath(xdg);
    else if (QDir::isAbsolutePath(home)) bases << QDir::cleanPath(home + "/.cache");

    QStringList dirs;
    for (const auto& base : bases)
        for (const auto* name : {"mesa_shader_cache", "mesa_shader_cache_db", "mesa_shader_cache_sf", "radv_builtin_shaders"}) {
            const auto path = base + '/' + name;
            if (!dirs.contains(path)) dirs << path;
        }
    return dirs;
}

QByteArray vkBasaltConfig(const QString& effect) {
    if (effect != "cas" && effect != "smaa" && effect != "fxaa") return {};
    return "# Written by Ananke Linux for one Steam launch option.\n"
           "effects = " + effect.toUtf8() + "\n"
           "toggleKey = Home\n"
           "enableOnLaunch = True\n";
}

}  // namespace ananke
