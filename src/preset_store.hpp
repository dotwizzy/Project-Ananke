#pragma once

#include <QByteArray>
#include <QList>
#include <QString>

namespace ananke {

enum class PresetStore { Created, Unchanged, Updated, ChangedOutside, Failed };

// Writes Ananke's custom Easy Effects preset at path. A missing file is
// created; an existing one is replaced only while its SHA-256 still equals
// lastDigest, the digest of what Ananke wrote last time, so a file someone
// edited or put there by hand is left alone.
PresetStore storeCustomPreset(const QString& path, const QByteArray& document, const QByteArray& lastDigest);

// The same, accepting any of the digests of documents Ananke may have
// written under this name before, for example by an earlier release.
PresetStore storeManagedPreset(const QString& path, const QByteArray& document, const QList<QByteArray>& ownDigests);

QByteArray presetDigest(const QByteArray& document);

}  // namespace ananke
