#pragma once

#include <QFile>

namespace ananke {

inline constexpr auto fnLockBrightness = "/sys/class/leds/platform::fnlock/brightness";

inline QByteArray readFnLockAttribute(const QString& path) {
    QFile file(path);
    if (!file.open(QIODevice::ReadOnly)) return {};
    const auto value = file.read(128);
    return value.size() < 128 ? value.trimmed() : QByteArray{};
}

inline int readFnLock() {
    if (readFnLockAttribute("/sys/class/dmi/id/sys_vendor") != "LENOVO" ||
        readFnLockAttribute("/sys/class/dmi/id/product_name") != "83M0" ||
        readFnLockAttribute("/sys/class/leds/platform::fnlock/max_brightness") != "1") return -1;
    const auto current = readFnLockAttribute(fnLockBrightness);
    if (current == "0") return 0;
    if (current == "1") return 1;
    return -1;
}

}
