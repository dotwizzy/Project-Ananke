# Servizio modalità di carica

Dalla release 2 l’RPM include un servizio di sistema attivato su richiesta.
Dalla release 3 il controllo **Conservation** in **Display & battery** può
alternare Standard e Conservazione sui Legion supportati. Dalla release 4
**Rapid charge** alterna Standard e Fast. Per passare tra Conservazione e
Rapid charge si torna prima a Standard. KDE chiede
l’autenticazione di un amministratore. La GUI rilegge il driver anche
quando una richiesta viene annullata o non riceve conferma. In modalità
demo il controllo mostra uno stato simulato in sola lettura. L’interfaccia D-Bus
`io.github.dotwizzy.AnankeLinux.Hardware1` espone
`SetChargeMode(uint32 expected, uint32 requested) → uint32`. I valori
ammessi sono 0 per Standard, 1 per Conservazione e 2 per Rapid charge.
La release 4 chiede a systemd di riavviare il servizio se è attivo dopo
un aggiornamento dell’RPM. L’unità rimane ad attivazione D-Bus.
Dalla release 38 entrambi i servizi escono da soli dopo due minuti senza
richieste, mai con un'autorizzazione in corso, le ventole forzate o una
richiesta Spectrum in coda: rilasciano prima il nome sul bus, rispondono
alle chiamate già ricevute e poi terminano; la chiamata successiva li
riattiva. `ANANKE_IDLE_EXIT_MS` accorcia l'attesa nei test.

Il servizio usa il nome univoco assegnato dal bus al chiamante per chiedere
a polkit l’autorizzazione all’azione
`io.github.dotwizzy.ananke-linux.set-charge-mode`. La policy predefinita
richiede l’autenticazione di un amministratore nella sessione locale attiva.
Il prompt è consentito quando il chiamante richiede l’autorizzazione
interattiva. Le richieste concorrenti ricevono un errore Busy.

Sul Legion 83M0 il servizio seleziona una sola batteria presente. Il driver
deve riportare lo stato atteso e supportare la modalità richiesta. Se lo
stato è già quello richiesto, il servizio conferma senza scrivere. Dopo un
cambio conferma soltanto la modalità riletta da `charge_types`. Se il driver
non conferma il cambio, rileggi lo stato prima di riprovare.

## Collaudo dopo l’installazione

Controlla il valore fra parentesi quadre in
`/sys/class/power_supply/BAT0/charge_types`. Con Standard attivo, questa
chiamata verifica attivazione e autorizzazione mantenendo Standard.
Eseguila dalla sessione KDE con l’utente normale.

```bash
busctl --system --timeout=100s --allow-interactive-authorization=yes call \
  io.github.dotwizzy.AnankeLinux.Hardware \
  /io/github/dotwizzy/AnankeLinux/Hardware \
  io.github.dotwizzy.AnankeLinux.Hardware1 SetChargeMode uu 0 0
```

La risposta attesa è `u 0`. Il collaudo della transizione richiede una
richiesta esplicita con modalità attesa e modalità di destinazione diverse.
Verifica lo stato riportato dal driver dopo il cambio e dopo il ripristino.

I test CTest coprono la logica su fixture, la firma D-Bus e il rifiuto
di una richiesta senza autorità polkit su un bus privato.

## Lettura della tastiera Spectrum

La release 9 avvia su richiesta l’unità separata `ananke-spectrum.service`.
La GUI resta un processo utente. Sul bus di sistema, l’interfaccia
`io.github.dotwizzy.AnankeLinux.Spectrum1` offre solo `ReadState()`, che
restituisce `slot` (1–6) e `brightness` (0–9) come interi. Il servizio
seleziona il report Feature Spectrum su USB 048D:C195, apre il nodo solo
per la durata della query e verifica ID, opcode e intervallo delle risposte.

Per verificare il servizio installato, dalla sessione normale:

```bash
busctl --system --timeout=8s call \
  io.github.dotwizzy.AnankeLinux.Spectrum \
  /io/github/dotwizzy/AnankeLinux/Spectrum \
  io.github.dotwizzy.AnankeLinux.Spectrum1 ReadState
```

Per verificare direttamente il trasporto HID quando il nodo è riservato a
root, usare `sudo ananke-cli --spectrum-status`. Entrambe le vie interrogano
la tastiera senza cambiare slot o luminosità. Nell’Overview e nella pagina
Keyboard i valori sono riletti ogni tre secondi.

Dalla release 11, `SetSlot(int32 expected, int32 requested)` e
`SetBrightness(int32 expected, int32 requested)` sono disponibili alla
sessione locale attiva tramite polkit. Il servizio confronta il valore
atteso prima della scrittura e restituisce slot, luminosità e conferma
dopo la rilettura. Le query e le scritture sono serializzate.

La release 12 aggiunge `ReadProfiles()` e `ApplyProfiles(string)`.
Il primo esporta i sei slot nel formato .ananke v1. Il secondo è riservato
alla sessione locale attiva. Valida i profili e legge le zone di ogni
slot di destinazione prima di scrivere. Le zone sono preservate e il
servizio conferma tipo, velocità, direzione, colori e zone dalla tastiera.
Gli slot multistrato o con formato sconosciuto vengono rifiutati.

## Fn Lock

La release 22 legge `platform::fnlock` di ideapad-laptop sul Legion
83M0. La pagina Keyboard aggiorna lo stato anche dopo Fn+Esc.
L'interfaccia Hardware1 espone `SetFnLock(bool expected, bool requested)`.
Polkit autorizza la sola sessione locale attiva. Il servizio verifica
modello, disponibilità e stato atteso e conferma la rilettura dal driver
dopo il cambio.
