# Diagnosi iniziale dal Legion con Fedora

Usare il kit `ananke-diagnostic-kit.zip`, che contiene lo script Python autonomo e queste istruzioni. Richiede solo Python 3 e usa gli strumenti già disponibili: se un comando manca lo registra, senza installare nulla. Funziona sia su Fedora live sia sul sistema installato. Non occorre compilare Ananke, accedere alla chat dalla live o configurare accesso remoto.

## Prima del riavvio da Windows

1. Copiare sulla partizione dati della chiavetta Ventoy la cartella estratta da `ananke-diagnostic-kit.zip`, accanto alla ISO. Non copiare dentro la ISO e non usare la piccola partizione VTOYEFI.
2. La cartella `ananke-diagnostic-kit` deve contenere `ananke-diagnose.py`, `LEGGIMI.txt` e `PROVE-MANUALI.txt`.
3. Per l'installazione sul secondo SSD verificare destinazione, backup e configurazione di avvio. I due SSD del PC sono uguali per modello e capacita: questo script non sceglie il disco e non autorizza a formattarne uno per numero o posizione.

## Dopo l'installazione pulita

1. Avviare Fedora KDE, collegarsi alla rete e completare gli aggiornamenti ufficiali con Discover. Riavviare. Non aggiungere ancora driver esterni, strumenti di tuning o personalizzazioni Ananke: questo e il primo riferimento del sistema.
2. Collegare l'alimentatore. Inserire la chiavetta e aprire la sua partizione dati con Dolphin; aprire la cartella `ananke-diagnostic-kit`.
3. Aprire un terminale in questa cartella dal menu contestuale di Dolphin. In alternativa aprire Konsole, digitare `cd ` e trascinarvi la cartella da Dolphin, poi Invio.
4. Eseguire senza sudo:

   python3 ananke-diagnose.py --output .

5. Attendere la scritta `Report salvato:`. Il file `ananke-diagnostic-DATA-ORA.txt` deve apparire nella stessa cartella sulla chiavetta. Il report puo richiedere qualche minuto se alcuni comandi vanno in timeout. Se il comando python3 non e disponibile, annotarlo; non servono tentativi con sudo.
6. Compilare `PROVE-MANUALI.txt` con cio che hai effettivamente provato, lasciando il resto come non verificato. Si puo aprire con Kate.
7. Prima del riavvio usare la rimozione sicura della chiavetta in Dolphin. Tornare su Windows, riaprire questa chat Codex e allegare il report TXT e le note. Non serve incollare tutto il contenuto.

Su una sessione live eseguire la stessa procedura a partire dal punto 2; non occorre aggiornare o installare pacchetti nella live. Il file deve stare sulla chiavetta: la cartella Download della live normalmente scompare al riavvio. Se la partizione Ventoy non si lascia montare, usare una seconda chiavetta per il kit/report; non smontare forzatamente il supporto dal quale Fedora sta funzionando.

## Seconda misura facoltativa

Dopo la prima raccolta, scollegare l'alimentatore, attendere circa un minuto e ripetere il comando; nominare nelle note quale report e su batteria. Non cambiare deliberatamente profili o avviare un gioco solo per la diagnosi iniziale. Collegare nuovamente l'alimentatore al termine se necessario. Ogni esecuzione crea un nuovo file, senza sovrascrivere il precedente.

## Cosa raccoglie e cosa non prova

Raccoglie versione OS/kernel/pacchetti, modello/BIOS, ID PCI/USB e driver, profili Lenovo esposti dal kernel, sensori, batteria, modalita schermo esposte da sysfs, stati sospensione, stato Secure Boot quando leggibile e stato dei servizi pertinenti. I sensori NVIDIA vengono saltati se la GPU non risulta attiva; non si usa nvidia-smi/NVML. Le normali interrogazioni dei dispositivi possono comunque comportare attivita del kernel: non e una misura di autonomia o consumo a riposo controllata.

Esclude intenzionalmente seriali DMI/USB/dischi/batteria, MAC, SSID, indirizzi IP, hostname, elenco processi, file personali, log di sistema ed EDID grezzo. Non carica niente online. Il report resta da rivedere prima di condividerlo.

Le sole scritture dello script sono la creazione del report nella cartella scelta. Nessuna installazione, mount, modifica dei servizi, chiave Secure Boot, accesso EC/raw HID o scrittura firmware. Gli errori di permesso e i comandi non disponibili sono risultati utili: non rilanciare come root per nasconderli.

Il report non dimostra che HDR, VRR, audio, gyro, vibrazione, sospensione o prestazioni gaming funzionino. Servono prove fisiche e una successiva configurazione NVIDIA/Steam. La diagnosi iniziale va distinta dalla diagnosi dopo il post-install.
