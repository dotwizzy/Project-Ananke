# Post-installazione Fedora 45 KDE

Stato: procedura iniziale da collaudare sull'installazione reale. Lo script non installa Fedora, non prepara dischi e non modifica firmware. Nessuna ISO personalizzata.

## 1. Sistema di partenza

Installare Fedora 45 KDE ufficiale sul secondo SSD scelto dall'utente. I due SSD hanno modello e capacità identici: identificarli nell'installer con dati stabili, non assumere che disk1 Windows diventi nvme1n1 Linux. Partizionamento e backup richiedono una verifica separata; non fanno parte dello script.

Primo avvio Fedora: completare KDE, collegarsi alla rete e copiare questa cartella o l'archivio sorgente sul filesystem Linux (oppure clonare il branch `linux`). Lasciare Ananke Windows invariato.

## 2. Controllo e base

```bash
bash scripts/postinstall.sh --check --stage base
sudo bash scripts/postinstall.sh --apply --stage base
```

La base aggiorna pacchetti Fedora stabili e installa firmware distribuito nei pacchetti, strumenti diagnostici, TuneD e tuned-ppd. **Non esegue aggiornamenti UEFI tramite fwupd.** Ogni transazione DNF chiede conferma. Se sono attivi altri gestori energetici, lo script si ferma: prima identificare perché sono presenti.

Riavviare manualmente dopo l'aggiornamento del kernel. Ripetere il controllo; un esito positivo riguarda i prerequisiti, non certifica le periferiche.

## 3. Steam

```bash
bash scripts/postinstall.sh --check --stage gaming
sudo bash scripts/postinstall.sh --apply --stage gaming
```

Installa i repository RPM Fusion free/nonfree stabili per Fedora 45, Steam RPM, regole steam-devices e librerie grafiche a 32 bit. DNF mantiene le proprie verifiche e richieste sulle chiavi: non usare `--nogpgcheck` per superare un errore. Il progetto non modifica le impostazioni di Proton o del controller. Accoppiare il controller da KDE e verificarlo in Steam Input.

## 4. NVIDIA RTX 5060 Laptop

```bash
bash scripts/postinstall.sh --check --stage nvidia
sudo bash scripts/postinstall.sh --apply --stage nvidia
```

Prima completare la base: il rilevamento Secure Boot richiede mokutil. Il percorso verifica il PCI ID 10de:2d19, evita installazioni `.run` e pacchetti alternativi rilevati. Usa `akmod-nvidia` e controlla che il modulo prodotto abbia licenza MIT/GPL, anziché dedurre il tipo di modulo dal nome del pacchetto.

Se Secure Boot è attivo serve il certificato akmods già iscritto. La preparazione della chiave e l'enrollment sono una procedura separata: consultare la documentazione del pacchetto akmods installato, verificare il certificato e completare l'iscrizione nel firmware. Lo script non genera/importa chiavi né cambia Secure Boot. In assenza di certificato iscritto si ferma **prima** della transazione NVIDIA. Lo stato attuale rilevato da Windows era disabilitato, ma deve essere riletto su Fedora.

Il comando costruisce e controlla i moduli per i kernel installati con header disponibili. Dopo il riavvio, `--check --stage nvidia` controlla il modulo del kernel in esecuzione; il rendering e il percorso grafico richiedono ancora una prova reale. Non promettiamo che la sola presenza di un modulo garantisca PRIME, HDR o sospensione.

`--stage all` raggruppa le tre fasi, ma esegue i prerequisiti NVIDIA prima di installare la base: su una macchina senza mokutil usare la sequenza separata sopra.

## 5. Ananke Linux e diagnosi

Compilare secondo README, oppure costruire l'RPM locale. Dopo avere verificato il pacchetto:

```bash
sudo bash scripts/postinstall.sh --apply --stage base --ananke-rpm /percorso/assoluto/ananke-linux-0.1.0-1.fc45.x86_64.rpm
ananke-linux
ananke-cli --probe > ananke-probe.json
```

Il nome effettivo dell'RPM dipende dalla build. Il JSON contiene modello, BIOS, kernel e letture; non contiene seriali, MAC, reti Wi-Fi o chiavi. Conservarlo localmente. Nessun upload automatico.

## Ripetizione, interruzione e recupero

Le installazioni sono ripetibili: DNF decide quali pacchetti sono già presenti. Il lock impedisce due esecuzioni contemporanee. Non si tratta di una transazione atomica: dopo un errore le transazioni già concluse restano installate. Leggere l'errore e `dnf history`, correggere la causa e ripetere la sola fase interessata. Non eseguire automaticamente undo o rimozioni massive.

Se il nuovo kernel non avvia correttamente, scegliere quello precedente dal menu Fedora. Ripristinare una configurazione grafica richiede diagnosi sulla macchina; conservare Windows avviabile e il supporto ufficiale Fedora durante il collaudo. Non eliminare il sistema funzionante sulla base dei soli test software.
