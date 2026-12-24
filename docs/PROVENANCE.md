# Provenienza e separazione delle release

Riferimento: [dotwizzy/project-ananke](https://github.com/dotwizzy/project-ananke), edizione Windows, pubblica dal 14 dicembre 2026.
Baseline locale letta: branch `feat/color-sound`, commit `38838b8c629c714128f49127a6b2b9c3447b821d`; main remoto osservato `416eb9bffee85120c25ddc4cffbe808735f7a205`.

Le misure hardware originarie riguardavano BIOS RGCN35WW; il PC ora riporta RGCN36WW. I limiti storici non sono automaticamente autorizzati come valori scrivibili sul nuovo BIOS.

Ripresi come specifica: palette, nomi delle nove pagine, valori profili, formato `.ananke`, struttura delle query Spectrum e vincoli curve. Fixture ricreate con dati sintetici. Nessun dump di firmware, seriale, file utente o binario Windows viene distribuito nell'archivio Linux.

La conoscenza del protocollo Spectrum e dell'interfaccia firmware arriva dall'edizione Windows, che l'ha appresa leggendo [Lenovo Legion Toolkit](https://github.com/LenovoLegionToolkit-Team/LenovoLegionToolkit) (GPL-3.0). L'edizione Windows dichiara di non averne copiato codice. Vedere [CREDITS](../CREDITS.md).

I quattro profili audio usano solo pochi valori numerici dichiarati nei file Nahimic installati da Lenovo; i file non sono inclusi.

Riferimenti tecnici consultati:

- [Kernel: Lenovo WMI Gamezone](https://docs.kernel.org/wmi/devices/lenovo-wmi-gamezone.html).
- [Kernel: platform_profile](https://cdn.kernel.org/doc/html/latest/userspace-api/sysfs-platform_profile.html).
- [Kernel: hidraw](https://docs.kernel.org/hid/hidraw.html).
- [NVIDIA: moduli aperti e Blackwell](https://download.nvidia.com/XFree86/Linux-x86_64/580.95.05/README/kernel_open.html).
- [RPM Fusion: spec nvidia-kmod](https://github.com/rpmfusion/nvidia-kmod/blob/master/nvidia-kmod.spec), consultato per la selezione kernel-open; la versione risolta da DNF sarà registrata durante il collaudo.
- [RPM Fusion: pacchetti userspace NVIDIA](https://github.com/rpmfusion/xorg-x11-drv-nvidia/blob/master/xorg-x11-drv-nvidia.spec).
- [Valve: regole Steam Input](https://github.com/ValveSoftware/steam-devices/blob/master/60-steam-input.rules).
- [Qt: qt_add_qml_module](https://doc.qt.io/qt-6/qt-add-qml-module.html).

I collegamenti a sorgenti mobili non fissano le versioni di una futura installazione. La presenza della documentazione non prova il supporto effettivo dell'esemplare.

Strumenti locali di verifica: Zig 0.15.2, PySide6 Essentials 6.8.3, Python 3.12.14 e Git Bash. Le loro dipendenze non sono incluse nell'archivio prodotto. Il renderer PySide è un attrezzo di sviluppo con backend simulato; il prodotto resta C++/Qt Linux.
