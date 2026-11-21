# Ricerca: come sbloccare le funzioni bloccate — 21 novembre 2026

Sessione di sola documentazione, svolta da un altro computer: niente è stato
provato sul Legion. Ogni voce distingue tra **documentato** (fonte citata o
misura Windows già registrata in `docs/hardware-83M0.md` del repository
Windows) e **da verificare sul Legion** (RGCN36WW, kernel 7.3.x). Nessuna di
queste vie va considerata funzionante finché non è stata letta, scritta,
riletta e osservata fisicamente sull'83M0.

## Sintesi

| Funzione | Canale usato da Ananke Windows | Stato nel kernel | Via Linux più promettente |
|---|---|---|---|
| Curva ventole | `LENOVO_FAN_METHOD.Fan_Set_Table` | Driver RFC "Fan Method" solo per Legion Go, layout diverso | Modulo proprio sul GUID Fan Method (non legato da altri driver), poi upstream |
| Blocco tasto Windows | GameZone 21/22/23 | Non esposto da `lenovo-wmi-gamezone` | Chiamata per GUID da un modulo proprio, oppure patch a gamezone |
| Blocco touchpad | GameZone 24/25/26 | Non esposto | Come sopra |
| Overdrive pannello | GameZone 49/50/51 | Non esposto | Prima leggere `IsSupportOD`: su OLED può non esistere |
| Solo iGPU (dGPU staccata) | GameZone 63/64/65 | `dgpu_enable` in lenovo-wmi-other (semantica non documentata) | Verificare `dgpu_enable`, altrimenti GameZone 65. Aggira anche i 6 W dell'RTD3 |
| MUX (dGPU diretta) | GameZone 40/41/42 (`GSync`) | Non esposto | GameZone 42, efficace al riavvio, con le protezioni di Lenovo-Legion-Control |
| cTGP / PPAB / Dynamic Boost | `LENOVO_OTHER_METHOD` + `LENOVO_DISCRETE_DATA` | Attributi presenti, ma senza liste discrete: intervallo non valido | Patch upstream per i valori discreti, oppure SetFeatureValue diretto |

## 1. Il quadro comune

Su Windows tutte le funzioni bloccate passano da due classi WMI:
`LENOVO_GAMEZONE_DATA` (GUID `887B54E3-DDDC-4B2C-8B88-68A26A8835D0`) e
`LENOVO_FAN_METHOD`. Su Linux:

- `lenovo-wmi-gamezone` si lega al GUID GameZone ma usa soltanto i metodi
  del profilo (`platform_profile`). La documentazione del kernel non elenca
  altri attributi. [kernel next, gamezone]
- Il GUID GameZone è un blocco di soli metodi, senza notify ID. I metodi si
  possono invocare per GUID anche se un altro driver è legato al blocco.
  Il modulo `null-dev/lenovo-legion-wmi-dkms` lo fa con
  `wmi_evaluate_method(GUID, 0, MID, ...)`, senza registrare un `wmi_driver`.
  [LLL PR #619, null-dev]
- **Non installare LenovoLegionLinux così com'è.** `legion_laptop` si lega al
  GUID GameZone e, se si carica per primo, impedisce il binding a
  `lenovo-wmi-gamezone`. A quel punto ogni `current_value` di lenovo-wmi-other
  risponde `-EINVAL`, cioè i limiti di potenza che Ananke Linux usa oggi. La
  correzione (`leave_gamezone_wmi_unbound`) esiste solo per Q7CN, non per
  l'83M0. [LLL PR #619]
- Su Linux non si può invocare un metodo WMI arbitrario dallo spazio utente.
  Le vie possibili sono tre:
  1. un modulo kernel proprio con attributi tipizzati;
  2. una patch ai driver lenovo-wmi upstream;
  3. `acpi_call`, un modulo esterno generico che invoca `\_SB.GZFD.WMAA`,
     come fa Lenovo-Legion-Control.

  `acpi_call` va bene solo per esplorare: contraddice la regola del progetto
  di non offrire API generiche.

### Tabella dei metodi GameZone (MOF documentato nel kernel)

Fonte: `Documentation/wmi/devices/lenovo-wmi-gamezone.rst`, linux-next
20261120. I valori dell'83M0 vengono dal probe Windows
(`docs/probe-report.txt`, RGCN35WW).

| ID | Metodo | Ingresso/uscita | 83M0 (Windows) |
|---|---|---|---|
| 21 | IsSupportDisableWinKey | out Data | 1 |
| 22 | SetWinKeyStatus | in Data | |
| 23 | GetWinKeyStatus | out Data | 0 |
| 24 | IsSupportDisableTP | out Data | |
| 25 | SetTPStatus | in Data | |
| 26 | GetTPStatus | out Data | 0 |
| 40 | IsSupportGSync | out Data | 2 |
| 41 | GetGSyncStatus | out Data | 0 |
| 42 | SetGSyncStatus | in Data | |
| 49 | IsSupportOD | out Data | non registrato |
| 50 | GetODStatus | out Data | |
| 51 | SetODStatus | in Data | |
| 63 | IsSupportIGPUMode | out Data | 3 |
| 64 | GetIGPUModeStatus | out Data | 0 (ibrido) |
| 65 | SetIGPUModeStatus | in mode, out codice di ritorno | |
| 66 | NotifyDGPUStatus | in status, out codice di ritorno | |

Gli ID possono variare tra modelli e firmware. Sul Legion vanno confermati
decodificando il BMOF della macchina stessa (sezione 8).

## 2. Curva ventole

**Documentato su Windows (83M0, misurato):**

- Una sola tabella di dieci livelli, senza selettore di ventola o sensore,
  interpretata su tre coppie sensore/ventola.
- I livelli sono indici 1–10 nella scala
  1800 2000 2100 2300 2500 3000 3300 3500 4000 4600 RPM.
- In Custom il massimo è il livello 8: un 10 viene accettato e salvato come 8.
- `Fan_Get_Table(SensorID, FanID)` restituisce dieci zeri fuori da Custom.
- Blob di `Fan_Set_Table`: 64 byte. `[0]=1` (marcatore), `[1]=0` (id
  tabella), `[2..5]=0`, poi i dieci livelli come u16 little-endian da `[6]`.
  Un blob più corto viene rifiutato in silenzio.
- **La curva piatta al massimo raffredda peggio di tutte:** 400 RPM, misurati.
  Le regole sono: curva non decrescente e non piatta, primo livello ≤ 2,
  pavimento `1 1 1 1 1 1 1 1 3 5`.
- Sopra l'ultimo gradino il firmware riprende il controllo: a 94 °C ha
  portato le ventole a 4000 RPM.

**Documentato per Linux:**

- LenovoLegionLinux elenca per l'83M0 (RGCN27/35/36WW) la curva tramite
  "Fan Method WMAB 5/6" con livelli 1..10 e la stessa scala 1800..4600 RPM
  (`LENOVO_FAN_TABLE_DATA`). Vale solo in Custom con alimentatore, ma è
  dichiarata "runtime validation in progress". È una seconda fonte
  indipendente che concorda con le misure di Ananke.
- L'RFC "Add Legion Go fan controls" (Aditya Dash, agosto 2026) aggiunge un
  driver `lenovo_wmi_fan_method`:
  - GUID `92549549-4BDE-4F06-AC04-CE8BF898DBAA`, metodo 5 (lettura) e
    metodo 6 (scrittura);
  - attributi hwmon `pwm1_auto_pointN_pwm` (scrivibili) e
    `pwm1_auto_pointN_temp` (sola lettura), agganciati al dispositivo hwmon
    di lenovo-wmi-other.

  È limitato via DMI ai Legion Go, perché "il GUID compare anche su altri
  sistemi Lenovo con un layout di tabella diverso", cioè proprio i portatili.
  Il layout del Go (header `0xff 0x01`, u32 conteggio, u16 velocità, poi
  temperature) **non** è quello dell'83M0. I revisori chiedono di ricavare
  il numero di punti dal BMOF (`FanTableSize`, `SensorTableSize`) e un
  mapping 0–255. Non è stato ancora unito.
- Le patch HWMON di Rong Zhang per lenovo-wmi-other espongono
  `fanX_input`, `fanX_target`, `fanX_div`, `fanX_min` e `fanX_max`: sono i
  target temporanei che Ananke Linux usa già. Non toccano la curva.

**Proposta:**

1. Sul Legion, verificare che il GUID Fan Method dell'83M0 sia
   `92549549-…`, quale ACPI lo implementa (WMAB?) e che **nessun driver** sia
   legato a quel blocco (sezione 8).
2. Scrivere un modulo minimo che si lega solo a quel GUID, con match DMI
   esatto 83M0 e una allowlist BIOS (RGCN35WW, RGCN36WW):
   - lettura della tabella come prima cosa;
   - scrittura con le stesse regole di `FanCurveShape.IsSafeCurve` imposte
     **nel kernel**, rifiutata fuori da Custom, sempre seguita da rilettura.
3. Esporre la curva con la convenzione hwmon `pwm1_auto_pointN_*` e
   tradurre i livelli in RPM tramite la scala letta da
   `LENOVO_FAN_TABLE_DATA`.
4. Quando l'RFC del Go si stabilizza, proporre upstream la variante
   "laptop" dello stesso driver (layout scelto dal BMOF invece che dal DMI),
   portando come prova le misure dell'83M0.

**Ancora aperto:** come si torna in modo verificabile alla curva di fabbrica
(cambio profilo? scrittura di `1 2 … 10`?). Va misurato prima di abilitare
curve persistenti, come richiede il PLAN (sezione D).

## 3. Blocco tasto Windows e touchpad

- Su Windows è un vero interruttore: `IsSupportDisableWinKey` = 1,
  `GetWinKeyStatus` leggibile, `SetWinKeyStatus(Data)` presente. Il touchpad
  segue lo stesso schema (`GetTPStatus` / `SetTPStatus`).
- Il kernel non li espone. Il driver gamezone installato non ha
  l'attributo (STATUS, release 23).
- Non è stata trovata nessuna patch upstream per questi metodi.
- **Via proposta:** nello stesso modulo della curva, attributi `winkey_lock`
  e `touchpad_lock` (0/1). Leggono con i metodi 23 e 26, scrivono con 22 e
  25 e rileggono subito, invocando il GUID GameZone per GUID senza legarsi
  al blocco.

  Per upstream, il posto giusto è `lenovo-wmi-gamezone` stesso. Sono patch
  piccole e un buon primo contributo: maintainer Ilpo Järvinen, autori
  Derek J. Clark e Rong Zhang.
- **Ripiego solo software,** da presentare come tale: KWin o keyd possono
  ignorare il tasto Meta. Non è il blocco del firmware.

## 4. Overdrive del pannello

- Ananke Windows: l'interruttore è la coppia GameZone `GetODStatus` /
  `SetODStatus`. La feature `0x001A0000` si rilegge, ma il firmware la
  rifiuta come interruttore.
- Il probe Windows dell'83M0 **non registra** `IsSupportOD`. Il pannello è
  un OLED (PSREF), con risposta già rapida: è plausibile che l'overdrive non
  sia supportato. È un'ipotesi, non un fatto.
- **Prossimo passo:** leggere il metodo 49 sul Legion. Se vale 0, la
  funzione va registrata come "non presente su questo esemplare" e chiusa.

## 5. Modalità grafica: "solo iGPU" e MUX sono due cose diverse

### 5a. Solo iGPU (GameZone 63/64/65)

- 83M0: `IsSupportIGPUMode` = 3, stato 0. Secondo Ananke Windows i valori
  sono 0 ibrido, 1 solo integrata, 2 automatico.
- Lenovo Legion Toolkit descrive la modalità "Hybrid iGPU-only" come
  l'espulsione della dGPU, come una chiavetta USB. Viene bloccata da app che
  usano la dGPU o da schermi collegati alla dGPU.
- Un utente Arch riporta che l'impostazione persiste ai riavvii e nasconde
  la dGPU a Linux.
- lenovo-wmi-other (serie v14, applicata da Ilpo, "Landed in mainline") ha
  aggiunto `dgpu_enable` (ID 0x07, "Dedicated GPU Enabled Status") e
  `gpu_mode` (ID 0x08, "GPU Mode by Power Limit"). Il significato dei valori
  non è documentato. Lenovo-Legion-Control li descrive come "GPU mode by
  power limit / dGPU hot-unplug", non come il MUX.
- **Perché conta ora:** finché il driver NVIDIA non corregge l'RTD3
  (#1507), staccare la RTX quando si sta a batteria eliminerebbe i circa
  6 W a riposo.
- **Rischi da gestire:**
  - prima del distacco, nessun processo con handle sulla RTX (la pagina Apps
    li elenca già) e driver nvidia scollegato;
  - HDMI-A-1 e DP-6 sono cablate alla RTX, quindi gli schermi esterni si
    perdono;
  - ritorno a ibrido verificato prima di usarlo davvero.
- **Prossimo passo:** sul Legion leggere `dgpu_enable` e `gpu_mode` in
  `/sys/class/firmware-attributes/lenovo-wmi-other/attributes/` (tipo,
  min, max, valore corrente). Se `dgpu_enable` corrisponde allo stacco della
  dGPU, c'è già una via nel kernel e non serve un modulo.

### 5b. MUX, dGPU diretta (GameZone 40/41/42, "GSync")

- 83M0: `IsSupportGSync` = 2, `GetGSyncStatus` = 0. Il significato del 2
  non è documentato.
- Lenovo-Legion-Control (PR #6, unita il 14 ottobre 2026) cambia il MUX con
  `\_SB.GZFD.WMAA` via acpi_call: `SetGSyncStatus` 1 = solo dGPU, 0 = ibrido,
  efficace al riavvio successivo. Il firmware non espone un valore "in
  attesa", quindi la richiesta viene salvata in `/run` legata al boot ID.
  È stato provato solo su Legion Pro 7 16AFR10H (SMCN).
- Protezioni che conviene copiare:
  - conferma esplicita;
  - allowlist della famiglia BIOS;
  - ibrido rifiutato se manca un driver iGPU utilizzabile (contro lo
    schermo nero);
  - nessuna scrittura sotto il 20% di batteria;
  - nessuna chiamata sui modelli non verificati.
- Recupero: RIPRESA indica che il cambio MUX esiste nell'UEFI, quindi c'è
  una via d'uscita se Linux non parte in dGPU.
- **Priorità bassa:** il desktop su Radeon con offload è la configurazione
  scelta, e in modalità solo dGPU l'RTD3 non conta.

## 6. cTGP, PPAB e Dynamic Boost

- Windows (`LENOVO_CAPABILITY_DATA_01`): cTGP `0x0202__00`, PPAB
  `0x0201__00`, Dynamic Boost `0x020B__00`. I valori ammessi sono **liste**
  in `LENOVO_DISCRETE_DATA`:

  | | Valori ammessi |
  |---|---|
  | cTGP | 50/60/80/90/100 W |
  | PPAB | 0/10/15 W |
  | Dynamic Boost | 0/10/15 W |
- Gli ID upstream coincidono con quelli Windows: `gpu_nv_ppab` 0x01,
  `gpu_nv_ctgp` 0x02, `gpu_temp` 0x03, `gpu_nv_cpu_boost` 0x0B (il più vicino
  al Dynamic Boost).
- La serie v14 legge solo min, max e passo da capdata01. **Non c'è nessun
  supporto per i valori discreti.** Ecco perché su Linux cTGP e PPAB hanno
  un intervallo non valido: si leggono (60 W, 15 W) ma non si scrivono.
- **Via proposta:**
  1. Leggere sul Legion il dump capdata in debugfs (patch 7/7 della v14) e
     decodificare dal BMOF il GUID e il layout di `LENOVO_DISCRETE_DATA`.
  2. **Upstream, la via pulita:** far leggere le liste discrete a
     lenovo-wmi-capdata ed esporre questi attributi come tipo `enumeration`
     con `possible_values` (formato standard della classe
     firmware-attributes). Il driver validerebbe la scrittura contro la
     lista.
  3. In alternativa, un attributo nel modulo proprio che chiama
     `SetFeatureValue` (metodo 18) su `LENOVO_OTHER_METHOD`, solo in Custom,
     solo con valori della lista, sempre con rilettura.
- Lato NVIDIA, su Linux il Dynamic Boost richiede anche il demone
  `nvidia-powerd`: controllare se è installato e attivo.

## 7. Architettura proposta

1. **Esplorazione in sola lettura** sul Legion (sezione 8). Niente
   scritture.
2. **Un solo modulo esterno** (nome provvisorio `ananke-legion-wmi`):
   - pacchetto akmod per Fedora, come akmod-nvidia;
   - match DMI esatto 83M0 e allowlist BIOS;
   - si lega solo al GUID Fan Method e invoca GameZone per GUID, senza
     toccare il binding di `lenovo-wmi-gamezone`;
   - attributi stretti e tipizzati: curva, winkey, touchpad, igpu_mode,
     gsync, overdrive solo se supportato;
   - le regole di sicurezza della curva stanno nel kernel, non solo nella UI.
3. **Il servizio hardware esistente** usa questi attributi con polkit e
   rilettura, come già fa per limiti e carica. Il modulo è opzionale: senza
   di lui l'app continua a funzionare, come richiede il PLAN (sezione C).
4. **Upstream in parallelo:**
   - Win key, touchpad e overdrive in gamezone;
   - valori discreti in capdata;
   - layout laptop nel driver Fan Method.

   Ogni parte accettata upstream si toglie dal modulo.
5. **Vincoli:**
   - Secure Boot oggi è disattivato; se lo si attiva, akmods firma con la
     chiave MOK locale;
   - con `kernel-cachyos` servono i suoi header (vedi la nota su
     `postinstall.sh` nella review della release 39).

## 8. Checklist per la prossima sessione sul Legion (sola lettura)

```bash
uname -r; cat /sys/class/dmi/id/bios_version
# Blocchi WMI presenti e driver legati
for d in /sys/bus/wmi/devices/*; do printf '%s %s\n' "${d##*/}" "$(basename "$(readlink "$d/driver" 2>/dev/null)")"; done
# BMOF -> MOF completo della macchina (bmf2mof dal progetto pali/bmfdec)
sudo cat /sys/bus/wmi/devices/05901221-D566-11D1-B2F0-00A0C90629A1*/bmof > bmof.bin
bmf2mof < bmof.bin > legion-83m0.mof
grep -nE 'class LENOVO_|WmiMethodId|guid' legion-83m0.mof
# Attributi firmware: GPU e potenza
ls /sys/class/firmware-attributes/lenovo-wmi-other/attributes/
for a in gpu_nv_ctgp gpu_nv_ppab gpu_nv_cpu_boost dgpu_enable gpu_mode; do
  echo "== $a"; grep -H . /sys/class/firmware-attributes/lenovo-wmi-other/attributes/$a/* 2>/dev/null; done
# Dump capdata (se il kernel ha la patch debugfs)
sudo find /sys/kernel/debug -maxdepth 2 -iname '*lenovo*'
# hwmon di lenovo-wmi-other
grep -H . /sys/class/hwmon/hwmon*/name
# Tabelle ACPI: dove stanno WMAA/WMAB
sudo acpidump -o acpi.dat && acpixtract -a acpi.dat && iasl -d *.dat && grep -nE 'Method \(WMA[A-F]' *.dsl
# Dynamic Boost lato NVIDIA
systemctl status nvidia-powerd; nvidia-smi -q -d POWER | head -40
```

Da annotare in STATUS:
- GUID e driver legato per GameZone, Fan Method, Other, capdata e discrete;
- ID dei metodi letti dal MOF della macchina, confrontati con la tabella
  della sezione 1;
- valori di `dgpu_enable` e `gpu_mode`.

## Fonti

- Kernel, lenovo-wmi-gamezone (MOF completo): https://kernel.org/doc/html/next/wmi/devices/lenovo-wmi-gamezone.html
- Kernel, lenovo-wmi-other: https://docs.kernel.org/wmi/devices/lenovo-wmi-other.html
- RFC Legion Go fan controls (driver Fan Method): https://ratatoskr.run/lkml/2026/08/17447214/t
- Serie HWMON per lenovo-wmi-other (Rong Zhang): https://ratatoskr.run/linux-hwmon/2026/01/3367990/t
- lenovo-wmi v14, attributi GPU, applicata: https://ratatoskr.run/lkml/2026/05/17003543/t
- lenovo-wmi v12 (storico della serie): https://ratatoskr.run/platform-driver-x86/2026/05/8992760/t
- LenovoLegionLinux, modelli compatibili: https://github.com/johnfanv2/LenovoLegionLinux/blob/main/docs/compatible-models.md
- LenovoLegionLinux, FEATURES_AND_TESTING (sezione 83M0): https://github.com/johnfanv2/LenovoLegionLinux/blob/main/docs/FEATURES_AND_TESTING.md
- LenovoLegionLinux #387 (83M0, RGCN32WW, chiusa senza risposta): https://github.com/johnfanv2/LenovoLegionLinux/issues/387
- LenovoLegionLinux PR #619 (binding GameZone e lenovo-wmi-gamezone): https://github.com/johnfanv2/LenovoLegionLinux/pull/619
- null-dev/lenovo-legion-wmi-dkms: https://github.com/null-dev/lenovo-legion-wmi-dkms/blob/master/lenovo-legion-wmi.c
- Lenovo-Legion-Control PR #6 (MUX via GSync): https://github.com/encomjp/Lenovo-Legion-Control/pull/6
- Lenovo Legion Toolkit, modalità GPU: https://github.com/BartoszCichecki/LenovoLegionToolkit/discussions/1150
- Arch forum, iGPU-only persistente su Linux: https://bbs.archlinux.org/viewtopic.php?id=306247
- Ananke Windows: `docs/hardware-83M0.md`, `docs/probe-report.txt`, `src/Hardware.cs` (branch main)
