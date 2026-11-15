# Riferimento vincolante UI Ananke Linux

Richiesta dell'utente, 10 novembre 2026: la UI Linux deve essere identica a quella della release Windows. Non basta mantenere palette o nomi delle pagine. L'attuale GUI diagnostica è provvisoria e non soddisfa ancora questo requisito. Il rifacimento grafico sarà una fase successiva; in questo passaggio conserviamo i riferimenti.

## Screenshot conservati

- [Overview fornita dall'utente](references/ananke-windows-overview.png): screenshot originale copiato senza modifiche, 2560×1600, inclusa la barra titolo. SHA256 `0cd66a807ce0ed15df78e3e0ac7e0ec16fc907a9003d3992fe056ea312b27d6b`.
- [Screenshot delle nove pagine dal repository Windows](references/windows-release/): apps, colour, display, fans, keyboard, overview, performance, radeon, system; integrità registrata in `SHA256SUMS`.
- Provenienza della copia locale: `dotwizzy/project-ananke-legionlaptop`, commit `38838b8c629c714128f49127a6b2b9c3447b821d`, cartella `docs/screenshots`. Il README remoto, verificato tramite connettore GitHub, rimanda a questa cartella. Nessuna modifica al repository Windows.

Lo stile della Overview del repository coincide con quello dello screenshot utente. Non sono però lo stesso fotogramma: cambiano letture e ritaglio; la Overview del repository non mostra la voce Colour & sound, presente nello screenshot utente. Per l'Overview corrente prevale lo screenshot utente. Le altre pagine vanno confrontate con le immagini corrispondenti e i sorgenti della baseline prima di implementarle.

## Criteri per il futuro porting

- Riprodurre proporzioni, spaziature, gerarchia tipografica, icone, raggi, stati selezionati e tonalità. Il riferimento corrente è scuro con accento arancio/pesca; non sostituirlo con il blu della prima anteprima.
- Sidebar con icone circolari colorate, titoli e sottotitoli, riepilogo live sotto Overview e About this machine in basso.
- Overview con alimentazione/carica, grande nome del profilo, temperature e rpm a destra; stessa disposizione dei controlli Profile, Full speed, Dust clean, frequenza, Overdrive, Win key, Lighting, luminosità tastiera e righe informative sottostanti.
- Conservare le nove pagine, inclusa Colour & sound. Le differenze di disponibilità hardware devono apparire nello stato del controllo, senza trasformare le pagine in un elenco diagnostico alternativo.
- Usare dati simulati uguali per il confronto visivo; non trattare temperature, percentuali o watt degli screenshot come valori fissi del prodotto.
- Verificare immagini alla stessa scala e area contenuto; distinguere il contenuto dell'app dalla cornice del gestore finestre. Le animazioni e gli stati non visibili richiedono il sorgente o ulteriori riferimenti, non supposizioni.
- Mantenere i riferimenti nel progetto privato. Nessuna pubblicazione o modifica della release Windows.

## Porting QML — verifica sul PC Fedora

Consultati tramite connettore GitHub i sorgenti privati `MainWindow.cs`,
`Theme.cs`, `Pixel.cs`, `Controls.cs`, `ColorSoundPage.cs` e `RadeonPage.cs`
alla baseline `38838b8c629c714128f49127a6b2b9c3447b821d` (`feat/color-sound`).
Trasferiti canvas logico 1280×800, sidebar 300, margini 12/36, navigazione
68/64, card con raggio 28 e disposizione della Overview. Le icone SVG sono
una trascrizione dei tracciati `Icons.Draw` di `Pixel.cs`.

Implementate struttura delle nove pagine, palette pesca del riferimento,
riepilogo live, navigazione alle pagine dalla Overview, dialogo macchina e
tema chiaro/scuro. Le scritture restano disabilitate; nessun clic su un
controllo hardware simula un successo. I valori grafici di riferimento sono
confinati a `--demo`. In live i dati mancanti sono esplicitamente assenti.

Verifiche: rendering delle 18 combinazioni pagina/tema a 1280×800 e a
1024×640 con dati reali, nessun errore QML; build Qt nativa riuscita.
Il confronto visivo ha individuato e corretto il debordamento della
lettura RPM e la larghezza della tastiera.

La parità grafica NON è ancora completata: font Segoe UI assente su Fedora
(fallback di sistema), animazioni/stati interattivi, miniature effetti e
mappa fisica tastiera, schede Radeon Screen/Advanced, grafici completi,
selettori e dettagli di diverse pagine richiedono altro porting. Il tema e il colore accent seguono ora la palette Qt/KDE, con tonalità
derivate dal metodo CIELAB di Ananke Windows.
Non qualificare questo risultato come UI identica o release completa.


## Tema globale KDE

`SystemPalette` fornisce Window e Highlight; chiaro/scuro e accento si
aggiornano mediante binding, senza cambiare la configurazione desktop.
`qml/Theme.js` porta i ruoli tonali CIELAB da `Theme.cs` Windows. Il bottone
che forzava chiaro/scuro è stato sostituito dall'indicazione del tema globale.

Verifica su Wayland: Window #202326, Highlight #3daee9. Test locale
`python3 tools/check_theme.py`: dodici transizioni di palette, accenti
azzurro/oro/viola/grigio, aggiornamento automatico e contrasto testo >=4.5:1.
Questo test cambia soltanto la palette del proprio processo offscreen.

## Icona e tray

Il file packaging/icons/ananke.ico è il blob originale Windows
96d6edeb4c8cb9b3b46da1190e5ddebf7b9029be alla baseline 38838b8.
Le sette risoluzioni PNG sono estratte dalla stessa icona. Il pannello
rapido riprende Tray.cs, comprese le dimensioni e la comparsa animata.
Plasma gestisce il menu del tray e KWin decide il posizionamento delle
finestre Wayland.


## Controlli condivisi — 15 novembre 2026

Portati da `Pixel.cs`: interruttore Material (`DrawSwitch`), cursore `ESlider`,
`WavyBar`, `BatteryGauge`, righe `ListRow` con angoli di gruppo e variante
Raised. Release 26: selettore frequenze a pulsanti, grafico equalizzatore e
valori HDR del pannello. Schede Radeon Screen/Advanced confrontate con la
struttura di `RadeonPage.cs` (nessuno screenshot Windows disponibile).
Restano: font Segoe UI (fallback su Fedora) ed editor curva ventole, non
esposto dal driver Lenovo attuale.
