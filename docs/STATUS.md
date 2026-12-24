# Stato reale — 10 novembre 2026

Versione 0.1.0, anteprima diagnostica pubblica nel branch `linux` di dotwizzy/project-ananke. Nessuna release binaria pubblicata. Nessuna modifica al prodotto, configurazione o repository Ananke Windows.

Prima diagnosi reale ricevuta: [baseline Fedora del 10 novembre](FEDORA-BASELINE-20261110.md). Confermati driver Lenovo nativi, cinque profili nel relativo handler, letture delle ventole e intervalli CPU. NVIDIA ancora su nouveau. Le funzioni di base sembravano funzionare secondo l'utente; sospensione/ripresa non provate. La presenza delle interfacce non costituisce collaudo delle scritture.

| Area | Implementato | Prova ancora necessaria |
|---|---|---|
| Post-install | Fasi base/Steam/NVIDIA, controlli modello/OS, modalità read-only, transazioni interattive | DNF e riavvio su Fedora 45 |
| UI | Nove pagine, temi chiaro/scuro, palette e nomi baseline | Build C++ Qt su Fedora, Wayland, DPI e confronto completo con Windows |
| Telemetria | Lettura DMI non identificativa, profili kernel, hwmon, batteria, stato energetico NVIDIA | Mappatura sensori sul PC |
| Profili Lenovo | Lettura profilo/scelte da platform_profile (lenovo-wmi-gamezone) | Scritture coordinate con TuneD, rilettura, Fn+Q |
| CPU/GPU e ventole | Limiti firmware validati e riletti dal servizio; nessuna guardia termica software (rimossa nella 38, mai collegata) | Servizio, driver e attuatori; nessuna curva applicabile ora |
| Tastiera Spectrum | Parser `.ananke`, encoder query e verifica risposta | Trasporto HID, permessi, letture/scritture e resume |
| Batteria | Carica, stato, stima salute | Conservazione/carica rapida, autonomia, sospensione e ibernazione |
| Display | Stato funzionale esplicito in UI | 60/165 Hz, luminosità, HDR/VRR, ICC, schermi esterni |
| Audio/Radeon | Pagine presenti, funzioni non abilitate | PipeWire, speaker/mic/BT, accelerazione, calibrazione |
| Steam Controller | Installazione pacchetto regole | BT/USB, gyro, trackpad, vibrazione, riconnessione e wake |
| Automazioni | Specifica nel piano | Backend eventi, ripristino e test |
| RPM | Spec e archivio sorgente predisposti | Build e installazione effettive Fedora |

## Evidenze riproducibili

- Kit diagnostico autonomo per Fedora installata/live: 12 test Python passati su fixture (sola lettura, dati identificativi esclusi, GPU sospesa, timeout, report distinti). Prima raccolta reale completata su Fedora installata. Vedere [DIAGNOSTICS.md](DIAGNOSTICS.md).

- Core C++20 compilato con Zig 0.15.2 sul sistema di sviluppo: 51 controlli passati su fixture, inclusi curva piatta rifiutata, sensore perso, intervalli termici, slot/opcode HID errati, parser e probe.
- Script: 10 test Python/Bash passati su fixture, inclusi read-only, rifiuto apply offline, modello/OS errati e `os-release` trattato come dati.
- QML: 18 combinazioni pagina/tema renderizzate con Qt 6.8.3, senza errori runtime; controllo automatico della geometria principale e ispezione visiva. Dati simulati, non letture del Legion.
- Queste prove **non** eseguono le transazioni installazione, il driver Linux o la GUI C++ finale.

## Aggiornamento sul PC Fedora — 10 novembre 2026

Fasi base, NVIDIA e gaming completate dall'utente. Report locale in
`reports/fedora-postinstall-20261110.txt`: kernel 7.3.3-300.fc45, NVIDIA
620.70.06 con modulo Dual MIT/GPL e RTX associata a nvidia; Steam e
steam-devices installati. TuneD e tuned-ppd attivi, nessun concorrente attivo
nel report. L'utente riferisce che una prima prova di sospensione/ripresa
sembra riuscita; numero di cicli, alimentazione e prove dopo carico non documentati.

Compilazione nativa C++/Qt completata su Fedora. CTest passato e 22 test
Python passati. Probe reale salvato in `reports/ananke-probe-fedora.json`.
Corretto il rilevamento energetico NVIDIA: la funzione audio PCI non viene
più presentata come una seconda GPU. Test di regressione con GPU attiva e
audio sospeso superato. Avvio offscreen senza errori QML per 8 secondi
(interrotto dal timeout previsto); avvio nella sessione KDE richiesto ed
eseguito senza errori iniziali. Aspetto visivo ancora da verificare.

## Prossimo passaggio tecnico

Su Fedora 45: compilare e testare il progetto, ottenere il JSON `ananke-cli --probe` e annotare kernel/driver effettivi. Usare questi riscontri per scegliere i backend nativi e implementare controlli privilegiati circoscritti. Le funzionalità Windows restano l'obiettivo; questa anteprima non le considera già portate.

La matrice di accettazione completa è nel piano: prove fisiche, crash/ripristino, alimentatore/batteria, dieci resume, giochi e almeno sette giorni di uso reale. Nessuna garanzia di parità totale o assenza di errori può essere ricavata dalle fixture.

## UI dopo il primo confronto nativo

Sostituita la griglia diagnostica generica con la struttura delle nove pagine
Windows e la Overview di riferimento. Consultati i sorgenti privati via
GitHub; dettagli e differenze residue in `UI_REFERENCE.md`.
Screenshot QA locali in `build/ui-new` (demo) e `build/ui-live` (letture reali).
Le funzioni firmware non sono state abilitate da questo intervento grafico.


Tema globale: integrati modalità chiara/scura e accento della palette KDE.
Portati i ruoli tonali da Theme.cs; 12 transizioni palette e contrasti testati.
Palette reale letta dalla sessione Wayland: scura, accento #3daee9.

## Passaggio chiuso: alimentazione e batteria in sola lettura

Probe esteso con alimentazione esterna (online/offline/unknown), capacità
piena/nominale in Wh e cicli. Una sorgente online prevale sulle altre;
assenza o errore di lettura non vengono interpretati come uso a batteria.
Gli attributi energy_* sono convertiti da microWh; charge_* non sono
presentati come energia. Rapporto capacità rinominato da Salute batteria a
Capacità rispetto al nominale per evitare un giudizio di salute improprio.

Overview e pagina Display & battery mostrano le nuove letture. Riscontro
reale: alimentazione online, 97%, Full, 84.6/80.0 Wh, 13 cicli. Nessuna
scrittura hardware eseguita. Conservazione/carica rapida restano disabilitate.

Verifica: 61/61 controlli core, 22 test Python, dodici transizioni tema,
18 rendering pagina/tema con dati reali e ispezione grafica batteria riusciti.
Fonte unità: https://docs.kernel.org/power/power_supply_class.html.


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

## Risposte brevi Spectrum — release 10

La release 9 si avvia sul Legion. Il dispositivo ha risposto alla query
di compatibilità con cinque byte, `07 D1 01 00 00`. Il report inviato
rimane di 960 byte. La release 10 verifica la lunghezza restituita da
hidraw e la confronta con quella dichiarata nella risposta breve.
I test coprono il frame osservato, i valori di stato brevi, l’opcode
precedente, i valori fuori intervallo e il payload incompleto.

Sul Legion la CLI locale corretta ha riportato `Spectrum slot 1/6, brightness 9/9`.
La prova successiva verifica attivazione D-Bus e aggiornamento dello slot
dalla GUI installata dopo Fn+Spazio.
RPM release 10 compilato con tutti e sette i test CTest. Digest
verificati e anteprima DNF dalla release 9 riuscita.
Release 10 installata e verificata con `rpm -V`. La chiamata D-Bus
dall’utente normale ha confermato slot 1 e luminosità 9.
L’utente ha confermato l’aggiornamento in Keyboard. Il monitor D-Bus
ha registrato gli slot 1 → 2 → 3 → 4 → 5 → 6 → 1, sempre a 9/9.

## Controlli e anteprime Spectrum — release 11

Dai sorgenti Windows della baseline 38838b8 sono stati portati la geometria
dei tasti, 13 effetti nelle miniature, i cicli su hover, le palette e i
selettori di anteprima. Overview ha il cursore 0–9 e Lighting cicla
gli slot. Keyboard seleziona direttamente uno dei sei slot e condivide la
luminosità. Le modifiche passano per il servizio Spectrum, riservate alla
sessione locale attiva, e sono confermate con rilettura. Import/Export,
scrittura degli effetti e tasti di blocco restano da portare.

Release 11 installata tramite DNF e verificata con `rpm -V`.
Il servizio ha confermato slot 1 → 2 → 1 e luminosità 9 → 8 → 9,
ripristinando lo stato iniziale. I sette test CTest, i 22 test Python,
18 rendering e 12 transizioni tema sono passati. Verificati in QML
il commit del cursore e avvio/arresto dell’animazione su hover.

## Effetti e file .ananke — release 12

In Keyboard sono attivi Write to slot, Import ed Export. Il firmware
risponde con un report 0xCC che identifica slot, effetto e zone; i sei
slot locali contengono un singolo effetto e 24 zone ciascuno. La scrittura
preserva le zone dello slot di destinazione e conferma tutti i campi e le
zone in rilettura. Il servizio rifiuta profili multistrato o non
rappresentabili dal formato .ananke v1. L’esportazione usa un salvataggio
atomico.

RPM installato e verificato. Tramite il servizio D-Bus installato:
validato il file esportato con sei profili; provato un effetto statico
blu sullo slot 6 e ripristinato il profilo originale; tutti i sei
profili riletti coincidevano con il punto di partenza. Confermata
anche la reimportazione idempotente dei sei slot e lo slot attivo.
Sette CTest, 22 test Python, 18 rendering e dodici transizioni tema
passati. Il collaudo fisico ha usato D-Bus; i dialoghi file della GUI
non sono stati collaudati con un salvataggio interattivo.

## Integrazione Plasma e controlli input — release 13 e 14

L’icona di Windows è installata nelle sette risoluzioni originali. Su
Plasma, verificati registrazione nel tray, avvio nascosto, riapertura,
chiusura nel tray, istanza unica, pannello rapido, overlay e uscita.
Autostart XDG parte disattivato se l’utente non lo ha impostato. Keep awake
richiede a PowerDevil di mantenere attivi sessione e schermo.

Keyboard e Quick panel controllano anche microfono e touchpad. Il
microfono usa le sorgenti di ingresso PipeWire tramite l’interfaccia Pulse,
escludendo i monitor delle uscite. Il touchpad si abilita e disabilita
tramite KWin quando è individuato un unico dispositivo. Verificate
entrambe le transizioni e ripristinati i due stati iniziali.

Release 14 installata e verificata con rpm -V. Il collaudo integrato su
KWin ha verificato avvio nascosto, pannello rapido dal menu, chiusura
nel tray, riapertura da una seconda invocazione, comparsa e rimozione
dell’overlay, autostart attivato/disattivato e Exit. Autostart, microfono
e touchpad sono tornati ai valori iniziali. Verificata anche l’inibizione
attiva in PowerDevil e il successivo rilascio. Overlay a schermo intero
e hotkey hardware del pannello restano da collaudare o implementare.

## Profili automatici e letture GPU — release 15

System permette di scegliere il profilo per rete e batteria. La regola
parte disattivata, conserva le scelte localmente, rilegge UPower dopo
un breve debounce e passa per il servizio Power Profiles senza prompt
interattivi. Rispetta un profilo trattenuto da altre app. Tra un evento
di alimentazione e il successivo resta possibile cambiare profilo a mano.
Sulla batteria si offrono Quiet, Balanced e Leave it. Su rete si aggiunge
Performance.

Performance seleziona Quiet, Balanced e Performance tramite lo stesso
servizio. Mostra inoltre i valori NVIDIA rilevati dal driver Lenovo:
cTGP 60 W, PPAB 15 W, soglia termica 87 °C (intervallo 75–87 °C).
L’edizione include la scheda Disks e la sospensione delle letture nel tray.

Verificati sette test CTest, inclusa la sequenza UPower simulata
rete → batteria → rete e il rispetto di un profilo trattenuto; 22
test Python e 18 rendering. Sul Legion collegato alla rete la regola
di prova ha applicato Quiet e ripristinato Balanced, verificato da
TuneD e dal driver Lenovo. Impostazioni di prova isolate.

## Frequenza su batteria e rete — release 16

System può selezionare la frequenza minima su batteria e la massima su
rete, alla risoluzione corrente del pannello interno. La regola parte
disattivata e usa la stessa procedura KDE di verifica e ripristino usata
dalla selezione manuale. La decisione automatica verifica di nuovo la
sorgente prima di confermare. Un cambio manuale completato resta valido
fino al prossimo cambio di alimentazione. Una modifica esterna durante
l’anteprima viene rispettata e un’anteprima manuale non viene sostituita.

Sul Legion, eventi UPower simulati su bus privato hanno attivato il
servizio KDE reale: 165 → 60 → 165 Hz a 2560×1600. Lo stato originale
è stato ristabilito e le impostazioni della prova erano temporanee.

## Profili per gioco — release 17

System → Automation → Game profiles permette di aggiungere, aggiornare
o rimuovere una regola per nome dell’eseguibile. L’app cerca soltanto
i processi dell’utente corrente quando le regole sono attive, anche nel
tray. I confronti usano il nome base, senza distinzione maiuscole/minuscole
né suffisso .exe. Se più giochi corrispondono prevale la prima regola
compatibile con l’alimentazione. Performance richiede l’alimentatore.

Alla chiusura viene applicata la regola per l’alimentazione se
configurata, altrimenti si rilegge e ripristina il profilo precedente.
Se nel frattempo il profilo è cambiato a mano, Ananke lo conserva.

Il collaudo del backend con un processo di prova dal nome equivalente
a un eseguibile Windows ha confermato Quiet all’avvio e Balanced alla
chiusura. Su bus privato è stata verificata la conservazione della scelta
manuale. L’editor ha inviato alla UI di test eseguibile e profilo.

## Controlli firmware e HDR — release 18

Performance permette i profili Lenovo Extreme e Custom se offerti dal
driver e con alimentatore. In Custom si possono preparare limite
sostenuto CPU, short boost e soglie CPU/GPU, o preparare i valori di
fabbrica. Apply richiede polkit, confronta i valori attesi e rilegge dopo
la scrittura. Se una parte fallisce, ripristina le modifiche confermate
ancora di propria competenza. cTGP e PPAB rimangono letture perché il
driver sul Legion non offre un intervallo valido per questi campi.

Full speed e Dust clean richiedono Custom, ADP0 attivo e ventole in
Automatic. Usano il massimo RPM esprimibile dalla granularità del
driver per 120 e 30 secondi rispettivamente. Il servizio ripristina
Automatic a scadenza, quando il client si disconnette, o uscendo da
Custom/scollegando l’alimentatore. Curve arbitrarie non sono esposte
dall’interfaccia fan_target.

Colour & sound usa KScreen per HDR sul pannello interno e rilegge il
valore. Prova sul Legion: HDR attivato e SDR ripristinato.

Audio by Harman usa WirePlumber/PipeWire per volume e mute. Equaliser
apre Easy Effects, dove l’utente può configurare elaborazione e preset.
Il port Linux non modifica preset audio in automatico. HDR è un
controllo esplicito e il pannello del Legion è rimasto in SDR.

Sul servizio installato, limite CPU 65 → 64 → 65 W e profilo Balanced
ripristinato. Dust clean ha raggiunto 4300 RPM su entrambe le ventole
e ha restituito entrambe ad Automatic dopo circa 30 secondi. Avvio e
arresto di Full speed verificati. Prova diretta di GPU 87 → 86 → 87 °C ed
Extreme → Balanced. PipeWire ha confermato 35 → 34 → 35%. Otto CTest,
22 test Python, 18 rendering e dodici transizioni del tema passati.

## Profili colore e audio — release 19

Colour & sound usa KScreen per scegliere sRGB, il profilo ricavato
dall'EDID o un ICC/ICM del pannello interno in SDR. L'importazione valida
il profilo, lo conserva nella libreria utente e rilegge da KDE il profilo
applicato. Gli ICC salvati si scelgono direttamente dalla scheda Colour.

Il pannello OLED 2560×1600 a 165 Hz del Legion 83M0 riporta EDO4245
dall'EDID. Il repository [Uzaxe/LenovoLegion5gen10-ColorProfiles](https://github.com/Uzaxe/LenovoLegion5gen10-ColorProfiles/tree/0dda333eb902bc91be542cbb0204ee878458d648)
condivide sette profili X-Rite con ID 4245. Default e Native presentano
curve VCGT, gli altri presentano MHC2. KWin 6.8.2 legge entrambi i tag.
KDE ha confermato sul Legion il caricamento di tutti e sette i profili
SDR. Questo verifica l'applicazione, senza una misurazione colorimetrica
sul singolo pannello. I profili sono nella libreria locale dell'utente,
fuori dall'RPM. Stato finale sRGB, nessun ICC associato e HDR disattivato.

Audio by Harman carica Flat, Music, Gaming e Voice sul solo output
Easy Effects. I tre preset di equalizzazione usano dieci bande e
3 dB di margine. Flat svuota la catena degli effetti di uscita. La
selezione lascia invariato il bypass globale e controlla la lista delle
esclusioni dell'utente prima di scrivere. I quattro preset sono stati
confermati da Easy Effects 8.2.8 con configurazione di prova isolata.

RPM 19 installato e verificato con `rpm -V ananke-linux`. Dalla GUI
installata, il cambio EDID → sRGB è stato confermato in KDE. Le quattro
scelte audio della GUI hanno caricato i rispettivi preset su Easy Effects
con configurazione isolata. Al termine, 35% sul sink PipeWire e SDR con
sRGB e nessun ICC associato. Spectrum risponde sul servizio installato
con slot 1/6 e luminosità 9/9.

## Radeon — release 20

La pagina riprende i tre tab Games, Screen e Advanced del riferimento
Windows. L'intestazione mostra utilizzo, temperatura, clock e VRAM
dell'AMD da sysfs quando disponibili. Il probe evita i contatori della
Radeon quando il dispositivo è sospeso.

Screen legge da KDE lo stato VRR del pannello interno e permette di
scegliere il livello KScreen di modulazione adattiva, da Off a livello 4,
quando il compositor lo espone in SDR. La GUI verifica il livello dopo
ogni modifica. Sul Legion, Off → 1 → Off è stato confermato da KDE.
HDR è rimasto spento e il pannello non espone VRR.

Games genera l'opzione d'avvio per applicare il limite FPS tramite
MangoHud in Steam RPM. Advanced genera l'opzione d'avvio per il filtro
anisotropico RADV su giochi Vulkan renderizzati dalla Radeon. Gli
override globali di Adrenalin rimangono indisponibili. Ananke non scrive
nelle configurazioni Steam. Sul Legion, MangoHud ha limitato glxgears
a 29,946 FPS con limite 30, e vkcube ha confermato il filtro RADV 8×.
Da GUI sono state verificate le opzioni d'avvio generate.

## Apps, grafica ibrida e uscita audio — release 21

Apps elenca le voci XDG di avvio compatibili con la sessione. Permette
di modificare Hidden sulle voci utente, con rilettura del file e
conservazione di commenti, campi e azioni. Apre il modulo Autostart
di KDE per le voci di sistema o condizionali. Una prova dalla GUI con
configurazione isolata ha disattivato e riattivato una voce con ritorno
al file originale.

La scheda RTX mostra runtime power letto da sysfs e i processi
accessibili dell'utente con device handle della GPU. La scansione
avviene nella pagina Apps con finestra visibile, solo se la RTX
risulta attiva. Un handle può restare aperto senza bloccare il runtime
suspend. Il test ha trovato il processo glxgears avviato sulla RTX.

Display & battery legge da SwitcherooControl la GPU predefinita e
la GPU di offload e genera opzioni di avvio copiabili per Steam RPM.
I frammenti generati hanno selezionato Radeon 780M e RTX 5060 sia
in OpenGL (glxinfo) sia in Vulkan Wayland (vkcube). MUX e modalità
firmware restano gestiti da UEFI.

Colour & sound elenca le uscite PipeWire, seleziona quella predefinita
e verifica il risultato tramite WirePlumber. Il test ha fatto
altoparlanti → sink virtuale → altoparlanti, con ripristino del volume
al 35%, del default automatico e rimozione del sink. Jack, Bluetooth
e HDMI fisici non sono stati collaudati in questo passaggio.

RPM 21 installato, digest e `rpm -V ananke-linux` verificati. Passati
otto CTest, 22 test Python e i rendering QML in entrambi i temi.

## Fn Lock — release 22

Keyboard mostra lo stato letto da ideapad-laptop. Il servizio rilegge
lo stato atteso, autorizza la sessione locale attiva e verifica il valore
dopo la scrittura. Sul Legion, GUI → driver 0 → 1 → 0; uno stato atteso
obsoleto è stato rifiutato. Il test D-Bus privato ha verificato il rifiuto
senza un'autorità polkit. RPM installato e `rpm -V` passato.

## Recupero Spectrum — release 23

Il client ascolta `PrepareForSleep` di logind. Prima della sospensione
invalida slot e luminosità e scarta le operazioni ancora in coda.
Le risposte delle richieste in corso prima della sospensione vengono
ignorate. Alla ripresa la GUI esegue fino a sei tentativi ravvicinati di
sola lettura quando Overview, Keyboard o il pannello rapido sono visibili.
Il servizio apre nuovamente hidraw a ogni interrogazione.

I test su bus privato coprono la risposta vecchia, la scrittura accodata,
il primo tentativo fallito, la lettura recuperata e la finestra nascosta.
Il ciclo fisico di sospensione e ripresa va ancora collaudato sul Legion.
La build Fedora non espone un controllo per il tasto Windows nel driver
`lenovo_wmi_gamezone`; il relativo controllo della GUI è indisponibile.
RPM 23 installato e verificato. Sul Legion la GUI ha confermato
slot 1 → 2 → 1 e luminosità 9/9.

## Telemetria ventole e potenza — release 24

Fans mostra lo storico in memoria degli ultimi due minuti di RPM
e temperature CPU, Radeon e RTX quando il kernel fornisce le letture.
Il grafico distingue dati mancanti e interruzioni di campionamento.
Il riquadro Right now mostra il target delle due ventole e indica
Automatic quando il driver riporta zero. L'editing delle curve
firmware rimane indisponibile: il driver espone un target per ventola,
non la tabella della curva.

Overview mostra i limiti Lenovo riportati dal driver e, su una riga
separata, la potenza misurata del SoC AMD (include la CPU), della
batteria e della RTX quando disponibile. Il dato batteria è quello
di power_supply, non un valore di consumo alla presa. Non si usa NVML
per ottenere una lettura mancante della RTX. La demo Fans si apre
con `--demo --fans`.

L'overlay usa il layer Overlay di Wayland su Plasma. Il collaudo sul
Legion lo ha mostrato sopra glxgears a schermo intero in XWayland.
Nel log Wayland sono stati confermati layer Overlay, interazione
tastiera disabilitata e regione di input vuota.
RPM 24 installato e verificato. Passati nove CTest, 22 test Python
e 24 rendering QML per ciascuna delle due dimensioni collaudate.

## Parità grafica dei controlli condivisi — build locale, 15 novembre 2026

Confronto pagina per pagina con `docs/references/windows-release` e porting
dei controlli disegnati in `Pixel.cs` (baseline Windows in sola lettura):

- Interruttori: `SwitchMark` riprende `ListRow.DrawSwitch`, 52×32, traccia
  delineata con pallino da 16 px quando spento, traccia piena con pallino da
  24 px e spunta quando acceso. Stato sconosciuto disegnato attenuato.
  Sostituisce i glifi ✓/○/— in tutte le `ToggleRow`.
- Cursori: `ETrack`/`ESlider` riprendono `ESlider`, con parte attiva, spazio,
  maniglia verticale 4×40 e parte inattiva. Usati da Performance, Radeon,
  luminosità schermo e volume.
- Fans: `WavyBar` nel riquadro Right now, scala 4600 rpm come `MainWindow.cs`;
  corretto il ritaglio della seconda riga.
- Display & battery: `BatteryGauge` accanto alla percentuale, rosso sotto il
  15% a batteria, fulmine solo con stato `Charging`. Steam GPU options spostato
  accanto al titolo: copriva la riga Offload GPU.
- Righe raggruppate come `ListRow`: angoli 24/4 secondo la posizione nella
  colonna; righe `Raised` su Radeon e Apps come in Windows.
- Spunta sulle scelte selezionate dove Windows la mostra; menu a tendina
  `Picker` nei colori del tema al posto del riquadro chiaro dello stile Basic.
- Voce About this machine con icona circolare; Overview mostra la potenza
  misurata a destra della riga Power draw.

Ruoli `track`, `outline` e `outlineVariant` aggiunti a `qml/Theme.js` con i toni
di `Theme.cs`. Verifiche: nove CTest, 22 test Python, dodici transizioni tema e
24 rendering demo e live a 1280×800 e 1024×640 senza errori QML. Demo della
build locale aperta su Fans. Nessuna scrittura hardware coinvolta.
RPM 0.1.0-25 costruito con %check, digest verificati, anteprima DNF
dell'aggiornamento dalla release 24 riuscita. Log in build/rpm-ui-parity/build.log.
Release 25 installata, `rpm -V ananke-linux` passato, binari posseduti dall'RPM 25,
servizi hardware e Spectrum attivi. Demo installata aperta su Fans.

## Frequenza, equalizzatore e valori HDR — release 26

- Display & battery: le frequenze del pannello (da 2 a 4) sono scelte a
  pulsante come in Windows, con spunta sulla frequenza attiva. Ogni scelta
  usa la stessa anteprima a 15 secondi con conferma. Oltre quattro frequenze
  resta il menu.
- Colour & sound: grafico dell'equalizzatore in sola lettura sul modello di
  `EqualiserView` (scala ±12 dB, colonne di banda di Windows). Le curve dei
  preset Ananke sono calcolate in `src/equaliser.cpp` con il filtro peaking
  RBJ a 48 kHz usato da Windows; Easy Effects usa un filtro Bell proprio,
  quindi il grafico mostra la forma del preset, non una misura dell'uscita.
  I preset sono definiti solo in `equaliser.hpp`. Picchi calcolati: Music
  2,37 dB, Gaming 2,33 dB, Voice 2,35 dB, entro i −3 dB di guadagno in
  ingresso; il test `equaliser` lo verifica. Righe Headroom, Mute ed Easy
  Effects raggruppate come in Windows.
- HDR: il probe legge i metadati HDR statici CTA-861.3 dall'EDID dell'unico
  pannello eDP collegato, con verifica di intestazione, checksum e limiti dei
  blocchi. Riscontro reale su card1-eDP-1: 1015 nit di picco, 508 a schermo
  intero, 0,0006 di nero, PQ, uguali ai valori mostrati da Windows. La UI li
  presenta come valori dichiarati dal pannello, non misurati.
- Radeon Screen: righe VRR e Refresh rate sollevate come le altre.

Verifiche: dieci CTest (101 controlli core, nuovo test equaliser), 22 test
Python, dodici transizioni tema, 24 rendering demo e live a 1280×800 e
1024×640, anteprima con il JSON KDE reale.
RPM 26 costruito con %check, digest OK, installato con DNF; `rpm -V` passato,
servizi hardware e Spectrum attivi, CLI installata: 1015/508/0,0006 nit, PQ.

## Spectrum dopo sospensione reale — release 26, 15 novembre 2026

Ciclo fisico s2idle sul Legion con l'app normale aperta su Keyboard/Overview:
sospensione 17:24:16, ripresa 17:25:23 (67 s). Monitor in sola lettura sul
servizio D-Bus ogni 3 s. Prima: slot 1, luminosità 9/9 confermati. Dopo la
ripresa il servizio ha risposto subito con lo stesso stato, senza errori né
riavvii dell'unità; nessuna disconnessione USB di 048D:C195 nel journal.
L'utente ha visto slot 1 e 9/9 nella GUI subito dopo il risveglio. Fn+Spazio
dopo la ripresa: servizio 1 → 2 alle 17:26:34, ritorno a 1 dalla GUI alle
17:26:44; illuminazione e GUI aggiornate secondo l'utente.

Osservazione: una lettura del monitor, in contemporanea con quella della
GUI all'apertura di Keyboard, ha ricevuto "A Spectrum operation is already
in progress". Il servizio rifiuta le richieste concorrenti invece di metterle
in coda; la GUI non ne è stata colpita, ma un secondo client lo vedrebbe.
Resta da ripetere su batteria e con sospensioni più lunghe (piano: dieci cicli).

## Salute dischi, RTX, Quiet in full screen, shader cache — release 27

Nuovo oggetto `SystemHealth` (src/system_health.cpp) con regole pure e
testate in `src/health_rules.cpp` (test `health`).

- Disks: UDisks2 senza privilegi per ogni disco non rimovibile. Avvisi
  critici, riserva sotto soglia, errori di supporto o usura al 100% danno
  "Check"; senza dati SMART "Unknown". I seriali (presenti nel percorso
  D-Bus) non arrivano alla UI. Riscontro reale: due SK hynix, Healthy, 1%
  di usura, 26 e 29 °C.
- RTX su Display & battery: temperatura, carico, clock e potenza da
  nvidia-smi solo se la scheda è attiva e non può essere trattenuta dalla
  lettura: runtime D3 disattivato, oppure un altro processo la tiene aperta.
  Con D3 attivo e nessun utilizzatore resta "Awake, not read so it can
  sleep"; se sospesa non viene toccata. Riscontro: 47 °C, 0%, 180 MHz, 5,1 W.
- Osservazione: il driver NVIDIA riporta "Runtime D3 status: Disabled by
  default" con NVreg_DynamicPowerManagement=3: la RTX resta alimentata
  anche senza utilizzatori. Da valutare a parte (consumo a batteria);
  nessuna modifica di sistema eseguita.
- Quiet in full screen: legge e scrive `DoNotDisturb/WhenFullscreen` di
  plasmanotifyrc con kreadconfig6/kwriteconfig6 --notify e rilettura.
  Riguarda le notifiche di KDE; gli OSD (Caps Lock ecc.) non sono coperti.
  Scrittura provata su una configurazione finta via XDG_CONFIG_HOME.
- Shader cache (Radeon → Games): dimensione e reset delle cache Mesa
  (mesa_shader_cache, _db, _sf, radv_builtin_shaders) sotto
  MESA_SHADER_CACHE_DIR e XDG_CACHE_HOME o ~/.cache, solo cartelle reali
  dell'utente, senza seguire link. Conferma prima del reset. Provato su un
  albero finto con link interni ed esterni: bersagli esterni intatti.
  La cache reale (5,8 MB) non è stata cancellata.
- HDR: "Calibrate in KDE" apre le impostazioni schermo di KDE, dove si
  trova la calibrazione HDR; attivo solo con HDR acceso.

Verifiche: 11 CTest, 22 test Python, dodici transizioni tema, 24 rendering
demo e live a due dimensioni, prova live in sola lettura di SystemHealth.
RPM 27 costruito con %check (11 CTest), digest OK, installato con DNF tramite
pkexec; `rpm -V` passato, servizi attivi, app normale riavviata sulla 27.

## Equalizzatore personalizzabile — release 28

Colour & sound offre Flat, Music, Gaming, Voice e Custom. Con Custom attivo
il grafico è modificabile: si trascina una banda tra −12 e +12 dB a passi di
1 dB, la curva segue durante il trascinamento e al rilascio Ananke scrive e
carica "Ananke Custom" in Easy Effects. Il guadagno in ingresso è il picco
della curva arrotondato per eccesso al mezzo dB (`eqHeadroom`), come in
Ananke Windows. I guadagni sono salvati nelle impostazioni di Ananke.

Il file "Ananke Custom.json" viene sostituito solo se coincide ancora con
l'ultimo contenuto scritto da Ananke (SHA-256 salvato); un file modificato o
creato da altri viene lasciato intatto con un messaggio (`src/preset_store.cpp`,
coperto dal test `equaliser` su cartelle temporanee).

Attenuazione durante le chiamate: su questo sistema non avviene (nessun nodo
di ruolo WirePlumber). L'utente ha giudicato la funzione inutile: non è stata
aggiunta alla UI.

Verifiche: 11 CTest, 22 test Python, dodici transizioni tema, rendering demo e
live, anche con il preset Custom. Caricamento reale in Easy Effects da provare
dall'app installata.

## Profili di fabbrica: ricognizione — 15 novembre 2026

Release 28 installata (`rpm -V` passato). Con consenso dell'utente:

- Colore: richiesta a supportapi.lenovo.com con "1S" + 83M0 + seriale (letto
  con pkexec, mai stampato). Lo zip di questo esemplare contiene sette ICC v4
  per il pannello EDO 4245: sRGB, Display P3, DCI-P3, Adobe RGB e Rec. 709
  con tag MHC2; Native e Default con vcgt; report ΔE2000 medi 0,18 (sRGB),
  0,18 (P3), 0,23 (DCI-P3), 0,27 (Adobe RGB), 0,33 (Rec. 709), 0,43
  (Native), 0,41 (Default). Identici byte per byte alla copia scaricata da
  Ananke Windows. KWin 6.8 gestisce MHC2 e vcgt e ha un profilo ICC
  separato per HDR (`hdrIccProfile` in kscreen-doctor).
- HDR: Lenovo non fornisce profili HDR; PanelInfo.xml dichiara HDR, gamut
  DCI-P3, gamma 2.2. Ananke Windows aveva provato un "Ananke HDR EDO4245.icm"
  senza effetti visibili.
- Audio: partizione Windows montata in sola lettura e poi smontata. Il codec
  ALC257 (SUBSYS 17AA3DFA) usa NH3ProductSettings1.cab del pacchetto
  avolutenh3ext; `Devices/17AA3DFA_InternalSpeakers.nsx` ("Lenovo /
  Legion5-15AHP10 / v02") contiene un FIR di 2048 coefficienti a 48 kHz,
  uguale sui due canali: −10,6 dB a 50 Hz, +2,4…+6,2 dB a 150–500 Hz,
  +11,5 dB a 4 kHz, +7…+8 dB a 8–12 kHz; limitatore master e attenuatore
  multibanda attivi. I profili Nahimic Music/Gaming/Movie/Communication
  usano bass/treble/voice boost e compressore; surround virtuale e upmix
  sono proprietari A-Volute.

File Lenovo conservati solo in `~/.local/share/Ananke Linux/factory/`
(permessi utente), non nel repository. Ananke Windows risulta installato.

## Selettori di fabbrica: colore, HDR, altoparlanti — release 29

Requisito dell'utente: tutto in sicurezza, anche per l'hardware.

- Colour: badge "Factory calibrated" e scelte sRGB, Display P3, DCI-P3,
  Adobe RGB, Rec. 709, Native, Default con ΔE medio dai report Lenovo, più
  Off (sRGB di KDE). I file sono letti da `~/.local/share/Ananke Linux/
  factory/colour` e applicati con il percorso ICC esistente: validazione,
  copia con hash, kscreen-doctor, rilettura, ripristino se KDE non conferma.
  KWin 6.8 applica MHC2 e vcgt.
- HDR: selettore "HDR profile" (EDID del pannello o un profilo Lenovo) con
  `hdrIccProfile`/`hdrColorProfileSource`; rilettura da
  `~/.config/kwinoutputconfig.json`, attesa breve della scrittura di KWin,
  ripristino se non confermato. Usato da KDE solo con HDR acceso.
- Prova dal vivo: HDR EDID → Native → EDID e SDR sRGB KDE → sRGB Lenovo →
  sRGB KDE, tutte confermate; stato finale identico a quello iniziale.
- Altoparlanti: `src/speaker_tuning.cpp` legge `<SUBSYS>_InternalSpeakers.nsx`
  solo per l'unico codec Realtek presente (17AA3DFA sul Legion), con filtro
  dichiarato attivo, base64 valido, 64–65536 coefficienti finiti, ampiezza
  ≤16 e picco ≤18 dB; scrive un WAV float stereo 48 kHz identico ai
  coefficienti Lenovo. Preset "… + Lenovo speakers": Convolver con autogain
  spento e ingresso −12 dB (picco del filtro +11,5 dB arrotondato per
  eccesso), equalizzatore Ananke, Limiter a −1 dBFS senza gain-boost. Il
  livello non supera mai quello senza correzione. Kernel e preset vengono
  sostituiti solo se coincidono con quanto scritto da Ananke.
- Prova dal vivo: Easy Effects ha confermato "Ananke Flat + Lenovo
  speakers"; con 3 s di silenzio digitale i nodi ee_soe_convolver e
  ee_soe_limiter erano attivi. Easy Effects chiuso al termine, uscita di
  default di nuovo sull'hardware. Ascolto reale da fare con l'utente.
- Limite: la correzione è pensata per gli altoparlanti interni; con cuffie
  va spenta (nessun cambio automatico per porta).

Verifiche: 12 CTest (nuovo `speaker_tuning`), 22 test Python, dodici
transizioni tema, rendering demo e live a due dimensioni.

## Misura digitale della correzione altoparlanti — release 29

Misura senza suono negli altoparlanti: uscita virtuale temporanea
(module-null-sink) come predefinita, registrazione del suo monitor a 48 kHz
float. A: senza Easy Effects (stato attuale). B: Easy Effects con "Ananke
Flat + Lenovo speakers", uscita verificata sull'uscita virtuale. Al termine
uscita predefinita, Easy Effects e moduli ripristinati.

- Toni a −20 dBFS da 50 Hz a 16 kHz: A = 0,00 dB ovunque; B = curva FIR
  Lenovo − 12 dB con scarto massimo 0,00 dB (es. 50 Hz −22,56, 400 Hz −5,79,
  1 kHz −12,09, 4 kHz −0,50, 10 kHz −3,65 dB). Nessuna frequenza supera il
  livello senza correzione.
- 4 kHz a piena scala: picco A 0,00 dBFS, B −1,00 dBFS (limitatore).
- Rumore bianco a piena scala: picco A 0,00, B −1,00 dBFS; RMS A −4,74,
  B −10,66 dBFS.

## Confronto con il PSREF Lenovo Legion 5 15AHP10

Fonte: https://psref.lenovo.com/syspool/Sys/PDF/Legion/Legion_5_15AHP10/Legion_5_15AHP10_Spec.pdf
(consultato il 15 novembre 2026, testo estratto con pdftotext).

- Display OLED 15,1" WQXGA 2560×1600, 165 Hz, 100% DCI-P3, 1000 nit di picco
  HDR / 500 nit SDR tipici, DisplayHDR True Black 600, Dolby Vision, X-Rite
  factory color calibration. Coerente con EDID (1015/508 nit), PanelInfo.xml
  (DCI-P3, HDR) e i profili X-Rite scaricati. Il PSREF indica VRR solo per
  il modello IPS: coerente con KDE che riporta VRR non disponibile.
- Audio: "Realtek ALC3287 codec" (Linux lo vede come ALC257), "Stereo
  speakers, 2W x2, audio by HARMAN, optimized with Nahimic Audio". Coerente
  con il file di taratura Nahimic per questo modello.
- Il PSREF non documenta i parametri della taratura né l'uso dei profili
  su Linux.

## Correzione altoparlanti a livello di fabbrica — release 30

Richiesta dell'utente: audio come su Windows. Nahimic applica il filtro
senza attenuazione (guadagno master 0 dB) con limitatore: Ananke ora fa lo
stesso, Convolver a 0 dB e Limiter a −1 dBFS senza gain-boost. L'attenuatore
multibanda di Nahimic non è riprodotto: il file non indica le frequenze delle
sue 18 soglie. I preset "+ Lenovo speakers" della release 29 (−12 dB) sono
riconosciuti come scritti da Ananke e aggiornati; un file diverso resta
intatto (`storeManagedPreset`, coperto dal test `equaliser`).

Misura digitale su uscita virtuale (nessun suono), aggiornamento eseguito
con AudioControl: toni a −20 dBFS = curva Lenovo con scarto 0,00 dB (+11,50
dB a 4 kHz, +6,21 a 400 Hz, −10,56 a 50 Hz). A piena scala nessun campione
sopra −1 dBFS; RMS tono 4 kHz −5,10 dBFS (senza correzione −3,01), rumore
−9,73 dBFS (senza correzione −4,74). Uscita, Easy Effects e moduli
ripristinati al termine.

## Misura di Nahimic su Windows — preparazione

Su richiesta dell'utente (eccezione esplicita al vincolo "nessun eseguibile
Windows"): `tools/windows/nahimic-measure.ps1` e `misura-nahimic.cmd`,
copiati in `Desktop\Ananke misura Nahimic` (hiberfil.sys con
firma WAKE, montaggio ntfs-3g, impronte verificate, smontato). Lo script
compila il codice di misura prima di cambiare qualcosa, salva profilo
Nahimic (registro), volume e muto, misura in loopback WASAPI solo se il
loopback registra anche da muto (controllo del muto prima di ogni
riproduzione), altrimenti chiede di procedere all'8%; ripristina tutto in
`finally`. Per ogni profilo (Music, Movie, Gaming, Calls): toni a terzi
d'ottava a −30 dBFS, scalini di livello −40…0 dBFS su 8 frequenze, salto
di livello a 1 kHz, sweep sinistro e destro. Risultati in
C:\Users\Public\AnankeMeasure. Su questo modello l'INF Lenovo sposta l'EFX
di Nahimic nella catena MFX, quindi il loopback dovrebbe includerlo: il
+11,5 dB a 4 kHz del filtro noto fa da verifica.

## Misura di Nahimic su Windows — risultato

Eseguita dall'utente il 15 novembre 2026 (18:33–18:37). Il loopback registra
anche da muto e non dipende dal volume (check 1 kHz −20 dBFS: −19,97 dBFS al
100% e al 50%), quindi misura tutta silenziosa a un solo volume. Stato
ripristinato: profilo Gaming, volume 50%, muto disattivato (log.txt).

Esito: le registrazioni dei profili Music, Movie, Gaming, Calls sono
identiche al segnale (risposta 0,0 dB a ogni terzo d'ottava, nessuna
compressione oltre −0,13 dB vicino a 0 dBFS, nessuna diafonia). Manca anche
il filtro altoparlanti noto (+11,5 dB a 4 kHz): il loopback WASAPI su
questo sistema registra prima dell'elaborazione di Nahimic, oppure Nahimic
non elabora con l'endpoint muto. Il metodo silenzioso non misura Nahimic.
Seconda prova (18:48): volume 8% senza muto, profilo Music, toni a −30 dBFS:
guadagni −0,01 dB a 1 kHz, 4 kHz, 400 Hz e 10 kHz, indipendenti dal volume.
Il loopback WASAPI su questa macchina registra prima di Nahimic in ogni
caso. Stato ripristinato (profilo Gaming, volume 50%, muto disattivato).
Si procede con la ricostruzione dai parametri dichiarati nei file .nsx.

## Profili Nahimic ricostruiti — release 31

Interruttore "Lenovo speaker correction" sostituito dal selettore "Lenovo
speaker tuning": Off / Speakers (solo filtro di fabbrica) / Music / Movie /
Gaming / Calls. Catena Easy Effects: convolver (FIR Lenovo, 0 dB) →
equalizer#1 (profilo) → multiband_compressor#0 (Movie, Calls) → equalizer#0
(preset Ananke) → limiter −1 dBFS. Nomi "<preset> + Lenovo <profilo>"; i
preset "+ Lenovo speakers" delle release 29–30 restano validi e migrano come
prima. Costruzione del preset spostata in `src/effects_chain.cpp`, testata.

Misura digitale (uscita virtuale, altoparlanti mutati, tutto ripristinato),
toni a −20 dBFS su preset Flat:
- Speakers − senza EE = FIR Lenovo, scarto 0,00 dB a tutte le frequenze.
- Music/Gaming − Speakers: 250 Hz +6,00/+4,00 dB, 6 kHz +2,00/+1,50 dB
  (metà dello shelf), 16 kHz +4,06/+3,05. Fuori centro le campane di Easy
  Effects sono un po' più larghe del calcolo RBJ (es. 200 Hz +3,93 contro
  +3,27): scarto massimo 0,7 dB.
- Movie/Calls: il compressore lavora come impostato (soglia −36, ratio 2,
  makeup 12): segnali bassi alzati fino a ~+10 dB, segnali forti abbassati
  (4 kHz a −8,5 dBFS: −1,3 dB). Il makeup 12 dB è derivato (riferimento −12),
  non dichiarato: da valutare all'ascolto.
- Picco a piena scala (4 kHz e rumore bianco), tutti i profili e Music +
  Movie/Calls: −1,00 dBFS. RMS rumore a piena scala: senza EE −4,80,
  profili da −9,99 a −9,34 dBFS (sempre sotto il livello senza correzione).

## Profili Nahimic: cosa è documentato e cosa no (verifica 15 nov 2026)

Fonti lette: `NH3ProductSettings0/1.cab` (pacchetto avolutenh3ext, partizione
Windows in sola lettura), `Global.nsx`, `Metadata.nsx`, i quattro profili, il
file dispositivo 17AA3DFA; stringhe di `NahimicAPO4.dll`/`NahimicAPO4API.dll`;
ricerca web (nessuna documentazione pubblica A-Volute/Lenovo dei parametri).

Dichiarato nei file Lenovo (fatti): FIR 2048 tap; bass 250 Hz, 0,707 ottave;
voice 500–4000 Hz; guadagni dei profili; compressore 2 bande
(`kSet_CompressorBandNbr`=2 in Global.nsx), incrocio 200 Hz, soglia −36 dB,
Rate 0,5, rilascio 0,15/0,05 s, ReferenceDB −12; limitatore master attivo
(`Limiter1FreqHz` 300); profilo predefinito Music; APO di destinazione
NahimicAPO4.

Non dichiarato da nessuna parte: `kSet_TrebleBoostFrequencyHz` e
`kSet_TrebleBoostBandWidthOctave` esistono in Nahimic ma nessun file Lenovo
li imposta (valore interno al driver; quindi il treble è con ogni probabilità
una campana, non uno shelf); attacco, PreGain e OutputGain del compressore;
significato esatto di Reference e Rate (il makeup 12 dB della release 31 è
una derivazione di Ananke).

Non riprodotto: `kSet_AttenuatorState`=1, attenuatore spettrale FFT di
Nahimic (`fft_fwd_attenuator_stage`) con soglie per banda −7, −12, −18, −22,
−20, −15, −8 dB e risposta del dispositivo L/R (−17…−32 dB); frequenze
delle bande e algoritmo non dichiarati. Su Windows riduce il livello in
quelle bande; Ananke ha solo il limitatore −1 dBFS sul picco. Il picco non
supera mai quello che Linux invia senza Ananke.

## Profili solo con valori dichiarati — release 32

Decisione dell'utente: solo fatti documentati. Tolti il treble (frequenza
non dichiarata) e il makeup 12 dB (derivato); attacco, ginocchio e soglia
di rilascio lasciati ai valori predefiniti di Easy Effects. Restano: bass
250 Hz 0,707 ottave, voice 500–4000 Hz, compressore 2 bande 200 Hz, −36 dB,
ratio 2 (Rate 0,5), rilascio 150/50 ms, makeup 0.

Misura digitale (stesso metodo, uscita virtuale, altoparlanti mutati):
- Speakers − senza EE = FIR Lenovo, scarto 0,00 dB.
- Music/Gaming: 250 Hz +6,00/+4,00 dB; sopra 3 kHz 0,00 dB (niente treble).
- Movie/Calls: Easy Effects accetta i parametri omessi; il compressore
  abbassa i toni a −20 dBFS di 4–12 dB (es. 4 kHz −11,8 dB, atteso ≈ −12,3
  con ratio 2). Volume percepito più basso: conseguenza del makeup 0.
- Picco a piena scala −1,00 dBFS in tutti i casi; RMS rumore: senza EE
  −4,80, Speakers/Music/Gaming −9,8, Movie/Calls −16,9 dBFS.

## Correzione solo sugli altoparlanti, coda Spectrum, RTX — release 33

Correzione per porta: autoload nativo di Easy Effects 8.2.8 (verificato sul
sorgente v8.2.8: file `<sink>:<descrizione route>.json` in
`~/.local/share/easyeffects/autoload/output`, chiavi device,
device-description, device-profile, preset-name; caricato al cambio di
uscita o di route). Ananke scrive: route "Altoparlanti" → preset con la
taratura Lenovo; le altre route dello stesso sink ("Cuffie analogiche") →
stesso preset senza filtro. Regole non scritte da Ananke non vengono toccate.
Uscite senza regola (Bluetooth, HDMI): Easy Effects non cambia preset, quindi
Ananke, quando legge lo stato, carica il preset senza filtro ("Paused").
Migrazione automatica una sola volta per le impostazioni delle release
29–32. Prova reale senza suono (uscita virtuale, altoparlanti mutati):
virtuale → "Ananke Flat"; uscita predefinita sugli altoparlanti → Easy
Effects carica da solo "Ananke Flat + Lenovo speakers"; ritorno su uscita
senza regola → Ananke rimette "Ananke Flat"; migrazione crea regole e preset.
Limite: le descrizioni delle route sono localizzate; cambiando lingua del
sistema le regole vanno riscritte (basta riselezionare la taratura).

Spectrum: le richieste concorrenti entrano in una coda di 4 ed eseguono una
alla volta; oltre il limite risposta Busy.

RTX 5060 runtime D3: `/proc/driver/nvidia/gpus/…/power` riporta "Disabled by
default" con NVreg_DynamicPowerManagement=3 (predefinito). README NVIDIA
620.70.06 §21B/21D: abilitato di default solo su notebook Ampere+ in
configurazioni supportate, requisito ACPI _PR0/_PR3 "supportato dai chipset
Intel Coffeelake"; nessuna piattaforma AMD dichiarata. Il pannello è
sull'iGPU AMD (modalità ibrida), il root port ha risorse D0/D3hot. Forzare
0x02 sarebbe fuori dalle configurazioni documentate: non fatto. Nessun
attributo firmware Lenovo per spegnere la dGPU (solo gpu_nv_* di potenza).
**Conclusione superata:** la piattaforma è supportata; la causa è un bug del
kernel 7.3 con nvidia-open. Vedi "RTX runtime D3: causa reale" più avanti.

Ibernazione: non predisposta per scelta. Solo zram (30,6 GB) come swap,
nessuno swap su disco; richiederebbe file di swap ≥ RAM su btrfs, parametri
di resume e gestione memoria video NVIDIA; dual boot con Windows.

Verifica dopo installazione release 33: `rpm -V` pulito, servizi attivi.
Spectrum, letture concorrenti via D-Bus: 4 simultanee tutte confermate
(slot 1, luminosità 9); 6 simultanee: 4 confermate, 2 rifiutate con
"Too many Spectrum operations are waiting."

## Pagina Radeon come opzioni di avvio — release 34

Richiesta dell'utente: al posto degli interruttori Adrenalin, i comandi Linux
documentati da mettere nelle opzioni di avvio Steam. Interruttori globali
scartati: l'unico modo sarebbe una variabile d'ambiente per tutte le app
(environment.d), che toccherebbe ogni programma Vulkan, KDE compreso.
Ananke non scrive i file di Steam: mostra la riga da copiare.

Fonti: `gamescope --help` (3.16.29 installato: -w/-h/-W/-H, -S fit/fill/
stretch/integer, -F fsr/nearest), manifest `VkLayer_MESA_anti_lag.json`
(ENABLE_LAYER_MESA_ANTI_LAG, Mesa 26.2.6 installato), docs.mesa3d.org/envvars
(MESA_VK_WSI_PRESENT_MODE fifo/relaxed/mailbox/immediate, RADV_TEX_ANISO),
README MangoHud (MANGOHUD_CONFIG, fps_limit, `mangohud %command%`), README e
vkBasalt.conf di vkBasalt (ENABLE_VKBASALT=1, effects = cas/smaa/fxaa;
pacchetto non installato, indicato nel dialogo).

Mappatura: Super Resolution → gamescope FSR 1 al 75%; Anti-Lag → layer Mesa;
Image Sharpening → vkBasalt CAS; Frame rate target → MangoHud; Vertical sync
→ MESA_VK_WSI_PRESENT_MODE; VSR → gamescope al 150%; GPU scaling → gamescope
fit/fill/stretch; Integer scaling → gamescope integer + nearest;
Morphological AA → vkBasalt SMAA; FXAA → vkBasalt; Anisotropic → RADV.
Senza equivalente documentato: Fluid Motion Frames, Chill, Boost, HYPR-RX,
Video Super Resolution, regolazioni colore Adrenalin, override MSAA,
tessellation, surface format optimization, triple buffering OpenGL.

## Regole HDMI/Bluetooth e vkBasalt — release 35

Regole autoload per le altre uscite hardware (device.api alsa o bluez5,
senza porta altoparlanti; sink virtuali esclusi): ogni route → preset Ananke
senza filtro. Scritte quando si applica un preset e, a ogni lettura, per le
uscite presenti in quel momento; poi restano e Easy Effects cambia da solo
alla connessione successiva. Regole altrui non toccate. Prova: profilo HDMI
della scheda 65:00.1 attivato temporaneamente (nessun suono, uscita
predefinita invariata) → regola "…hdmi-stereo:HDMI _ DisplayPort.json" con
"Ananke Flat"; profilo rimesso su off. Bluetooth: nessun dispositivo
associato, coperto dal test sul parser.

vkBasalt 0.3.2.10 installato dai repository Fedora (x86_64 e i686, con
approvazione dell'utente). `/etc/vkBasalt.conf` del pacchetto ha già
effects = cas. Ananke scrive `~/.local/share/Ananke Linux/vkbasalt/
{cas,smaa,fxaa}.conf` (solo effects, toggleKey Home, enableOnLaunch;
file modificati dall'utente mantenuti) e l'opzione di avvio diventa
`ENABLE_VKBASALT=1 VKBASALT_CONFIG_FILE="…" %command%`. Prova con vkcube:
il log di vkBasalt riporta "applying smaa effect" con smaa.conf ed effetti
applicati con cas.conf e fxaa.conf.

## Review completa e consumi — release 36

Review dell'intero branch: build con -Wextra -Wshadow -Wconversion (14 avvisi
minori), 13/13 CTest, 22 test Python, avvio offscreen del binario reale in demo
e su dati live senza errori QML, 158 riferimenti QML→C++ tutti presenti.

Correzioni:
- RTX: con il driver NVIDIA non c'è hwmon, quindi Overview, pannello rapido,
  overlay e grafico Fans mostravano sempre "—". Ora usano nvidia-smi ogni 10 s
  sulle viste aperte, con la stessa regola di SystemHealth (mai su GPU
  sospendibile). Live: 43 °C, 4,8 W.
- Luminosità (pagina 4) e input (pagina 3 e pannello rapido) letti solo lì;
  ReadFanMode solo durante un override.
- PowerProfiles segue PropertiesChanged di tuned-ppd (emesso su
  org.freedesktop.DBus.Properties), fallback 30 s; changed() solo se cambia
  qualcosa. Nuovo test, con controllo negativo.
- Performance: PL1 > PL2 bloccato prima della richiesta polkit.

Misura offscreen sull'Overview, 45 s, CPU inclusi i processi figli:
release 35 0,53 % e 5,2 risvegli/s; release 36 0,82 % e 2,7 risvegli/s
(+0,3 % = nvidia-smi). Nel tray resta solo il fallback dei profili.

Aperto: RTX mai in D3 (runtime_suspended_time 0, circa 6 W a riposo;
causa nella sezione seguente);
tutte le pagine istanziate (circa 256 MB RSS reali); ThermalGuard e
validateCurve non usati; servizi root residenti dopo l'attivazione.

## RTX runtime D3: causa reale — 15 novembre 2026

La RTX 5060 non va mai in D3 (runtime_suspended_time 0, nvidia-smi 6,07 W a
riposo con lo 0 % di carico). La causa non è la piattaforma.

Piattaforma verificata: root port 00:01.1 (\_SB.PCI0.GPP0) con risorsa PG00
in _PR0/_PR2/_PR3; SSDT4 (LENOVO CB-01) contiene il JT _DSM completo
(JT_FUNC_CAPS, JT_FUNC_POWERCONTROL, GC6I/GC6O), NVOP, NBCI, GPS, NVPCF e
_DSD HotPlugSupportInD3 sotto PEGP. power/control è auto su root port e GPU.

Causa: da Linux 7.3 i kthread partono in un root nullfs (commit
32750c77e811). Il kthread nv-probe di nvidia-open apre
/sys/bus/pci/devices/<bdf>/config con filp_open, ottiene ENOENT e il driver
disattiva l'RTD3 senza errori nel log: "Disabled by default" con il valore
predefinito 3, "Not supported" con 2. Segnalato per 620.70.06 su 7.3.4, cioè
questa combinazione; con lo stesso driver su 7.2.x funziona.
NVIDIA/open-gpu-kernel-modules#1507, bug interno NVIDIA 7039712, correzione
proposta nella PR #1512.

Prova eseguita: /etc/modprobe.d/nvidia-rtd3.conf con
`options nvidia NVreg_DynamicPowerManagement=0x02` (il modulo non è
nell'initramfs, nessun dracut). Dopo il riavvio il driver legge 2 e riporta
"Not supported", come previsto dal bug. Il file resta: con il driver
corretto forzerà la modalità fine. Per annullare: rimuoverlo e riavviare.

Decisione dell'utente: aspettare il driver corretto da RPM Fusion, senza
kernel 7.2.11 (installato) né servizio di ricollegamento del driver
all'avvio. All'aggiornamento di akmod-nvidia o kernel-cachyos controllare
"Enabled (fine-grained)" e che runtime_suspended_time cresca; poi provare
sospensione/ripresa e collegamento a caldo su HDMI-A-1 e DP-6, entrambe
cablate alla RTX.

Separato e non dimostrato: all'avvio NVRM registra NV_ERR_INVALID_DATA
(0x25) da PlatformRequestHandler (temperatura e modalità di potenza da
SBIOS), lo stesso visto sul Lenovo LOQ in #1489.

## Pagine caricate su richiesta — release 37

Le nove pagine erano tutte istanziate all'avvio e restavano in memoria
anche nel tray. Ora ognuna è in un Loader attivo solo con la finestra
visibile e la pagina corrente; scheda del grafico Fans e sezione Radeon
sono proprietà della finestra (fansChartMode, radeonSection), quindi
sopravvivono al cambio pagina. Le bozze di Performance e l'effetto tastiera
in preparazione si azzerano uscendo dalla pagina. FirmwareMeter riceve la
pagina Performance come proprietà invece che per id; gui.cpp e
preview_qml.py impostano le schede tramite la finestra.

Misura sul desktop reale (avvio --tray, poi Activate via D-Bus):
memoria propria (RssAnon) 47 → 36 MB nel tray, 80 → 60 MB a finestra
aperta; totale 197 → 184 e 249 → 227 MB. Circa 150 MB sono librerie
mappate da file (Qt, driver grafico), condivise e non toccate.

Verifica: 13/13 CTest, 22 test Python, avvio offscreen senza errori QML
in otto modalità, 160 riferimenti QML→C++ presenti, preview_qml.py su
tutte le pagine e schede in demo e live con 0 errori.

## Chiusura dei punti aperti della review — release 38

- Servizi root: uscita automatica dopo 2 minuti di inattività (nuovo
  src/idle_exit.hpp). Non escono con pkcheck in corso, override ventole
  attivo o coda Spectrum non vuota; rilasciano il nome prima di terminare.
  I test D-Bus avviano i servizi con ANANKE_IDLE_EXIT_MS=2000 e verificano
  uscita con codice 0 e nome libero.
- Codice morto rimosso dal core: enum Profile e codici wire Windows
  (1/2/3/224/255), Limit, validateCurve, ThermalGuard, con i loro test.
  Nessun utilizzo nel prodotto; recuperabili dalla storia git (commit
  bbcc3bd e precedenti).
- Build senza avvisi con -Wall -Wextra -Wpedantic -Wshadow -Wconversion:
  cast espliciti nell'encoder Spectrum (valori già limitati dal controllo
  sui 255 byte), in luminosità, dischi e probe; rinominate due variabili
  che ne nascondevano altre (EDID in probe.cpp, variante preset in
  audio_control.cpp). Probe live identico prima e dopo (42 letture).
- CMakeLists: rimossa una find_program duplicata.

Resta aperto solo il runtime D3 della RTX, in attesa del driver corretto.

## Seconda review completa del branch — release 39

Controlli in più rispetto alla prima: build e 13 test sotto AddressSanitizer
e UndefinedBehaviorSanitizer (libasan/libubsan installati per questo), GUI
sanitizzata su tutte le pagine e schede in live e demo, e in sessione reale
con apertura, chiusura nel tray e riapertura; nessun errore. Letti per
intero equaliser, preset_store, effects_chain, speaker_tuning,
nahimic_profiles, ananke-diagnose.py, postinstall.sh e tutti i gestori
d'evento del QML (indici del pannello rapido, tabelle Spectrum, opzioni
Steam, regole giochi). Journal dal riavvio: nessun crash.

Trovato e corretto:
- Dopo la prima apertura la GUI restava alla dimensione massima anche nel
  tray: memoria propria 36 MB all'avvio, 75 MB dopo aver visitato le
  pagine, ancora 75 a finestra chiusa. La crescita era memoria anonima del
  contesto grafico (Mesa) e del grafo della scena, che Qt mantiene per
  impostazione. Ora la finestra non conserva contesto e scena da nascosta
  (setPersistentGraphics/SceneGraph false) e, un secondo dopo che finestra,
  pannello rapido e overlay sono tutti nascosti, gui.cpp chiama
  releaseResources, collectGarbage e malloc_trim. Misura reale: 75 → 53 MB
  a finestra chiusa, stabile dopo più aperture; riapertura verificata con
  grabToImage su Performance.
- I servizi root partivano con locale C e Qt registrava un avviso a ogni
  attivazione (più frequenti con l'uscita per inattività): le unità
  impostano ora LANG=C.UTF-8.

Annotato, non cambiato:
- AudioControl calcola cinque volte il picco del filtro Lenovo (2048 tap)
  all'avvio: circa 28 ms, trascurabile.
- postinstall.sh presuppone il kernel Fedora predefinito: con
  kernel-cachyos predefinito la fase NVIDIA si ferma in sicurezza se
  mancano gli header di quel kernel.
- "Failed to register with host portal" all'avvio da autostart: avviso
  noto di Qt quando KDE ha già associato l'app ID; innocuo.
- RTX runtime D3: invariato, in attesa del driver corretto.

## CachyOS — 24 novembre 2026

Il Legion è passato da Fedora 45 a CachyOS (KDE Wayland, kernel
7.3.6-1-cachyos, NVIDIA open 620.73.04, BIOS RGCN36WW). Branch `cachyos`,
pacchetto `ananke-linux 0.1.0-40` da `packaging/arch/PKGBUILD`.

Cambiato per Arch:
- PKGBUILD locale e hook pacman (daemon-reload, reload di D-Bus,
  try-restart dei servizi in aggiornamento, stop alla rimozione).
- Helper in `/usr/lib/ananke-linux`: il percorso di
  `ananke-display-preview` arriva da `CMAKE_INSTALL_LIBEXECDIR` invece di
  `../libexec` fisso.
- `ananke-diagnose.py` interroga pacman quando presente; testi della UI
  senza riferimenti a Fedora.
- Fans e pannello rapido dicono perché Full speed e Dust cleaning sono
  spenti (serve Custom, serve l'alimentatore) invece di restare grigi.

Driver sul kernel CachyOS: lenovo-wmi-gamezone, -other, -capdata,
-events, -hotkey-utilities e ideapad-laptop legati come su Fedora. Il
gestore firmware-attributes si chiama `lenovo-wmi-other-0` (già accettato
dal probe). cTGP e PPAB ancora senza intervallo (min = max = 0). Nessun
controllo nuovo rispetto a Fedora.

Verificato:
- build, 13/13 CTest e 22/22 test Python, anche nel `check()` di makepkg;
  `pacman -Qkk` integro, quattro azioni polkit registrate.
- Spectrum via D-Bus: slot 1 → 2 → 1 a luminosità 9, confermato.
- Dalla GUI con prompt KDE, osservato in sysfs: carica Standard →
  Long_Life → Standard → Fast → Standard; profilo balanced → low-power →
  performance → balanced; Fn Lock 0 → 1 → 0.
- RTX runtime D3 ora funziona: "Enabled (fine-grained)", D3cold,
  runtime_suspended_time in crescita. La correzione del bug descritto nella
  sezione del 15 novembre è nel driver 620.73.04.

Da fare:
- Full speed e Dust cleaning in Custom sul Legion (non ancora provati su
  CachyOS).
- PL1/PL2 letti a 65/85 W in tutti i profili: capire se il driver riporta
  sempre i valori di Custom; serve una misura sotto carico.
- Sospensione/ripresa con Spectrum e RTX in D3 su CachyOS; HDMI-A-1 e DP-6
  a caldo.
- `check_theme.py` e `preview_qml.py` richiedono `pyside6`, non installato.

## CachyOS: HDR, ottimizzazioni e licenza — 24 dicembre 2026

Branch `cachyos-tuning`, pacchetto 0.1.0-42, unito alla versione pubblica
di `linux` (GPL-3.0-or-later).

- HDR: l'interruttore muove anche il gamut ampio, come quello di KDE. Dopo
  lo spegnimento Ananke confronta cursore e `actual_brightness`: se il
  pannello è rimasto al massimo (bug KDE 526345, corretto in KWin 6.8.4)
  sposta il cursore di due punti e lo rimette; se non basta, lo dice. Con
  il cursore sopra il 90% il blocco non si distingue e non viene segnalato.
- Bianco del desktop in HDR: 203, 300 o 400 nit. Altri valori sono
  rifiutati; i limiti di picco del pannello non vengono toccati. La scelta
  sostituisce la riga "Auto HDR", che su Linux non aveva una funzione.
- `scripts/cachyos-tune.sh`: ADIOS, pci-latency, menu Limine e limite degli
  snapshot, ciascuno a richiesta e annullabile. Gli snapshot eliminati non
  si recuperano.
- README e CREDITS nuovi, disclaimer, licenza allineata nel PKGBUILD.

Verificato:
- HdrControl con un kscreen-doctor finto: ritorno normale, blocco risolto
  dallo spostamento del cursore, blocco non risolto e segnalato.
- Script CachyOS in una sandbox con comandi finti: applicazione, seconda
  esecuzione, ripristino e rifiuti. Sul Legion solo il controllo in lettura.

Da fare: provare interruttore HDR e bianco del desktop dalla GUI sul
pannello vero; `--apply` e `--restore` dello script sul sistema reale.
L'audio non è cambiato in questa release.

## Installer universale e pacchetti — 24 dicembre 2026

Branch locale `pacchetti-distro`, pacchetto 0.1.0-43.

- `install.sh` riconosce il sistema da os-release o, se il nome è ignoto,
  dal gestore di pacchetti. Elenca cosa manca e chiede prima di agire.
  `--check` non cambia nulla, `--remove` disinstalla.
- Ubuntu, Fedora e Arch ricevono un pacchetto vero, con le dipendenze lette
  dai file del pacchetto stesso (`packaging/debian`, spec, PKGBUILD).
- openSUSE, Void, Alpine, Gentoo e sistemi ignoti: installazione file per
  file con elenco in `/usr/share/ananke-linux/installed-files`. Un file già
  presente e non nell'elenco blocca l'installazione; la rimozione tocca solo
  percorsi di Ananke sotto /usr.
- Fedora Atomic (Bazzite, Silverblue): RPM costruito in un container Fedora
  e aggiunto con rpm-ostree. Verificata solo la costruzione.
- Esclusi: Debian e derivate dirette, NixOS, Guix, SteamOS e gli altri
  sistemi in sola lettura.
- `qml/Main.qml` usava `long` come nome di parametro, che il compilatore QML
  di Qt 6.10 e precedenti rifiuta. `malloc_trim` solo con glibc.
- systemd non è necessario: su Void e Alpine D-Bus avvia i servizi da solo,
  ma senza le restrizioni che systemd applica alle due unità.

Verificato in container, con hardware assente:
- Ubuntu 26.04, Fedora 45, Arch: installer, seconda esecuzione, `--remove`;
  pacchetto in un sistema pulito con le sole dipendenze obbligatorie, demo
  su tre pagine, unità systemd, reinstallazione e rimozione senza residui.
- openSUSE Tumbleweed, Void, Alpine, Gentoo (profilo Plasma): installazione, demo, servizi avviati
  dal bus di sistema, file altrui non sovrascritti, rimozione pulita.
- Test 13/13 CTest e 42/42 Python sul Legion.

Non verificato: comandi hardware su sistemi diversi da CachyOS, sessione
Plasma reale sulle altre distro, installazione su Fedora Atomic.
