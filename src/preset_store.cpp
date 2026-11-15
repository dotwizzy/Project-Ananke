#include "preset_store.hpp"

#include <QCryptographicHash>
#include <QFile>
#include <QSaveFile>

namespace ananke {

QByteArray presetDigest(const QByteArray& document) {
    return QCryptographicHash::hash(document, QCryptographicHash::Sha256).toHex();
}

PresetStore storeCustomPreset(const QString& path, const QByteArray& document, const QByteArray& lastDigest) {
    return storeManagedPreset(path, document, lastDigest.isEmpty() ? QList<QByteArray>{} : QList<QByteArray>{lastDigest});
}

PresetStore storeManagedPreset(const QString& path, const QByteArray& document, const QList<QByteArray>& ownDigests) {
    QFile file(path);
    if (file.open(QIODevice::WriteOnly | QIODevice::NewOnly)) {
        const bool written = file.write(document) == document.size() && file.flush();
        file.close();
        if (!written) {
            file.remove();
            return PresetStore::Failed;
        }
        return PresetStore::Created;
    }
    QFile existing(path);
    if (!existing.open(QIODevice::ReadOnly)) return PresetStore::Failed;
    const auto current = existing.read(1 << 20);
    const bool truncated = !existing.atEnd();
    existing.close();
    if (!truncated && current == document) return PresetStore::Unchanged;
    if (truncated || !ownDigests.contains(presetDigest(current))) return PresetStore::ChangedOutside;
    QSaveFile save(path);
    if (!save.open(QIODevice::WriteOnly) || save.write(document) != document.size() || !save.commit())
        return PresetStore::Failed;
    return PresetStore::Updated;
}

}  // namespace ananke
