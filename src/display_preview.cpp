#include "display_modes.hpp"

#include <QCoreApplication>
#include <QProcess>

#include <cerrno>
#include <chrono>
#include <csignal>
#include <iostream>
#include <poll.h>
#include <unistd.h>

namespace {

std::optional<QByteArray> kscreen(const QStringList& args) {
    QProcess process;
    process.setStandardErrorFile(QProcess::nullDevice());
    process.start("/usr/bin/kscreen-doctor", args);
    if (!process.waitForStarted(500) || !process.waitForFinished(2500)) {
        process.kill();
        process.waitForFinished(500);
        return {};
    }
    if (process.exitStatus() != QProcess::NormalExit || process.exitCode() != 0) return {};
    return process.readAllStandardOutput();
}

bool waitForKeep() {
    using namespace std::chrono;
    std::cout << "preview" << std::endl;
    const auto deadline = steady_clock::now() + seconds(15);
    pollfd input{STDIN_FILENO, POLLIN, 0};
    while (steady_clock::now() < deadline) {
        const auto remaining = ceil<milliseconds>(deadline - steady_clock::now()).count();
        if (remaining <= 0) return false;
        const int ready = poll(&input, 1, static_cast<int>(remaining));
        if (ready < 0 && errno == EINTR) continue;
        if (ready <= 0 || !(input.revents & POLLIN)) return false;
        char decision = 0;
        return read(STDIN_FILENO, &decision, 1) == 1 && decision == 'k';
    }
    return false;
}

}

int main(int argc, char** argv) {
    // The GUI can disappear while a preview is being applied. A closed
    // stdout pipe must not interrupt the subsequent rollback.
    std::signal(SIGPIPE, SIG_IGN);
    QCoreApplication app(argc, argv);
    const auto args = app.arguments();
    using ananke::DisplayPreviewResult;
    if (args.size() != 7) return static_cast<int>(DisplayPreviewResult::Unavailable);

    bool widthOk, heightOk, previousOk, requestedOk;
    const QSize size(args[3].toInt(&widthOk), args[4].toInt(&heightOk));
    const auto previousHz = args[5].toDouble(&previousOk);
    const auto requestedHz = args[6].toDouble(&requestedOk);
    if (!widthOk || !heightOk || !previousOk || !requestedOk || size.isEmpty())
        return static_cast<int>(DisplayPreviewResult::Unavailable);

    const auto result = ananke::previewRefresh(args[1], {args[2], size, previousHz}, requestedHz,
        [] {
            for (int attempt = 0; attempt < 2; ++attempt) {
                const auto data = kscreen({"--json"});
                if (!data) continue;
                if (auto panel = ananke::readInternalDisplay(*data)) return panel;
            }
            return std::optional<ananke::InternalDisplay>{};
        },
        [](const QString& connector, const QString& mode) {
            return kscreen({"output." + connector + ".mode." + mode}).has_value();
        },
        waitForKeep);
    return static_cast<int>(result);
}
