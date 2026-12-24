# Ananke Linux — CachyOS / Fedora 45 KDE · Legion 83M0

Progetto pubblico, Linux soltanto: vive nel branch `linux` di [dotwizzy/project-ananke](https://github.com/dotwizzy/project-ananke). **Versione 0.1.0 diagnostica, non release hardware completa.**
Fedora si installa dal supporto ufficiale; questo progetto fornisce uno script da eseguire dopo l'installazione, una UI Qt/QML e un nucleo C++20. Non genera ISO.

La release e il repository Ananke Windows sono un riferimento in sola lettura. Non condividiamo installazione, impostazioni, servizi o pipeline di rilascio. Nessun upload, telemetria o aggiornamento automatico è previsto.

## Contenuto disponibile

Riferimento grafico vincolante per il porting: [UI Windows e screenshot conservati](docs/UI_REFERENCE.md). La UI diagnostica attuale deve ancora essere adeguata alla fedeltà richiesta.

- `scripts/postinstall.sh`: controllo preliminare e fasi base, Steam e NVIDIA; verifica modello 83M0 e Fedora 45, transazioni interattive.
- `ananke-cli`: lettura locale di profili kernel, sensori e batteria; validazione di file RGB `.ananke` senza inviarli al dispositivo.
- `ananke-linux`: interfaccia diagnostica con pagine e palette derivate dalla baseline Ananke; dati reali in sola lettura oppure demo esplicita.
- Verifica delle risposte Spectrum e dei limiti firmware, testata senza attuatori hardware. Le curve ventole non sono esposte dal driver e non c'è una guardia termica software.

## Prima di installare

Per raccogliere la situazione iniziale senza compilare o installare Ananke: [kit diagnostico autonomo](docs/DIAGNOSTICS.md), da usare sulla Fedora pulita o nella live. Creare lo ZIP con `python3 tools/package_diagnostics.py`.

Leggere [procedura post-installazione](docs/POSTINSTALL.md), [stato e limiti](docs/STATUS.md) e [piano completo](PLAN.md).
La procedura `--apply` e la build RPM devono ancora essere collaudate su Fedora 45. I test su fixture non certificano le transazioni DNF o il funzionamento fisico.

```bash
bash scripts/postinstall.sh --check --stage base
```

Il controllo non cambia il sistema. Un codice 2 indica prerequisiti mancanti o verifica offline incompleta; 1 indica un errore. Non eseguire lo script da Windows.

## CachyOS / Arch

Sistema attuale del Legion: CachyOS, KDE Wayland, kernel `linux-cachyos`.
NVIDIA, Steam e power-profiles-daemon sono già forniti da CachyOS, quindi
`postinstall.sh` (solo Fedora) non serve.

```bash
sudo pacman -S --needed base-devel cmake ninja qt6-base qt6-declarative layer-shell-qt
cmake -S . -B build -G Ninja -DCMAKE_BUILD_TYPE=RelWithDebInfo
cmake --build build && ctest --test-dir build --output-on-failure
cd packaging/arch && makepkg -f
sudo pacman -U "$PWD"/ananke-linux-*.pkg.tar.zst
```

Il PKGBUILD compila la cartella del progetto così com'è (modifiche non
committate incluse) e non scarica nulla. Gli helper vanno in
`/usr/lib/ananke-linux`. Collaudo del 24 novembre 2026 in
[STATUS](docs/STATUS.md#cachyos--24-novembre-2026).

## Compilare su Fedora

```bash
sudo dnf install gcc-c++ cmake ninja-build qt6-qtbase-devel qt6-qtdeclarative-devel python3
cmake -S . -B build -G Ninja -DCMAKE_BUILD_TYPE=RelWithDebInfo
cmake --build build
ctest --test-dir build --output-on-failure
python3 -m unittest discover -s tests -p 'test_postinstall.py' -v
./build/ananke-linux --demo
./build/ananke-cli --probe
```

L'applicazione va avviata come utente normale. `--demo` usa valori simulati; senza argomenti la GUI legge le interfacce Linux. Non ci sono comandi di scrittura firmware in questa versione.

Per il solo core: `-DANANKE_BUILD_GUI=OFF`. La compilazione portabile dei test non costituisce un'edizione Windows del prodotto.

## Pacchetto locale

```bash
python3 tools/package_source.py
sudo dnf install rpm-build
rpmbuild -tb artifacts/ananke-linux-0.1.0.tar.gz
```

Le dipendenze di compilazione sono quelle sopra. Il pacchetto RPM è stato compilato, installato e verificato su Fedora 45. Sono stati verificati l’integrità dei file, il probe live e l’avvio della demo dal binario installato. L'archivio include soltanto sorgenti, fixture e documentazione; esclude tool scaricati, build, report e qualunque repository Windows. Archivio e RPM non sono pubblicati come release: si costruiscono in locale con i comandi qui sopra.

Licenza: [GPL-3.0-or-later](LICENSE), come l'edizione Windows; vedi [Note sui diritti](NOTICE.md). Lo sviluppo Linux non modifica il codice né i workflow dell'edizione Windows sul branch `main`. [Provenienza](docs/PROVENANCE.md).

L’RPM 0.1.0-4 permette di scegliere Standard, Conservazione o Rapid charge in Display & battery tramite il servizio e polkit. Il contratto D-Bus e il collaudo sono descritti nella [guida al servizio](docs/HARDWARE_SERVICE.md).

Su KDE Wayland la release 5 mostra risoluzione e frequenze del pannello interno usando kscreen-doctor, fornito da libkscreen.

Nella release 6, su KDE Wayland si può scegliere un’altra frequenza per il pannello interno alla risoluzione corrente. La conferma scade dopo 15 secondi e avvia il ripristino.

Dalla release 7 la pagina System seleziona il profilo energetico tramite il servizio Power Profiles del desktop. La pagina Performance mostra il profilo Lenovo rilevato dal kernel.

Dalla release 8 Display & battery modifica la luminosità del pannello interno
tramite KDE e mostra il valore confermato dal desktop.

La release 9 mostra luminosità e slot attivo della tastiera Spectrum in
Overview e Keyboard. La [guida al servizio](docs/HARDWARE_SERVICE.md#lettura-della-tastiera-spectrum)
include i comandi di diagnosi.
