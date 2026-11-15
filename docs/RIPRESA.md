# Punto di ripresa — 15 novembre 2026

L'utente ha approvato l'aspetto attuale come buona base e intende riprendere
quando avrà più disponibilità d'uso. Non considerare terminato il porting.

## Stato corrente

- Release 24 aggiunge grafici RPM e temperature in Fans, target delle
  ventole, limiti firmware e potenza reale del SoC e della batteria.
  Verificate le letture sul Legion e i due grafici nella GUI. L'overlay
  sul layer Wayland è stato visto sopra glxgears a schermo intero, con
  input vuoto e tastiera disabilitata. RPM installato, `rpm -V` passato
  e demo installata aperta su Fans.
- Release 23 prepara il recupero Spectrum alla ripresa. Su bus privato
  verificati risposta obsoleta, annullamento del cambio slot in coda e
  recupero dopo un tentativo fallito. Sul Legion, dalla GUI, verificato
  slot 1 → 2 → 1 a luminosità 9/9. Resta il ciclo fisico di sospensione e
  riattivazione. Release 23 installata, `rpm -V` passato e demo
  aperta su Keyboard. Il driver Lenovo installato non espone Windows key lock.
- Release 22 installata e verificata. Keyboard controlla Fn Lock tramite
  ideapad-laptop sul Legion. Dalla GUI il driver ha confermato 0 → 1 → 0.
  Una richiesta con stato atteso obsoleto è stata rifiutata. Demo
  installata aperta su Keyboard.
- Release 21, Apps ora gestisce autostart dell'utente e mostra i
  processi con handle RTX. Display & battery propone le opzioni di avvio
  GPU per Steam RPM. Colour & sound seleziona l'uscita predefinita.
  Verificate GUI, OpenGL e Vulkan sulle due GPU e cambio audio con
  sink virtuale, poi rimosso. Release installata e verificata con
  `rpm -V`. Demo Apps aperta dall'RPM con `--demo --apps`.
- Release 20, pagina Radeon con Games, Screen e Advanced e telemetria
  AMD. KDE sul Legion conferma ABM Off → 1 → Off in SDR e segnala
  VRR indisponibile. Verificati generazione delle opzioni Steam,
  limite MangoHud a 30 FPS e filtro RADV 8×. La demo si apre su
  Screen con `--demo --radeon`. I controlli globali Windows ADLX restano
  indisponibili. RPM 20 pronto in `artifacts/`, con digest verificati.
  RPM 20 installato, con `rpm -V ananke-linux` passato.
- Release 19, Colour & sound. KScreen gestisce sRGB, EDID e importazione
  ICC/ICM in SDR sul pannello interno. Ananke conserva gli ICC importati
  per la scelta successiva. Sul Lenovo Legion 83M0, OLED EDO4245, provati
  sette profili X-Rite per lo stesso pannello condivisi da Uzaxe. I file
  sono locali e la corrispondenza con la calibrazione individuale di
  questo esemplare va ancora verificata. Al termine, KScreen era in sRGB
  con HDR disattivato.
- Easy Effects 8 integra quattro preset Ananke di uscita, Flat, Music,
  Gaming e Voice. Tutti confermati sul servizio reale con configurazione
  temporanea. Music, Gaming e Voice usano un equalizzatore a dieci bande.
  Le curve sono di Ananke. Rimangono da verificare i preset Nahimic.
- RPM 19 installato e verificato con `rpm -V ananke-linux`. Dalla GUI
  installata, EDID → sRGB verificato in KDE; Flat, Music, Gaming e Voice
  verificati su Easy Effects in un ambiente di prova isolato. La demo
  dell'RPM è aperta su Colour & sound.
- Release 18 installata. Extreme e Custom collaudati, modifica e
  ripristino dei limiti CPU e GPU verificati. Full speed e Dust clean
  avviano un override temporaneo verificato sul Legion.
- Audio by Harman usa WirePlumber/PipeWire e apre Easy Effects per
  l’equalizzazione. Volume ripristinato al 35%. Fedora è in SDR.
- Release 17 implementa Game profiles in System. Verificato sul Legion
  con un processo locale di prova: Quiet all’avvio, Balanced alla
  chiusura. Su bus di test verificata la conservazione di un cambio
  manuale durante la sessione. Le regole restano opt-in.
- Release 16 aggiunge la regola frequenza minima su batteria e massima
  su rete. Disattivata all’inizio. Verificati su KDE 165 → 60 → 165 Hz
  a 2560×1600 con eventi UPower simulati e ripristino automatico anche
  quando la conferma automatica viene rifiutata.
- Release 15 installata. Aggiunge regole Quiet/Balanced per la batteria e
  Quiet/Balanced/Performance per l’alimentatore. Automazione disattivata
  per impostazione iniziale, verificata con UPower simulato e con un
  cambio Quiet → Balanced sul Legion collegato alla rete.
- Performance seleziona i tre profili desktop e legge i valori GPU dal
  driver Lenovo: cTGP 60 W, PPAB 15 W, soglia termica 87 °C.
- Nella build locale, System → Disks legge capienza, spazio disponibile
  e utilizzo dei filesystem di sistema e home. Sul Legion li raggruppa
  in una sola scheda Btrfs, 924,54 GiB disponibili su 951,28 GiB al test.
- Nella build locale, il tray sospende le letture periodiche di
  telemetria, luminosità dello schermo e input in base alle finestre
  visibili. L’overlay mantiene la telemetria e il pannello rapido
  mantiene sia telemetria sia input. Questi cambi sono inclusi nella release 15.
- Il sorgente Windows cambia pagina senza transizione. Le animazioni
  documentate del pannello rapido e delle miniature RGB sono già portate.
- Release 13 installata e collaudata su Plasma. Icona originale Windows,
  tray, istanza unica, avvio nascosto, pannello rapido animato, overlay,
  autostart facoltativo e Keep awake. Profile e Refresh dell’Overview
  sono collegati ai backend già esistenti.
- Release 14 aggiunge microfono e blocco touchpad in Keyboard e nel
  pannello rapido. Cambi e ripristino verificati su PipeWire e KWin.
- Release 12 installata. Keyboard offre Write to slot, Import e Export
  .ananke v1 per gli slot a singolo effetto. Sul Legion verificati i
  sei slot e 24 zone ciascuno, modifica di effetto e colore sullo
  slot 6, ripristino dei profili originali e reimportazione dei sei slot.
- Release 11 installata e verificata sul Legion. Da D-Bus, slot
  1 → 2 → 1 e luminosità 9 → 8 → 9, con rilettura e ripristino.
- Keyboard riprende la mappa Windows, le 13 miniature RGB con animazioni
  su hover, velocità, direzione e palette. Overview e Keyboard condividono
  il cursore Spectrum. La scheda Lighting dell’Overview cicla gli slot.
- Release 6 installata e verificata su Fedora 45 KDE Wayland.
- Conservazione e Rapid charge sono state collaudate dalla GUI con polkit
  e ripristino a Standard.
- Display & battery cambia frequenza tramite KDE con conferma a tempo.
  Verificati Keep a 60 Hz e ripristino automatico a 165 Hz dopo scadenza,
  sempre a 2560×1600.
- Release 10 installata. La CLI e il servizio Spectrum hanno confermato
  slot 1/6 e luminosità 9/9 sul Legion. Fn+Spazio verificato dalla GUI,
  con tutti e sei gli slot e ritorno allo slot 1.
- Efficiency → Balanced verificato dalla build live della release 7.
  Performance → Balanced verificato dalla GUI installata, con TuneD e
  Lenovo sincronizzati in entrambe le prove.

## Ambiente e lavoro completato

- Cartella Linux: /home/wizzydwarf/Documenti/fedoraananke.
- Fedora 45 KDE Wayland, Legion 83M0, BIOS RGCN36WW.
- Base, NVIDIA e gaming installati tramite il kit post-install.
- Kernel 7.3.3-300.fc45; NVIDIA 620.70.06, modulo Dual MIT/GPL,
  RTX associata a nvidia. Steam aperto; login non necessario per diagnosi.
- Una prima prova di sospensione/ripresa sembra riuscita secondo l'utente.
- Dipendenze C++ e Qt installate. Build nativa riuscita, test core e
  22 test Python passati. Probe reale in reports/ananke-probe-fedora.json.
- Corretto il rilevamento energetico: la funzione audio NVIDIA non compare
  più come seconda GPU; aggiunto test con audio sospeso e GPU attiva.
- UI rifatta con struttura delle nove pagine Windows e Overview di riferimento.
  Icone trascritte dai tracciati originali. Rendering 18 combinazioni
  pagina/tema, anche alla dimensione minima con dati reali, riuscito.
- Tema globale KDE: modalità e accento da SystemPalette; ruoli tonali CIELAB
  portati da Theme.cs. Dodici transizioni e contrasto testo >=4.5:1 verificati.
  Wayland riporta Window #202326 e Highlight #3daee9. L'oro precedente era
  solo il colore del tema Windows dell'utente, non un requisito fisso.

## Riferimento e vincoli

Repository Windows privato dotwizzy/project-ananke-legionlaptop, consultabile
tramite connettore GitHub già collegato (non serve gh auth nel terminale).
Baseline feat/color-sound, commit 38838b8c629c714128f49127a6b2b9c3447b821d.
Letti MainWindow.cs, Theme.cs, Pixel.cs, Controls.cs, ColorSoundPage.cs,
RadeonPage.cs. Screenshot salvati sotto docs/references.
Windows è riferimento in sola lettura; sviluppo Linux separato e privato.

## Riprendere da qui

1. Rileggere PLAN.md, docs/STATUS.md e docs/UI_REFERENCE.md.
2. Completare dettagli grafici e pagine ancora parziali. Restano grafici,
   selettori, stati e animazioni residue. Segoe UI non disponibile
   su Fedora; il font corrente usa il fallback locale.
3. Spectrum dopo sospensione reale collaudato il 15 novembre (un ciclo
   s2idle su rete, dettaglio in docs/STATUS.md); ripetere su batteria e
   con sospensioni lunghe. Il driver
   attuale espone i target temporanei delle ventole, senza lettura o
   scrittura delle curve. Win key lock e overdrive non sono esposti.
   Il cambio MUX resta nell'UEFI. cTGP e PPAB sono in lettura.
4. Validare ogni scrittura con rilettura e prove fisiche; protezioni ventole
   e ripristino prima di abilitare curve persistenti.
5. Collaudo Steam/Proton e controller reali, collegamenti audio e display
   esterni, alimentazione e riprese. Ibernazione ancora da predisporre.
   Overlay a schermo intero verificato con glxgears in XWayland.

Comandi locali:

    cmake --build build -j 4
    ctest --test-dir build --output-on-failure
    python3 -m unittest discover -s tests -p 'test_*.py' -v
    python3 tools/check_theme.py
    python3 tools/preview_qml.py --cli ./build/ananke-cli --output build/ui-check
    ./build/ananke-linux

Non dichiarare la matrice hardware o il piano completo sulla base di build,
fixture e screenshot. Stato dettagliato nei documenti sopra.

## Ultimo incremento completato e verificato

L'utente ha autorizzato un breve incremento prima della pausa. Completate
le letture in sola lettura di alimentatore e batteria e la loro UI:
- Stato alimentazione esterna online/offline/unknown, senza dedurlo da Full.
- Capacità piena e nominale in Wh, cicli; nessuna conversione charge_* in Wh.
- Etichetta capacità rispetto al nominale al posto di Salute batteria.
- Riscontro reale: collegato, 97%, Full, 84.6/80.0 Wh, 13 cicli.
- 61/61 controlli C++, 22 test Python, dodici transizioni tema e 18 rendering
  delle pagine con dati reali passati. Screenshot in build/ui-power.

Passaggio chiuso, nessuna transazione di sistema o scrittura firmware in corso.
Non confondere le finestre eventualmente rimaste aperte di build precedenti
con l'ultima build su disco. Per vederla avviare ./build/ananke-linux.
La percentuale di quota UI non è monitorabile con precisione dall'agente;
non affermare di averla sorvegliata o che sia esaurita.


## Ultimo blocco chiuso: luminosità display

Lettura actual_brightness/max_brightness collegata alla pagina Display & battery.
Il backend enumera le interfacce e preferisce una sola interfaccia raw rispetto
ai duplicati firmware; non sceglie arbitrariamente fra più interfacce raw.
Zero è valido; denominatore nullo, valori fuori intervallo e dati mancanti
restano indisponibili. Nessuna scrittura; la modifica resta gestita da KDE.
Riscontro reale: amdgpu_bl1, 504000/504000, 100%.
Verifica: 66/66 controlli core e 18 rendering pagina/tema con dati reali passati.
Fonte: https://docs.kernel.org/gpu/backlight.html.


## Ultimo blocco chiuso: intervalli CPU in sola lettura

Pagina Performance collegata a tre attributi Lenovo nativi: ppt_pl1_spl,
ppt_pl2_sppt, cpu_temp. Il probe enumera un handler Lenovo univoco sul
modello target, legge tipo/min/max/passo/current e pubblica firmwareLimits
nel JSON. Intervalli invalidi sono omessi; current fuori intervallo o passo
è null, non zero. UI mostra valori riportati dal driver, senza affermare
che siano applicati sotto carico. Nessuna scrittura o cambio profilo.

Riscontro reale Balanced: 65 W (40–90, passo 1), 85 W (45–100, passo 1),
limite termico 100 °C (85–100, passo 1). 100 °C NON è la temperatura CPU.
Le scelte GPU storiche Windows non sono più mostrate in live come se
fossero capability Linux; restano solo nella demo.

70/70 controlli C++, 22 test Python, dodici transizioni tema e 18 rendering
pagina/tema live passati. Snapshot aggiornato in reports/ananke-probe-fedora.json.
Fonte: https://docs.kernel.org/wmi/devices/lenovo-wmi-other.html.
L'utente chiede di aprire la demo alla fine dei blocchi per vedere la UI.
La demo usa dati simulati; la verifica live rimane separata.


## Ultimo blocco chiuso: modalità carica native

Scoperto BAT0/charge_types = Fast [Standard] Long_Life. Il vecchio
conservation_mode è presente ma si preferisce l'interfaccia power_supply.
Parser con elenco supportato e un solo valore attivo fra parentesi quadre;
stringhe malformate, modalità ignote, duplicati o selezioni multiple sono
rifiutati. Standard/Fast/Long_Life determinano gli stati visualizzati di
conservazione e carica rapida solo se quelle modalità sono supportate.
Dati assenti restano sconosciuti; nessuna scrittura implementata.

Riscontro reale: Standard, conservazione off, carica rapida off. La pagina
Display & battery mostra gli stati e la dicitura read only. La demo usa
stati simulati. Validazione: 83/83 controlli C++, 22 test Python, dodici
transizioni tema e 18 rendering live passati. Screenshot build/ui-charge.
Fonte ABI: https://raw.githubusercontent.com/torvalds/linux/master/Documentation/ABI/testing/sysfs-class-power

Prossimi lavori richiedono ancora implementazione: servizio D-Bus/polkit,
comandi tipizzati e autorizzati con rilettura, profili/TuneD, HID e ventole,
completamento UI e collaudo fisico. Non confondere gli stati letti con una
validazione delle scritture o del comportamento fisico della carica.


## Ultimo blocco chiuso: build pulita e RPM Fedora

Verificata build da archivio in directory separata: CMake/Ninja, CTest,
22 test Python, installazione sotto prefisso temporaneo, probe fixture,
18 rendering QML e avvio offscreen del binario installato.

Il primo rpmbuild mostrava un requisito libananke_core.so non incluso:
le macro Fedora abilitano BUILD_SHARED_LIBS. Il core è ora dichiarato
STATIC in CMake perché è privato ai due eseguibili. Ricostruzione RPM
su Fedora 45 riuscita, incluso %check. Verificati digest, dipendenze
risolte dai pacchetti presenti, file desktop, CLI e GUI estraendo il
pacchetto in build/rpm-preview-7zpmupy6. Non eseguita installazione DNF.

- RPM: artifacts/ananke-linux-0.1.0-1.fc45.x86_64.rpm e SHA256 adiacente.
- Sorgente usato: artifacts/ananke-linux-0.1.0.tar.gz, SHA256
  e6a391fa53cf03e129c8efbfe837b57d64280014ec4c41b95d99503a9dcb06d1.
- Log di build: build/rpm-checkpoint/build.log.

Comando usato: rpmbuild -tb con _tmppath /tmp e _topdir nel workspace.
Artefatti locali privati, nessuna pubblicazione. La GUI resta diagnostica;
nessuna scrittura hardware. Passaggio chiuso, nessuna operazione pendente.


## Installazione Fedora 45 verificata — 11 novembre 2026

Il controllo DNF offline ha previsto l'aggiunta del solo RPM locale
ananke-linux-0.1.0-1.fc45.x86_64. L'utente ha completato la transazione
con sudo nel terminale. `rpm -V ananke-linux` nella sessione host è passato.
RPM possiede entrambi gli eseguibili e il launcher desktop. Il CLI installato
ha riconosciuto il Legion 83M0 in Balanced e letto tre limiti CPU. Report in
`reports/ananke-probe-installed-20261111.json`. Avviata la demo da
`/usr/bin/ananke-linux --demo` nella sessione KDE.

Per riprendere il porting, usare la build locale durante lo sviluppo e
rigenerare l'RPM a fine blocco. La versione installata è l'anteprima
diagnostica in sola lettura. Il servizio D-Bus/polkit e il primo comando
hardware tipizzato con rilettura restano da implementare.


## Servizio D-Bus per la modalità di carica — 11 novembre 2026

Implementato `SetChargeMode(uu) → u` con 0 per Standard e 1 per
Conservazione. La richiesta usa il nome univoco del chiamante sul bus
per la verifica polkit. La policy predefinita richiede autenticazione
amministrativa nella sessione locale attiva. Il servizio opera su una
sola batteria presente del Lenovo 83M0, confronta lo stato atteso e
conferma il risultato con una rilettura. La richiesta di mantenere la
modalità attuale verifica l’autorizzazione senza scrivere.

Sono passati tre test CTest, incluso il rifiuto D-Bus sul bus privato,
e 22 test Python. L’RPM `artifacts/ananke-linux-0.1.0-2.fc45.x86_64.rpm`
include daemon, unità systemd, configurazione D-Bus e azione polkit.
Digest e dipendenze sono verificati. La demo è stata avviata dal pacchetto
estratto. La build e i test RPM sono registrati in `build/rpm-hardware/build.log`.

Fedora ha ancora installato l’RPM 0.1.0-1. Il prossimo collaudo consiste
nell’aggiornare alla release 2 e verificare attivazione e polkit con
la richiesta che mantiene Standard descritta in `docs/HARDWARE_SERVICE.md`.
Le transizioni fisiche e il collegamento dei comandi alla GUI sono da collaudare.


## Collaudo sul bus di sistema — 11 novembre 2026

Installato l’RPM `ananke-linux-0.1.0-2.fc45.x86_64` con DNF. Il piano
prevedeva il solo aggiornamento della release precedente. `rpm -V` è
passato. `pkaction` ha riconosciuto la policy con `auth_admin` per la
sessione locale attiva. L’introspezione D-Bus ha attivato il servizio e
mostrato `SetChargeMode(uu) → u`. L’unità systemd è risultata `active/running`.

La richiesta `0 0` senza autorizzazione interattiva è stata rifiutata.
La richiesta interattiva `0 0` è riuscita con risposta `u 0`. Il driver
riportava `Fast [Standard] Long_Life` prima e dopo. Questo verifica
l’attivazione, polkit e la conferma della modalità corrente. Il collaudo
fisico di Standard → Conservazione → Standard resta da eseguire.
Demo aperta dall’eseguibile `/usr/bin/ananke-linux` della release installata.


## Cambio di carica collaudato sul Legion — 11 novembre 2026

Con l’RPM 0.1.0-2 installato, il servizio ha completato due richieste
interattive sul bus di sistema. Standard → Conservazione ha restituito
`u 1` e la lettura `Fast Standard [Long_Life]`. Il ripristino
Conservazione → Standard ha restituito `u 0` e `Fast [Standard] Long_Life`.
La macchina è tornata alla modalità iniziale. Il collaudo verifica il
cambio dell’impostazione nel driver e il ripristino, non la soglia fisica
misurata durante una carica completa. Prossimo blocco: collegare il
controllo Conservazione nella GUI al comando D-Bus e aggiornare lo stato
solo sulla base della rilettura.


## Conservazione nella GUI — 11 novembre 2026

La pagina Display & battery collega Conservation a SetChargeMode. La GUI
scopre il servizio sul bus di sistema senza attivarlo durante la lettura.
Il controllo è disponibile sul Legion 83M0 con una sola batteria presente,
Standard e Long_Life supportati e una delle due modalità attiva. Fast e
demo restano in sola lettura. La richiesta è asincrona e usa polkit.
Il controllo resta bloccato fino alla nuova lettura del driver, anche
quando la richiesta è rifiutata o la risposta non conferma il cambio.

Verificati quattro test CTest, inclusi client e servizio su bus privati,
22 test Python, dodici transizioni tema, 18 rendering QML e il clic QML
con backend simulato. L’RPM `artifacts/ananke-linux-0.1.0-3.fc45.x86_64.rpm`
ha superato `%check` e la verifica digest. Il piano DNF aggiorna solo Ananke.
La build live è stata aperta per verificare il pulsante sul Legion.


## Release 3 installata — 11 novembre 2026

Dalla build GUI locale l’utente ha completato Standard → Conservazione
→ Standard con i prompt KDE. Il monitor in sola lettura ha osservato
entrambe le transizioni in BAT0/charge_types. L’utente ha poi aggiornato
Ananke con DNF. Verificati `rpm -V ananke-linux`, proprietà dei binari
GUI e servizio e stato finale Standard. La demo è stata aperta dal
binario installato. Il controllo Conservation è disponibile nella
pagina Display & battery dell’app normale avviata dal menu KDE.


## Release 4 con carica rapida — 11 novembre 2026

La pagina Display & battery espone Rapid charge quando il driver offre
Fast e Standard. Il servizio accetta il valore D-Bus 2 per Fast e
applica la stessa autorizzazione polkit, verifica dello stato atteso e
rilettura usate per Conservazione. Per passare tra Fast e Long_Life si
passa da Standard. Il servizio e la GUI rifiutano il cambio diretto.

Passati quattro test CTest, 22 test Python, 18 rendering QML, dodici
transizioni tema e il test del clic Rapid charge con backend simulato.
L’RPM `artifacts/ananke-linux-0.1.0-4.fc45.x86_64.rpm` ha superato il
controllo dei digest e DNF propone il solo aggiornamento di Ananke.
Lo scriptlet RPM chiede a systemd di riavviare il servizio se attivo
dopo l’aggiornamento. Log della build in `build/rpm-rapid-charge/build.log`.


## Release 4 installata e carica rapida collaudata — 11 novembre 2026

Aggiornata la release 3 alla 4 con DNF. `rpm -V ananke-linux` è passato.
L’unità systemd era attiva e il metodo sul bus di sistema ha restituito
la nuova firma logica dei valori, con 2 per Rapid. La chiamata con
valore 3 è stata rifiutata.

Dalla GUI installata l’utente ha autenticato Standard → Fast → Standard.
Il monitor del driver ha rilevato `[Fast] Standard Long_Life` e poi
`Fast [Standard] Long_Life`. L’impostazione iniziale è stata ripristinata.
Il collaudo riguarda la selezione della modalità riportata dal driver.
La velocità effettiva durante una ricarica resta da misurare.


## Release 5 con lettura display — 11 novembre 2026

La GUI legge `kscreen-doctor --json` in KDE Wayland e seleziona un solo
pannello interno connesso e attivo. Mostra la modalità corrente e le
frequenze disponibili alla stessa risoluzione. Aggiorna la lettura agli
eventi schermo Qt e all’apertura delle pagine rilevanti. In assenza di
una lettura univoca il campo è indisponibile. Il comando legge soltanto
la configurazione del compositor.

Riscontro reale in `reports/ananke-display-fedora.json`: eDP-1,
2560×1600, 165 Hz attivi e 60/165 Hz disponibili. Cinque test CTest,
22 test Python, dodici transizioni tema e 18 rendering live passati.
Screenshot della pagina in `build/ui-refresh-rate/dark-4.png`.

RPM `artifacts/ananke-linux-0.1.0-5.fc45.x86_64.rpm` verificato. DNF
propone il solo aggiornamento di Ananke. Sul sistema resta installata
la release 4. La release 5 è pronta per l’aggiornamento quando serve.


## Release 6 con cambio refresh — 11 novembre 2026

Display & battery propone le frequenze univoche alla risoluzione attiva.
Il processo `ananke-display-preview`, avviato come utente normale,
applica la modalità tramite KDE, verifica la lettura e attende Keep o
Revert per 15 secondi. Scadenza, rifiuto o chiusura della connessione
con la GUI avviano il ripristino. Il ripristino verifica che la modalità
sia ancora quella dell’anteprima. Se KDE non conferma lo stato, la GUI
chiede di controllare la configurazione display di KDE.

Il collaudo dalla build live ha osservato KDE passare da 165 Hz a 60 Hz
sul pannello eDP-1. L’utente ha confermato Keep e ha poi selezionato
manualmente 165 Hz. La scadenza automatica, il cambio esterno e il
ripristino dopo errore sono coperti in fixture. Passati cinque test CTest, 22 test Python, 18 rendering QML
con dati live e dodici transizioni tema.

RPM `artifacts/ananke-linux-0.1.0-6.fc45.x86_64.rpm` con helper in libexec
verificato. Il piano DNF aggiorna direttamente dalla release 4 installata.
La scadenza è stata poi verificata sul pannello reale avviando il helper
con stdin aperto e senza inviare Keep o Revert. KDE ha confermato 60 Hz
durante l’anteprima. Il helper ha restituito Restored dopo 16,5 s e
KDE ha riportato di nuovo 165 Hz alla stessa risoluzione. Resta da
installare la release 6.


## Release 6 installata — 11 novembre 2026

Aggiornamento diretto da release 4 con DNF. `rpm -V ananke-linux` è
passato. GUI e helper in libexec appartengono all’RPM release 6.
L’helper installato ha letto KDE e rifiutato una richiesta per la
frequenza già attiva. Il pannello è rimasto a 165 Hz e 2560×1600.
La demo è stata avviata dal binario installato. La prova reale di Keep
e del ripristino a scadenza è stata svolta sulla build locale equivalente.
Prossimo blocco: definire il coordinamento dei profili con TuneD prima
di abilitare cambi di profilo dalla GUI.


## Release 7 con profili energetici — 15 novembre 2026

System usa l’interfaccia Power Profiles di TuneD per Efficiency,
Balanced e Performance. Ananke rilegge il profilo corrente e i blocchi
temporanei prima di inviare il cambio. Mostra il profilo confermato dal
servizio e il profilo Lenovo riportato dal kernel su una riga separata.
Extreme e Custom rimangono consultabili nella pagina Performance.

Dalla build live l’utente ha selezionato Efficiency e poi Balanced.
Il monitor ha osservato TuneD power-saver con Lenovo low-power e il
ritorno di entrambi a balanced. Performance è offerto dal servizio e
resta da collaudare sul Legion.

L’RPM locale 0.1.0-7.fc45 ha superato i sei test CTest e la verifica dei
digest. DNF propone il solo aggiornamento di Ananke dalla release 6.
Verificati anche 18 rendering QML e dodici transizioni di tema.

Release 7 installata, `rpm -V ananke-linux` passato. L’utente ha
selezionato Performance e poi Balanced dalla GUI installata. Il monitor
ha confermato performance e poi balanced sia da TuneD sia dal driver Lenovo.

## Release 8 con luminosità del pannello interno

La pagina Display & battery usa il servizio KDE ScreenBrightness per
leggere e modificare l’unico pannello interno. Il cursore invia da 5 a 100%
e mostra la rilettura. La scheda Profile dell’Overview apre System.
In Windows la luminosità dell’Overview e di Keyboard riguarda Spectrum,
mentre Display & battery ha un cursore distinto per lo schermo.
Il controllo Spectrum resta da implementare. Compilazione nativa, sei
test CTest, 22 test Python, 18 rendering QML e dodici transizioni tema passati.

Prova sulla build live: KDE ha riportato 9500/10000 prima del test,
poi 8500/10000 e 10000/10000 mentre l’utente usava il cursore.

Per Spectrum, USB 048D:C195 espone due interfacce HID. L’interfaccia
USB 0 dichiara il Feature report 0x07 (959 byte di payload, 960 con ID),
coerente con l’encoder esistente. L’interfaccia USB 1 espone la usage
page LampArray 0x59. Usare identità USB e descrittore per individuare
l’interfaccia, dato che i numeri hidraw possono cambiare. Nessuna query
o scrittura HID eseguita.

RPM `artifacts/ananke-linux-0.1.0-8.fc45.x86_64.rpm` compilato con
sei test CTest superati e digest verificati. L’anteprima DNF propone
il solo aggiornamento dalla release 7. Installazione ancora da eseguire.

## Release 9 con letture Spectrum

Release 8 installata e verificata con `rpm -V` sulla macchina Fedora.
La release 9 interroga la tastiera per compatibilità, slot attivo e
luminosità. Seleziona USB 048D:C195 e il descrittore del report 7, poi
ricontrolla il dispositivo aperto. L’interfaccia esposta al desktop è
`ReadState`; il servizio di carica mantiene la propria unità. In Overview
e Keyboard si vedono lo slot 1–6 e la luminosità 0–9 quando disponibili.
La scheda Lighting dell’Overview apre Keyboard. Il test CTest del servizio
verifica la firma D-Bus su bus privato. Restano da convalidare le letture
sul Legion e l’avvio del servizio dal pacchetto installato.

RPM locale 0.1.0-9.fc45 compilato. Passati sette test CTest, 22 test
Python, 18 rendering demo e 18 con Spectrum indisponibile, e dodici
transizioni del tema. Verificati unità systemd, digest e anteprima DNF
dell’aggiornamento dalla release 8. Demo avviata. Prima del collaudo,
il nodo HID sul Legion è accessibile solo a root.

Sul Legion la CLI locale corretta ha riportato `Spectrum slot 1/6, brightness 9/9`.
La prova successiva verifica attivazione D-Bus e aggiornamento dello slot
dalla GUI installata dopo Fn+Spazio.
RPM release 10 compilato con tutti e sette i test CTest. Digest
verificati e anteprima DNF dalla release 9 riuscita.
Release 10 installata e verificata con `rpm -V`. La chiamata D-Bus
dall’utente normale ha confermato slot 1 e luminosità 9.
L’utente ha confermato l’aggiornamento in Keyboard. Il monitor D-Bus
ha registrato gli slot 1 → 2 → 3 → 4 → 5 → 6 → 1, sempre a 9/9.


## Ultimo blocco chiuso: parità grafica dei controlli — 15 novembre 2026

Interruttori, cursori, barre ondulate, indicatore batteria, righe raggruppate,
spunte di selezione e menu a tendina riportati allo stile Windows. Dettaglio in
docs/STATUS.md. L'utente ha approvato l'aspetto; corrette anche le descrizioni
tagliate nelle righe da 56 px (testo centrato sull'altezza della riga).
RPM `artifacts/ananke-linux-0.1.0-25.fc45.x86_64.rpm` costruito con %check
(nove CTest), digest OK, SHA256 adiacente. Anteprima DNF: solo aggiornamento
24 → 25. Release 25 installata tramite pkexec con autorizzazione dell'utente;
`rpm -V ananke-linux` passato, servizi hardware e Spectrum attivi, demo
installata aperta su Fans. Prossimi passi grafici in
docs/UI_REFERENCE.md, sezione Controlli condivisi.


## Ultimo blocco chiuso: release 26 — 15 novembre 2026

Frequenze a pulsanti, grafico equalizzatore con curve calcolate dai preset,
valori HDR dell'EDID (1015/508/0,0006 nit verificati sul Legion). Dettaglio
in docs/STATUS.md. Per la grafica restano solo font ed editor curva ventole,
entrambi legati a limiti esterni (licenza font, driver).
Release 26 installata tramite pkexec con autorizzazione dell'utente;
`rpm -V ananke-linux` passato, servizi attivi, CLI installata conferma i
valori HDR del pannello. Demo installata aperta.


## Ultimo blocco chiuso: Spectrum dopo sospensione — 15 novembre 2026

Ciclo s2idle reale superato: stato 1, 9/9 conservato e mostrato dalla GUI
al risveglio, Fn+Spazio funzionante dopo la ripresa. Il servizio rifiuta le
letture concorrenti invece di accodarle (vedi docs/STATUS.md).


## Ultimo blocco chiuso: punto 1 della parità — release 27

Salute dischi, telemetria RTX con regola anti-risveglio, Quiet in full
screen, reset shader cache Mesa, collegamento calibrazione HDR. Dettaglio in
docs/STATUS.md. Prossimi punti concordati: 2) equalizzatore personalizzabile
e attenuazione durante le chiamate; 3) profili di fabbrica Lenovo (serve
consenso all'invio del seriale); 4) modulo kernel per curva ventole, Win
key, overdrive, cTGP/PPAB, modalità grafica. Segnalato all'utente: runtime
D3 della RTX disattivato dal driver.
Release 27 installata e verificata con `rpm -V`.


## Ultimo blocco chiuso: equalizzatore Custom — release 28

Dettaglio in docs/STATUS.md. Prossimo punto: profili di fabbrica. Richiesta
dell'utente: verificare l'esistenza di profili colore, audio ed eventualmente
HDR per questo esemplare e, se esistono, renderli scegliibili con un
selettore. L'invio del seriale a Lenovo richiede consenso esplicito.


## Ultimo blocco chiuso: selettori di fabbrica — release 29

Colore SDR Lenovo, profilo HDR, correzione altoparlanti Lenovo con
attenuazione −12 dB e limitatore. Dettaglio in docs/STATUS.md. Da fare con
l'utente: ascolto della correzione e valutazione visiva dei profili; poi,
se richiesto, cambio automatico della correzione per porta (cuffie).
Release 29 installata tramite pkexec; `rpm -V` passato, servizi attivi,
app normale riavviata sulla 29.


## Ultimo blocco chiuso: audio come Windows — release 30

Correzione altoparlanti a livello di fabbrica con limitatore −1 dBFS,
misurata (dettaglio in docs/STATUS.md). PSREF consultato e coerente.

## PROSSIMO PASSO: profili Nahimic ricostruiti (piano B, non iniziato)

Release 30 installata. Misura Windows fallita (loopback prima di Nahimic).
Ricostruire dai parametri .nsx in ~/.local/share/Ananke Linux/factory/audio:
- Bass boost: Bell 250 Hz, larghezza 0,707 ottave (Q≈2,02, lettura letterale,
  più sicura di uno shelf). Guadagni: Music +6, Gaming +4, Movie +4, Calls +2.
- Treble boost: Hi-shelf, frequenza NON dichiarata (ipotesi 6 kHz, da segnalare).
  Music +4, Gaming +3, Calls +4, Movie off.
- Voice boost: Bell centro 1414 Hz (500–4000 = 3 ottave, Q≈0,40). Movie +3,
  Calls +3, Gaming 0, Music off.
- Compressore (Movie, Calls): 2 bande split 200 Hz, soglia −36, ratio 2
  (Rate 0,5), rilascio 150/50 ms, makeup 12 dB (riferimento −12). Surround,
  upmix, riverbero: proprietari, esclusi.
- Catena EE: convolver (FIR 0 dB) → equalizer#1 (profilo) → multiband_compressor#0
  → equalizer#0 (preset Ananke) → limiter −1 dBFS. Nomi "<preset> + Lenovo <profilo>";
  "Speakers" = solo correzione (attuale "+ Lenovo speakers"). UI: Picker
  Off/Speakers/Music/Movie/Gaming/Calls al posto dell'interruttore.
- Chiavi EE 8.2.8 verificate: equalizer type "Bell"/"Hi-shelf", mode "RLC (BT)";
  multiband: oggetti "band0".."bandN", per n>0 "enable-band","split-frequency";
  per banda "attack-time","attack-threshold","release-time","ratio","knee",
  "makeup","compression-mode":"Downward","compressor-enable"; top-level
  "compressor-mode":"Modern" (enum come etichette stringa).
- Verificare con la misura digitale su null sink (vedi STATUS) prima del rilascio.

Fatto (pezzo autonomo): `src/nahimic_profiles.cpp` genera equalizer#1 e
multiband_compressor#0 per Music/Movie/Gaming/Calls, test `nahimic_profiles`
(13/13 CTest). Non ancora collegato ad AudioControl né alla UI; nessun RPM.
Resta: catena in AudioControl con migrazione, Picker UI, misura su null sink,
RPM 31.
