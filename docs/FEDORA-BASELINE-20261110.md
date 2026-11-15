# Prima diagnosi reale — Fedora 45, 10 novembre 2026

Fonte: report utente `ananke-diagnostic-20261110-200638-270256.txt`, raccolto alle 20:06:35 UTC (21:06:35 Europe/Rome). Copia grezza privata in `reports/fedora-initial-20261110.txt`, esclusa da Git e dagli archivi sorgente. SHA256 `c6c0f422a5a8dbe9dc9c376d8e4a96dcc2a9f49ec9c0901bed1828a37171d219`.

Riscontro utente: le funzioni di base sembravano funzionare; sospensione e ripresa non provate. Non trasformare questa indicazione in una certificazione separata di Wi-Fi/audio/BT/controller.

## Riscontri

| Area | Evidenza | Conseguenza |
|---|---|---|
| OS | Fedora 45 KDE installata, Wayland; kernel 7.3.3-300.fc45; Plasma 6.8.2 | Prima baseline reale disponibile, non live |
| Hardware | Lenovo 83M0 / Legion 5 15AHP10, BIOS RGCN36WW | Modello e BIOS coincidono con il target |
| AMD | amdgpu su Radeon 780M | Driver associato; prestazioni e accelerazione da provare |
| NVIDIA | RTX 5060 10de:2d19 su nouveau, runtime active | Driver NVIDIA RPM Fusion non ancora installato; nessuna conclusione sull'autonomia da questa istantanea |
| Rete | mt7925e, r8169; btusb/btmtk e servizio bluetooth attivi | Driver individuati, non prova di stabilità/ripresa |
| Lenovo | gamezone, other, capdata, events, hotkey e ideapad caricati | Preferire le interfacce native; nessun bisogno dimostrato di moduli esterni |
| Profili | amd-pmf: low-power/balanced/performance; Lenovo: anche max-power/custom | Selezionare handler per nome, mai assumere platform-profile-0; coordinare futuro backend con TuneD |
| Ventole | lenovo_wmi_other: due letture 0 rpm, fan_max 4383; anche yogafan espone due letture 0 | Evitare duplicati; zero a CPU 41 °C è un'istantanea, non una prova di guasto; max non va convertito in ceiling della curva |
| CPU | PPT sostenuto 40–90, breve 45–100, picco 55–125, incremento 1 | Intervalli riportati dal driver, coerenti con i dati storici; scritture ancora non provate |
| GPU | gpu_nv_cpu_boost, gpu_nv_ctgp, gpu_nv_ppab: min/max/step 0 | Parametri non modificabili finché semantica/capability non sono chiarite; non imputare automaticamente l'assenza al driver NVIDIA |
| RGB | ITE 048d:c195 associato usbhid | Dispositivo Spectrum individuato; protocollo e scritture non collaudati |
| Display | eDP connesso/abilitato e modi 2560×1600; backlight AMD e ACPI | Le frequenze, HDR e VRR non compaiono in questo inventario; non dedurli da due righe 2560×1600 |
| Audio | ALC257 analogico playback/capture e HDMI | Endpoint presenti; qualità e routing da provare |
| Batteria | Alimentatore collegato, 97%, Full; 84,57 Wh full / 80 Wh design, 13 cicli | Rapporto circa 105,7% nominale, non batteria danneggiata né valore da usare come prova di calibrazione |
| Suspend | mem_sleep [s2idle]; disk esposto; solo 8 GiB zram nello schema riportato | Sospensione non testata; ibernazione non predisposta, presenza di disk non basta |
| Power manager | tuned e tuned-ppd attivi; nessun concorrente attivo rilevato | Conservare questa base |
| Secure Boot | disabled | Nessun enrollment necessario finché resta questo lo stato; script lo ricontrolla |
| Dischi | nvme1n1: EFI 600 MiB, boot ext4 2 GiB, Btrfs; nvme0n1: EFI/NTFS Windows | Coerente con installazione separata; senza mount/boot info non certifica quale ESP venga usata né l'indipendenza degli avvii |

## Errori che non indicano un guasto

- `lspci` segnala una label PCI non leggibile senza privilegi, ma termina con 0 ed elenca i dispositivi/driver.
- `modinfo nvidia` fallisce perché il driver non è installato; coerente con nouveau.
- `rpm -q` termina con 7 per i sette pacchetti richiesti assenti, tra cui Steam e NVIDIA; non è una transazione fallita.
- Le unità assenti restituiscono inactive/exit 4: non sono servizi necessariamente guasti.
- Due sensori secondari NVMe espongono un max grezzo implausibile (65261850); non usarlo come soglia termica. Le temperature input sono plausibili.

## Effetti sul progetto

La documentazione kernel descrive l'interfaccia aggregata come intersezione dei profili dei singoli handler: spiega perché il sistema comune ne mostra tre mentre Lenovo ne mostra cinque. [platform_profile](https://docs.kernel.org/userspace-api/sysfs-platform_profile.html).

Le modifiche ai parametri Lenovo richiedono la modalità Custom, ma non è stata attivata per questa raccolta. Intervalli zero in Balanced non dimostrano valori validi in Custom; non provare scritture per dedurli. [Gamezone](https://docs.kernel.org/wmi/devices/lenovo-wmi-gamezone.html), [Other Mode](https://docs.kernel.org/wmi/devices/lenovo-wmi-other.html).

Prossima fase: pacchetti base, NVIDIA stabile con verifica del modulo aperto e del kernel di avvio, reboot e report; Steam a seguire. Le curve, RGB, conservazione batteria e automazioni restano fuori dal post-install di base. UI da allineare al riferimento vincolante salvato, non ancora approvata come identica.
