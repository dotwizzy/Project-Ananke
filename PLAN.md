# Fedora 45 KDE sul Legion 5 15AHP10 — piano basato su Ananke

Stato: implementazione iniziale diagnostica, 10 novembre 2026; avanzamento verificabile in [docs/STATUS.md](docs/STATUS.md). Nessuna installazione Fedora, modifica del firmware o prova di scrittura hardware eseguita. Modello richiesto dall'utente per il piano: Astra, reasoning Alto.

Consegna confermata: script post-installazione per Fedora 45 KDE ufficiale, nessuna ISO personalizzata. Il progetto e ogni futuro repository GitHub Linux devono restare privati. Nessun remoto Linux creato e nessuna pubblicazione eseguita in questa fase.

Passaggio operativo: Fedora è installata e la prima raccolta reale è stata ricevuta e analizzata in [docs/FEDORA-BASELINE-20261110.md](docs/FEDORA-BASELINE-20261110.md). Prossimo collaudo: pacchetti base/NVIDIA/Steam a fasi e secondo report. Non presumere accesso remoto al PC Linux dalla chat aperta sul telefono.

## 1. Obiettivo e base verificata

Vincolo grafico aggiornato: UI identica alla release Windows, con screenshot persistenti e criteri in [docs/UI_REFERENCE.md](docs/UI_REFERENCE.md). La UI diagnostica attuale è provvisoria e non costituisce il risultato grafico approvato.

Realizzare un sistema Fedora KDE quotidiano che recuperi tutte le funzioni hardware del Legion tecnicamente disponibili su Linux e le funzionalità già implementate in Ananke. Priorità alla stabilità; Steam è la piattaforma di gioco principale, Steam Controller 2026 prevalentemente via Bluetooth. Nessuna dipendenza professionale da Windows o da giochi anti-cheat indicata. Il collaudo copre alimentatore e batteria.

Requisito aggiornato dall'utente: Ananke Linux deve mantenere la grafica, la navigazione e il comportamento delle funzioni comuni di Ananke Windows, ma sviluppo e release restano separati. Questo incarico riguarda esclusivamente Linux/Fedora; Windows è affidato a Claude. La release Windows attualmente installata funziona correttamente e non deve essere modificata: niente interventi su eseguibili, installazione, impostazioni, servizi/task Ananke o sorgenti del repository Windows. Quel repository è un riferimento in sola lettura. Non è richiesta una riscrittura multipiattaforma né una migrazione dell'app Windows.

Scelte confermate: Fedora KDE ufficiale personalizzata, secondo SSD dedicato, Windows mantenuto sul primo SSD durante il collaudo. Nessuna ISO derivata o conversione ad Atomic.

Hardware rilevato in Windows:

| Componente | Riscontro |
|---|---|
| Portatile | Lenovo Legion 5 15AHP10, machine type 83M0 |
| Firmware | RGCN36WW; le misure Ananke si riferiscono a RGCN35WW |
| CPU / grafica | Ryzen 7 260, Radeon 780M, RTX 5060 Laptop |
| RAM / schermo | 32 GB; modalità 2560×1600 a 60 e 165 Hz |
| Rete | MediaTek MT7925 Wi-Fi 7 / Bluetooth; Ethernet Realtek |
| Dischi | Due SK hynix da circa 1 TB; Windows su C:, secondo SSD oggi D: quasi vuoto |
| Avvio | Registro Windows: Secure Boot disattivato, avvio rapido attivo; BitLocker non verificabile con i privilegi disponibili |
| Sospensione | Windows espone S0 Low Power Idle e ibernazione; S3 non disponibile. Gli stati Linux vanno rilevati dal sistema Linux |

Repository di riferimento: https://github.com/dotwizzy/project-ananke-legionlaptop.
La copia locale è `C:/Users/gianl/Documents/anankerepo/project-ananke-legionlaptop`, branch `feat/color-sound`, commit `38838b8c629c714128f49127a6b2b9c3447b821d`, senza modifiche locali rilevate. Il main remoto consultato termina a `416eb9bffee85120c25ddc4cffbe808735f7a205`: includere i tre commit successivi del branch locale.

Fonti Ananke prioritarie: `docs/hardware-83M0.md`, implementazioni in `src`, test e report salvati. Questi ultimi sono prove storiche Windows, non una certificazione Linux. Il README parla di 19 verifiche hardware, mentre `docs/verify-output.txt` registra 14 passate e una saltata: riportare sempre quale prova è stata realmente eseguita. Risolvere eventuali discrepanze tra documenti, codice e firmware con nuove letture e misure.

## 2. Copertura delle funzioni

Creare una matrice con una riga per ogni controllo Ananke e per ogni capacità del portatile. Stati: da verificare, funzionante e collaudata, parziale, bloccata da un limite documentato, non presente su questo esemplare. Ogni riga deve contenere backend Linux, evidenza/versioni, prova, risultato ed eventuale funzione equivalente. Una funzione non collaudata resta tale.

| Area | Implementazione prevista |
|---|---|
| Profili Lenovo | Quiet, Balanced, Performance, Extreme e Custom. Preservare la mappatura Ananke 1/2/3/224/255; interrogare il supporto effettivo. Usare prima i driver Lenovo WMI del kernel e `platform_profile`; verificare modalità termica effettiva, eventi Fn+Q e restrizioni a batteria. Non aggirare le esclusioni del driver per Extreme. |
| Limiti CPU/GPU | Recuperare lettura delle capability, intervalli, passi e scelte discrete. Portare limiti sostenuti/boost/temperatura, cTGP e Dynamic Boost solo dove esposti e verificabili. Non interpretare gli zeri dei getter inaffidabili come valori reali. Mantenere separati potenza misurata e limite impostato. |
| Ventole | Una sola curva di dieci livelli, interpretata dal firmware per più sensori, come documentato da Ananke. Recuperare profili stock, curva personalizzata, piena velocità e ciclo temporizzato già presente, con ripristino. Verificare RPM e risposta termica, non solo accettazione del comando. |
| Tastiera Spectrum | Portare il protocollo HID di `SpectrumKeyboard.cs`: dispositivo locale documentato 048D:C195, report da 960 byte, ID 7, sei slot, luminosità 0–9, effetti/velocità/direzioni/colori, gestione delle risposte ritardate e riapertura dopo sospensione. Mantenere compatibilità import/export `.ananke` e preservare zone/effetti non modificati. |
| Zone RGB | Recuperare gli effetti già funzionanti. Completare in una fase successiva la mappa fisica delle 24 zone e l'editing multieffetto: sono incompleti anche in Ananke Windows. Una zona è identificata solo dopo conferma sul dispositivo. |
| Tasti e input | Fn+Q, Fn+R, Fn+Space, Fn Lock, mute microfono/audio, luminosità, modalità aereo, cambio schermo, blocco touchpad/Super e apertura pannello. Preferire eventi e scorciatoie KDE già funzionanti; impedire doppia gestione. |
| Batteria | Conservazione, carica normale/rapida, salute/capacità/cicli e potenza quando esposti. Usare interfacce kernel/UPower, non il driver Windows EnergyDrv. Leggere i limiti del firmware; non inventare una soglia regolabile se esiste solo un interruttore. |
| Grafica ibrida | Desktop AMD, offload NVIDIA per i giochi, runtime power management, modalità iGPU/ibrida/dGPU realmente disponibili. Chiarire quali cambi richiedono logout o riavvio. Telemetria che non riattivi la RTX sospesa. |
| Display | 60/165 Hz, luminosità, HDR, gestione colore, eventuale VRR e overdrive soltanto se realmente disponibili. Verificare pannello e collegamento: il vecchio report Ananke non espone FreeSync via ADLX, quindi non promettere VRR interno sulla sola base dei 165 Hz. Collaudare anche uscite HDMI/USB-C quando sono disponibili schermi e cavi adeguati. |
| Colore di fabbrica | Recuperare i profili originali già scaricati, associandoli al pannello corretto. Ananke usa ICC con tag Microsoft MHC2: verificare l'effettiva applicazione con KWin prima di dichiarare equivalenza. Se serve una conversione, implementarla separatamente con test delle trasformazioni; senza misure strumentali non dichiarare gli stessi valori di accuratezza del report di fabbrica. |
| Audio | PipeWire/WirePlumber, altoparlanti, jack, microfoni, HDMI/DP e Bluetooth. Equalizzatore a dieci bande tramite EasyEffects, esclusivamente sull'uscita scelta, con headroom calcolato sulla risposta combinata. Il tuning Nahimic/Realtek Windows non si presume presente su Linux. Non trasferire guadagni arbitrari né presentare un preset Linux come elaborazione Nahimic ufficiale. |
| Radeon / NVIDIA | Trasformare ogni controllo della pagina Radeon in una voce della matrice. ADLX/ADL e registro Windows non costituiscono backend Linux. Usare funzioni effettive di Mesa, compositor e giochi; distinguere equivalenti come limite FPS/upscaling dai prodotti specifici AFMF, HYPR-RX, RSR, Vari-Bright e Auto HDR. Verificare DLSS, ray tracing, frame generation e video encoding per gioco/API; nessun interruttore fittizio. |
| Automazioni e HUD | Profili per alimentazione e gioco, cambio refresh opzionale, ripristino all'uscita, rispetto delle modifiche manuali, silenzio in fullscreen, impedimento temporaneo della sospensione, autostart e programmi che tengono attiva la RTX. HUD tramite MangoHud e sensori verificati. |
| Resto della macchina | Wi-Fi/Bluetooth simultanei, Ethernet, webcam/e-shutter, touchpad/gesture, tutte le porte USB, USB4/DP/PD secondo hardware collegato, storage/TRIM/SMART, lid switch e firmware update. Includere NPU e funzioni Lenovo AI nell'inventario senza presumere disponibilità del software OEM su Linux. |
| Steam Controller 2026 | Steam stabile, Steam Input e regole dispositivi aggiornate. Collaudare stick, grilletti, tasti posteriori, trackpad, gyro/Grip Sense, aptica, layout desktop/Big Picture, riconnessione, firmware e batteria. Bluetooth è il percorso principale; USB e Puck come percorsi aggiuntivi. Risveglio del PC e funzionamento prima del login richiedono verifiche separate e non seguono automaticamente dal funzionamento in Steam. |

## 3. Architettura e sequenza di sviluppo

### A. Conservare le conoscenze e misurare la base

- Creare in questo repository la matrice funzionale, fixture anonimizzate dei protocolli e inventari Windows/Linux. Registrare commit sorgente, BIOS, kernel, driver e timestamp; escludere seriali, chiavi e identificativi personali dai file versionati.
- Conservare Ananke Windows come riferimento. Usare le misure e i test esistenti per progettare il porting; non lanciare `verify.ps1` o test `-Write` durante la ricognizione.
- Rilevare da Fedora live ID PCI/USB, EDID, kernel/firmware, driver Lenovo caricati, attributi sysfs/hwmon e stati di sospensione. La live non certifica il driver NVIDIA definitivo, HDR gaming o l'autonomia dell'installazione finale.
- Acquisire un riferimento Windows ripetibile: avvio, inattività, consumo a batteria, video locale, sospensione e tre giochi già posseduti, usando risoluzione, luminosità, limite FPS e scena di test uguali. Non installare nuovi benchmark a pagamento.

### B. Base Fedora riproducibile

- Fedora 45 KDE x86_64 ufficiale, ISO verificata, aggiornamenti stabili, SELinux e firewall attivi. Kernel Fedora e firmware distribuiti normalmente; niente repository sperimentali nella configurazione iniziale.
- NVIDIA tramite pacchetti RPM Fusion compatibili con Fedora 45 e moduli kernel aperti per Blackwell; librerie grafiche anche a 32 bit necessarie a Steam. Niente installer `.run` o combinazione di repository NVIDIA concorrenti. Verificare la transazione effettiva e i moduli costruiti prima del riavvio.
- Steam RPM, Proton stabile come default e selezione per gioco solo quando serve. Libreria giochi sul filesystem Linux. Configurare codec e accelerazione video in base alle applicazioni effettivamente installate.
- Usare TuneD/tuned-ppd con PowerDevil, senza aggiungere TLP o auto-cpufreq concorrenti. Ananke gestisce le azioni Lenovo speciali e si coordina con i profili desktop; Custom/Extreme non vengono sovrascritti da un ciclo di polling.
- Installazione sul secondo SSD tramite installer ufficiale con EFI e boot propri. Identificare i due dischi con ID stabili verificati localmente: hanno lo stesso modello e capacità, e il numero Windows non identifica il device Linux.
- Default di progetto, non ancora scelta dell'utente: Btrfs con root/home separati in subvolumi e cifratura LUKS2. La password di sblocco richiede tastiera; niente sblocco TPM automatico nella prima versione. Non formattare finché schema, identità del disco e backup non sono verificati.
- Conservare lo stato Secure Boot attuale nella prima installazione; predisporre la procedura di firma/enrollment qualora venga abilitato. Verificare BitLocker e recupero prima di cambiare impostazioni di avvio. Disattivare avvio rapido Windows prima dell'uso alternato dei due sistemi.
- Prevedere una destinazione backup esterna prima dell'installazione. Snapshot locali e kernel precedente servono al recupero da aggiornamenti, ma non sostituiscono il backup. Mantenere Windows avviabile indipendentemente da Fedora.

### C. Ananke Linux indipendente, con la stessa identità di Ananke Windows

- Applicazione Linux C++20, Qt 6/QML e Qt Quick Controls, build CMake. Usare grafica, palette, impaginazione, animazioni, icone e schermate Ananke esistenti come riferimento; nessun ridisegno arbitrario durante il porting. Accento, tema chiaro/scuro, scala e integrazione desktop seguono il sistema mantenendo l'identità visiva Ananke. Nessuna imposizione di framework o architettura all'edizione Windows.
- Sviluppare sorgenti, build, test e pacchetti Linux in questo repository, separati da quello Windows. Registrare il commit Windows preso a riferimento e mantenere qui una specifica grafica/funzionale e fixture dei formati. Niente merge, refactoring o scritture nel repository Ananke Windows. Le future modifiche di Claude non entrano automaticamente nella release Linux: confrontarle e recepirle esplicitamente quando rilevanti.
- Separare nel progetto Linux logica di dominio (modelli, protocolli, validazioni, protezioni, profili e automazioni), UI e adattatori di sistema. Un backend simulato permette di confrontare la UI Linux con le schermate Windows di riferimento senza accesso hardware. La condivisione iniziale riguarda specifiche, dati e formati; una libreria comune tra le due edizioni non è un prerequisito.
- UI Linux senza privilegi, pannello/tray e servizio hardware ristretto con D-Bus e autorizzazione polkit. Contratto interno versionato con capability, letture e comandi tipizzati per profili, limiti, ventole, carica, RGB, display e audio. Nessuna API generica per eseguire shell, chiamate firmware arbitrarie o scritture su percorsi scelti dal client.
- Compatibilità con i file RGB `.ananke` esistenti e importazione da copie esportate delle impostazioni supportate. Configurazione Linux separata: nessuna scrittura nei file o nelle impostazioni dell'app Windows. Conservare i campi non applicabili senza eseguirli. Stesse pagine e nomi per le funzioni comuni; un controllo non supportato resta riconoscibile con il motivo preciso, senza simulare il successo.
- Distribuzione di competenza: pacchetto RPM Fedora, dipendenze e aggiornamenti Ananke Linux. Versioni e ciclo di release Linux indipendenti, con riferimento documentato alla baseline Windows. Nessun installer, helper o nuovo eseguibile Windows da realizzare in questo incarico. Distribuzione iniziale locale, senza pubblicazioni automatiche.
- Ogni capability espone disponibilità, limiti/scelte, valore corrente, origine e motivo di indisponibilità. Ogni comando restituisce esito e valore riletto; distinguere valore richiesto, valore accettato e comportamento misurato.
- Primo backend: driver Lenovo del kernel, `platform_profile`, firmware attributes, hwmon, power_supply e HIDAPI/hidraw. Enumerare i dispositivi, senza fissare `hwmon0`, `card0` o un indirizzo EC.
- Per i controlli firmware mancanti, usare i dati Ananke per una patch mirata al driver Lenovo appropriato, con binding esclusivo e controlli modello/firmware. Un eventuale modulo esterno è un RPM opzionale separato, vincolato a versioni collaudate; il sistema base continua a funzionare senza di esso. Non caricare in parallelo due driver che controllano la stessa interfaccia WMI e non forzare una configurazione di un altro Legion.
- Trasporto RGB con richieste serializzate, verifica opcode/slot della risposta, tentativi limitati, rilettura dopo scrittura e gestione hotplug/resume. Portare il formato `.ananke` mantenendo gli slot anche quando alcuni non sono leggibili.
- Automazioni disattivate al primo avvio, con preset pronti: Balanced/165 Hz su corrente, Quiet/60 Hz su batteria e profili per gioco opt-in. Applicazione agli eventi, non riscrittura continua. Al termine del gioco ripristinare lo stato precedente salvo un successivo intervento manuale; le restrizioni del firmware su batteria hanno precedenza.
- Sequenza: fissare baseline e specifica di compatibilità con Ananke Windows; costruire UI e backend Linux; completare il collaudo Fedora e il confronto visivo/funzionale; preparare la release Linux. Il completamento non dipende da interventi di Claude né da cambiamenti alla release Windows.

### D. Protezioni e funzioni avanzate

- Mantenere le regole ventole Ananke: dieci livelli, curva non decrescente e non piatta, primo livello al massimo 2, floor documentato e ceiling rilevato. I valori storici sono fixture da riconfermare sul BIOS RGCN36WW; in caso di incompatibilità, solo controllo stock e letture.
- Spostare il controllo termico fuori dalla UI. Usare tempo monotono e durata effettiva, non un numero di tick che si presume equivalga a secondi. La soglia storica di 96 °C per cinque secondi è un limite superiore iniziale, subordinato ai limiti validati del firmware; gestire anche sensori persi, timeout, crash del servizio, sospensione e variazione alimentazione.
- In caso di errore ripristinare il controllo stock verificabile, segnalare l'insuccesso e non riapplicare la personalizzazione automaticamente. Riavvio del servizio con verifica dello stato e watchdog; prima di abilitare curve persistenti dimostrare il comportamento in caso di arresto del processo. La protezione hardware del firmware resta necessaria.
- Ibernazione inclusa come obiettivo distinto: predisporre swap persistente dimensionata sulla RAM, percorso resume e ordine corretto dei servizi NVIDIA. Abilitarla solo dopo prove con GPU attiva e carico di memoria; zram da sola non è una destinazione di ibernazione. Se non supera le prove, registrare il blocco senza chiamare la sospensione un equivalente completo.
- PBO/undervolt resta non scrivibile nella prima versione stabile, come nel progetto Ananke originale. Non usare modifiche termiche o overclock per compensare problemi del porting.

## 4. Verifica e criteri di completamento

- Test automatici senza hardware: mappatura profili, limiti discreti, curve invalide, watchdog e sensori guasti, formato `.ananke`, risposte HID in ritardo/troncate, slot mancanti, precedenze automazioni e ripristino. Confrontare le fixture con gli stessi casi Ananke Windows.
- Build e test dell'edizione Linux su Fedora, inclusi i contratti dei suoi backend. Confronti visivi con le schermate Windows di riferimento usando dati simulati uguali, temi chiaro/scuro e scala 100/150/200%; verificare navigazione da tastiera, tray, notifiche e assenza di finestre fuori schermo. Test di import/export dei profili usando copie e fixture della baseline `feat/color-sound`. Nessun test di scrittura, aggiornamento o migrazione sull'app Windows installata.
- Test dei privilegi: utente non autorizzato, input fuori range, percorsi inattesi e dispositivo non compatibile non producono scritture. `--check` delle procedure di installazione non modifica nulla; ripetere l'applicazione non duplica servizi, repository o configurazioni.
- Sul PC: almeno dieci cicli sospensione/risveglio complessivi su corrente/batteria, cinque ibernazioni se abilitate, riavvii Windows/Fedora, riconnessione del controller e Wi-Fi dopo ogni ripresa. Una notte in sospensione con misura della carica persa.
- Gaming: tre titoli rappresentativi già disponibili, sessioni di almeno 30 minuti, FPS/1% low/frametime, temperatura e stabilità input. Confronto con Windows a condizioni uguali; qualsiasi regressione ripetibile oltre il 10% nei test concordati richiede diagnosi o un limite esplicitamente registrato, non una promessa di superiorità universale.
- Display/audio: SDR/HDR, 60/165 Hz, profilo colore applicato realmente, video accelerato, speaker/jack/microfono/BT e cambi uscita. Test HDMI/USB-C/VRR/PD solo con accessori appropriati; in loro assenza restano non verificati.
- Firmware: ogni scrittura hardware validata è seguita da rilettura, osservazione fisica e ripristino. Per curve e potenza, includere scollegamento dell'alimentatore, fine gioco e crash UI/servizio. Non riprodurre sul PC la curva piatta documentata come problematica: è un test di rifiuto software.
- Aggiornamenti: provare un aggiornamento kernel/driver quando disponibile e verificare modulo NVIDIA, avvio e ritorno al kernel precedente. Provare recupero del backup su un percorso separato prima di considerarlo funzionante.
- Passaggio full time dopo almeno sette giorni di uso reale senza blocchi critici, con matrice completata e limiti residui elencati. Una funzione mancante non viene omessa per dichiarare il progetto completo; un limite richiede una soluzione verificata oppure l'accettazione esplicita di quella differenza. Windows resta disponibile finché esistono blocchi irrisolti.

## 5. Consegne e fonti

Consegne: inventario e matrice funzionale; guida installazione/ripristino; configurazione Fedora ripetibile con modalità verifica; Ananke Linux e specifica di compatibilità visiva/funzionale con Windows; pacchetto RPM e modulo Linux opzionale se necessario; test automatici Linux; report di collaudo con versioni e misure. Nessuna consegna o modifica Windows è prevista. Nessuna nuova implementazione sostituisce una funzione Linux già funzionante senza un beneficio concreto.

Riferimenti verificati:

- [Ananke Legion](https://github.com/dotwizzy/project-ananke-legionlaptop) e branch locale `feat/color-sound` indicato sopra.
- [Fedora KDE 45](https://fedoramagazine.org/whats-new-in-fedora-kde-plasma-desktop-45/): base KDE Plasma 6.8; release Fedora 45 annunciata il 3 novembre 2026.
- [Driver Lenovo WMI Gamezone del kernel](https://docs.kernel.org/wmi/devices/lenovo-wmi-gamezone.html): profili, Custom e limitazioni di Extreme. Il supporto della versione effettivamente installata deve essere verificato sul PC.
- [NVIDIA open kernel modules](https://download.nvidia.com/XFree86/Linux-x86_64/580.95.05/README/kernel_open.html): Blackwell richiede la variante aperta dei moduli kernel; questa fonte non fissa la versione driver da installare.
- [Linux Wireless MediaTek](https://wireless.docs.kernel.org/en/latest/en/users/drivers/mediatek.html): MT7925 supportata; non certifica la stabilità di questo esemplare.
- [Regole Steam Input di Valve](https://github.com/ValveSoftware/steam-devices/blob/master/60-steam-input.rules).
- [Lenovo PSREF 15AHP10](https://psref.lenovo.com/syspool/Sys/PDF/Legion/Legion_5_15AHP10/Legion_5_15AHP10_Spec.pdf): specifiche della famiglia; prevalgono le capacità rilevate dell'esemplare.

Limiti della ricerca: le pagine how-to RPM Fusion hanno negato l'accesso al browser automatico; i comandi/pacchetti definitivi vanno convalidati nella fase di implementazione. Una pagina indicizzata di LenovoLegionLinux sul supporto 83M0 non era recuperabile dal repository: non usarne gli estratti come prova di supporto completato. Il confronto con la vecchia issue #373 conferma la necessità di identificare modello e BIOS, non autorizza a forzare il driver.
