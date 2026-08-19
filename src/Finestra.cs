// Finestra.cs - Project Ananke, disposizione del redesign approvato.
//
// Idea: meno riquadri e piu aria. Gli anelli non fluttuano piu nel vuoto ma
// stanno in una scheda unica insieme a memoria, disco e batteria; i due
// selettori sono affiancati con la loro etichetta sopra; in alto a destra una
// pastiglia che dice sempre profilo e giri.
//
// I testi a schermo sono in INGLESE, come nel tool HP: e la lingua del
// prodotto. I commenti restano in italiano.

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Management;
using System.Windows.Forms;

class Finestra : Form
{
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern uint GetDpiForWindow(IntPtr h);

    Panel barraLaterale, contenuto, pagPerf, pagRgb, pagGpu;
    Scheda schedaAnelli, schedaSensori, schedaGioco;
    Anello anelloCpu, anelloGpu;
    Riquadro riqRam, riqDisco, riqBatteria;
    Segmentato selProfilo, selVentole;
    RigaDato rigaCpu, rigaGpu, rigaVentole, rigaCtgp, rigaPpab;
    Interruttore intWinLock;
    Label titoloPagina, etProfilo, etVentole;
    Pastiglia pastiglia;
    Icona[] navigazione;
    Icona logo, iconaInfo;
    Timer orologio;

    // Pagina tastiera.
    Scheda schedaZone, schedaColore, schedaLuci;
    Segmentato selZona;
    Tessera[] zone = new Tessera[4];
    Tessera[] palette;
    Interruttore intLuci;
    Label etZona, etPreset;
    Timer dissolvenza;
    bool presetHw;
    int[] coloriNoti;
    bool nostraScrittura;

    // Pagina GPU.
    Scheda schedaMux, schedaNvidia;
    PictureBox marchioGpu;
    Segmentato selMux;
    Label notaMux;
    RigaDato rigaMuxOra, rigaGpuTemp, rigaGpuCarico, rigaGpuClock;

    static readonly int[] PALETTE = { 0xFF0000, 0xE6002E, 0xFF6600, 0xFFCC00, 0x00FF00,
                                      0x00FFA8, 0x00FFFF, 0x0066FF, 0x8000FF, 0xFFFFFF };
    // Il firmware e "FourZoneWithNumpad": le zone hanno un posto fisico
    // preciso sulla tastiera, chiamarle 1..4 costringerebbe a indovinare.
    static readonly string[] NOMI_ZONA = { "Left", "Center", "Right", "Numpad" };

    // Tela di riferimento in pixel LOGICI, non fisici. Il bozzetto era 1000
    // px, ma spalmarlo su 2560 px fisici ingigantiva tutto di 2,5 volte:
    // un applicazione nativa disegna a dimensione fissa e lascia il resto
    // come margine, non stira il contenuto per riempire lo schermo.
    const float RIF_L = 1000f, RIF_A = 640f;

    public Finestra(bool nascosto)
    {
        partiNascosto = nascosto;
        Text = "Project Ananke";
        BackColor = Tema.Sfondo;
        ForeColor = Tema.Testo;
        Font = Tema.Normale(9.5f);
        // NON AutoScaleMode.Dpi: la finestra e gia consapevole del DPI e riceve
        // i pixel fisici, quindi lasciare che WinForms scali di suo
        // moltiplicava una seconda volta. Le dimensioni le calcolo io.
        AutoScaleMode = AutoScaleMode.None;
        MinimumSize = new Size(940, 640);
        WindowState = FormWindowState.Maximized;
        try { Icon = Risorse.Icona(); } catch { }
        // Barra del titolo scura e angoli arrotondati: sono i due attributi
        // DWM che usano le app di sistema di Windows 11. Senza il primo la
        // barra resta bianca e stona con tutto il resto.
        HandleCreated += delegate
        {
            int scuro = 1;
            DwmSetWindowAttribute(Handle, 20, ref scuro, sizeof(int));
            int angoli = 2;
            DwmSetWindowAttribute(Handle, 33, ref angoli, sizeof(int));
            RegistraScorciatoie();
        };

        // I tasti 1/2/3 cambiano pagina, con o senza Ctrl. Senza modificatore
        // perche l unico modo di guidare l app da fuori e PostMessage, che
        // consegna il tasto ma non lo stato di Ctrl; e qui dentro non c e un
        // solo campo di testo, quindi una cifra non serve ad altro.
        KeyPreview = true;
        KeyDown += delegate(object s, KeyEventArgs e)
        {
            if (e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D3)
            { Mostra(e.KeyCode - Keys.D1); e.Handled = true; }
        };


        CostruisciBarraLaterale();
        contenuto = new Panel { Dock = DockStyle.Fill, BackColor = Tema.Sfondo };
        Controls.Add(contenuto);
        Controls.Add(barraLaterale);

        titoloPagina = new Label { Text = "Performance", ForeColor = Tema.Testo, AutoSize = true,
                                   Font = new Font("Segoe UI", 15f, FontStyle.Bold) };
        pastiglia = new Pastiglia();
        contenuto.Controls.Add(titoloPagina);
        contenuto.Controls.Add(pastiglia);

        pagPerf = CostruisciPerformance();
        pagRgb  = CostruisciTastiera();
        pagGpu  = CostruisciGpu();
        foreach (var p in new[] { pagPerf, pagRgb, pagGpu }) contenuto.Controls.Add(p);
        Mostra(0);

        contenuto.Resize += delegate { Disponi(); };
        Shown += delegate { TemaSistema.Rileggi(); ApplicaTema(); Disponi(); };
        DpiChanged += delegate { Disponi(); };
        Disponi();

        CostruisciVassoio();
        // Cliccando la X l app non muore: resta nel vassoio, altrimenti
        // sparirebbero scorciatoie e notifiche. Si chiude dal menu del
        // vassoio, come qualunque strumento di questo tipo.
        FormClosing += delegate(object s, FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; NascondiInVassoio(); }
        };
        Resize += delegate { if (WindowState == FormWindowState.Minimized) NascondiInVassoio(); };
        AscoltaTastiOmen();

        orologio = new Timer { Interval = 1000 };
        orologio.Tick += delegate { Campiona(); };
        orologio.Start();
        Campiona();
    }

    void CostruisciBarraLaterale()
    {
        barraLaterale = new Panel { Dock = DockStyle.Left, Width = 64, BackColor = Tema.Barra };
        string[] icone = { "performance", "keyboard", "gpu" };
        navigazione = new Icona[icone.Length];
        for (int i = 0; i < icone.Length; i++)
        {
            int indice = i;
            var b = new Icona();
            try { b.Img = Image.FromFile(Risorse.File("icons", icone[i] + ".png")); }
            catch { }
            b.Click += delegate { Mostra(indice); };
            navigazione[i] = b;
            barraLaterale.Controls.Add(b);
        }
        // Il marchio in cima sta in una tessera come le voci: nel riferimento
        // e lo stesso quadrato arrotondato, solo sempre acceso.
        logo = new Icona { Attiva = true, Cursor = Cursors.Default };
        try { logo.Img = Image.FromFile(Risorse.File("omenlogo.png")); } catch { }
        barraLaterale.Controls.Add(logo);

        // In fondo, staccata: la scheda tecnica della macchina.
        iconaInfo = new Icona();
        iconaInfo.Click += delegate
        {
            MessageBox.Show(Impostazioni.DescrizioneSistema()
                            + "\n\nProject Ananke " + Versione.Numero + " \u2014 Organon theion pros to panton kratein",
                            "Project Ananke", MessageBoxButtons.OK, MessageBoxIcon.Information);
        };
        barraLaterale.Controls.Add(iconaInfo);
    }

    void Mostra(int indice)
    {
        var pagine = new[] { pagPerf, pagRgb, pagGpu };
        for (int i = 0; i < pagine.Length; i++)
        {
            if (pagine[i] != null) pagine[i].Visible = (i == indice);
            navigazione[i].Attiva = (i == indice);
            navigazione[i].Invalidate();
        }
        if (titoloPagina != null) titoloPagina.Text = new[] { "Performance", "Keyboard", "Graphics" }[indice];
        // Entrando in una pagina i suoi valori si leggono subito, senza
        // aspettare il giro del timer: sarebbe un secondo di caselle vuote.
        if (indice != 0 && orologio != null) Campiona();
        // Entrando nella pagina tastiera le zone si accendono in dissolvenza:
        // e l unico momento in cui un animazione serve a qualcosa, fa vedere
        // subito che colori sono in uso.
        if (indice == 1) IntroZone();
    }

    Panel CostruisciPerformance()
    {
        var p = new Panel { BackColor = Tema.Sfondo };

        schedaAnelli = new Scheda();
        anelloCpu = new Anello { Etichetta = "CPU", Accento = Tema.Viola };
        anelloGpu = new Anello { Etichetta = "GPU", Accento = Tema.Magenta };
        riqRam      = new Riquadro { Etichetta = "Memory",  Colore = Tema.Ciano };
        riqDisco    = new Riquadro { Etichetta = "Storage", Colore = Tema.Viola };
        riqBatteria = new Riquadro { Etichetta = "Battery", Colore = Tema.Verde };
        foreach (Control c in new Control[] { anelloCpu, anelloGpu, riqRam, riqDisco, riqBatteria })
            schedaAnelli.Controls.Add(c);
        p.Controls.Add(schedaAnelli);

        etProfilo = new Label { Text = "PERFORMANCE MODE", ForeColor = Tema.Tenue, AutoSize = true, Font = Tema.Titolo(8f) };
        selProfilo = new Segmentato { Voci = new[] { "Quiet", "Balanced", "Performance" }, Selezionato = 1 };
        selProfilo.Scelto += delegate(object s, int i) { ImpostaProfilo(i); };
        etVentole = new Label { Text = "FANS", ForeColor = Tema.Tenue, AutoSize = true, Font = Tema.Titolo(8f) };
        // "Custom" non c'e: le curve richiedono di scrivere sull'EC, che su
        // Windows vorrebbe un driver kernel.
        selVentole = new Segmentato { Voci = new[] { "Auto", "Performance", "Max" }, Selezionato = 0 };
        selVentole.Scelto += delegate(object s, int i)
        {
            if (i == 2) Wmi.MaxFan(true);
            else { Wmi.MaxFan(false); Wmi.Profilo(i == 1 ? (byte)0x31 : (byte)0x30); }
        };
        foreach (Control c in new Control[] { etProfilo, selProfilo, etVentole, selVentole }) p.Controls.Add(c);

        schedaSensori = new Scheda { Titolo = "SENSORS" };
        rigaCpu     = new RigaDato { Nome = "CPU" };
        rigaGpu     = new RigaDato { Nome = "GPU" };
        rigaVentole = new RigaDato { Nome = "Fans", Separatore = false };
        foreach (Control c in new Control[] { rigaCpu, rigaGpu, rigaVentole }) schedaSensori.Controls.Add(c);

        // Il blocco del tasto Windows e l'unica voce di questa scheda su cui
        // si puo agire, quindi e una levetta e non una riga di sola lettura.
        schedaGioco = new Scheda { Titolo = "GAMING" };
        // Solo indicatore: lo accende e spegne Fn+F10, l EC non accetta
        // scritture da qui. Vedi la nota in Hardware.cs.
        intWinLock = new Interruttore { Nome = "Windows key lock (Fn+F10)", SoloLettura = true,
                                        Cursor = Cursors.Default };
        rigaCtgp    = new RigaDato { Nome = "cTGP boost" };
        rigaPpab    = new RigaDato { Nome = "PPAB dynamic boost", Separatore = false };
        foreach (Control c in new Control[] { intWinLock, rigaCtgp, rigaPpab }) schedaGioco.Controls.Add(c);

        p.Controls.Add(schedaSensori); p.Controls.Add(schedaGioco);
        return p;
    }

    // Pagina tastiera: quattro zone vere, non un colore unico. La tabella
    // colori del BIOS le tiene separate, sprecarle era un peccato.
    Panel CostruisciTastiera()
    {
        var p = new Panel { BackColor = Tema.Sfondo, Visible = false };

        etZona = new Label { Text = "APPLY TO", ForeColor = Tema.Tenue, AutoSize = true, Font = Tema.Titolo(8f) };
        selZona = new Segmentato { Voci = new[] { "All zones", "Left", "Center", "Right", "Numpad" }, Selezionato = 0 };
        selZona.Scelto += delegate { AggiornaZone(true); };
        p.Controls.Add(etZona); p.Controls.Add(selZona);

        schedaZone = new Scheda { Titolo = "ZONES" };
        for (int i = 0; i < 4; i++)
        {
            int z = i;
            zone[i] = new Tessera { Sotto = NOMI_ZONA[i], Colore = Tema.Traccia };
            // Cliccare la zona la sceglie come bersaglio: e il gesto che viene
            // naturale prima ancora di accorgersi del selettore sopra.
            zone[i].Click += delegate { selZona.Selezionato = z + 1; selZona.Invalidate(); AggiornaZone(true); };
            schedaZone.Controls.Add(zone[i]);
        }
        etPreset = new Label { Text = "HARDWARE PRESET IN USE", ForeColor = Tema.Ambra,
                               AutoSize = false, TextAlign = ContentAlignment.MiddleRight, Visible = false };
        schedaZone.Controls.Add(etPreset);
        p.Controls.Add(schedaZone);

        // Un solo timer per le quattro dissolvenze, e si ferma da solo appena
        // hanno finito: a riposo non deve restare nessuna sveglia accesa.
        dissolvenza = new Timer { Interval = 33 };
        dissolvenza.Tick += delegate
        {
            bool vive = false;
            foreach (var t in zone) { t.Passo(); if (t.InCorso) vive = true; }
            if (!vive) dissolvenza.Stop();
        };

        schedaColore = new Scheda { Titolo = "COLOR" };
        palette = new Tessera[PALETTE.Length];
        for (int i = 0; i < PALETTE.Length; i++)
        {
            int rgb = PALETTE[i];
            palette[i] = new Tessera { Colore = Color.FromArgb((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255) };
            palette[i].Click += delegate
            {
                if (selZona.Selezionato <= 0) Wmi.Colore(rgb);
                else Wmi.ColoreZona(selZona.Selezionato - 1, rgb);
                intLuci.Imposta(true);
                // Da qui in poi comanda di nuovo l app, non il firmware.
                nostraScrittura = true; presetHw = false; etPreset.Visible = false;
                AggiornaZone(true);
            };
            schedaColore.Controls.Add(palette[i]);
        }
        p.Controls.Add(schedaColore);

        schedaLuci = new Scheda { Titolo = "BACKLIGHT" };
        intLuci = new Interruttore { Nome = "Keyboard backlight", Separatore = false };
        intLuci.Cambiato += delegate(object s, bool v) { Wmi.Luci(v); };
        schedaLuci.Controls.Add(intLuci);
        p.Controls.Add(schedaLuci);
        return p;
    }

    Panel CostruisciGpu()
    {
        var p = new Panel { BackColor = Tema.Sfondo, Visible = false };

        schedaMux = new Scheda { Titolo = "GRAPHICS MODE" };
        selMux = new Segmentato { Voci = new[] { "Hybrid", "Discrete" }, Selezionato = -1 };
        selMux.Scelto += delegate(object s, int i) { CambiaMux(i == 1); };
        rigaMuxOra = new RigaDato { Nome = "Driving the display", Separatore = false };
        // Il marchio di chi sta pilotando lo schermo: in ibrida e la Radeon
        // integrata, in discreta la RTX. Un logo si riconosce prima di
        // leggere la riga.
        marchioGpu = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom, Visible = false };
        notaMux = new Label
        {
            ForeColor = Tema.Tenue, AutoSize = false,
            Text = "Switching requires a restart. The BIOS cannot report the current setting, "
                 + "so it is inferred from which adapter is driving the display."
        };
        schedaMux.Controls.Add(marchioGpu);
        schedaMux.Controls.Add(selMux); schedaMux.Controls.Add(rigaMuxOra); schedaMux.Controls.Add(notaMux);
        p.Controls.Add(schedaMux);

        schedaNvidia = new Scheda { Titolo = "DISCRETE GPU" };
        rigaGpuTemp   = new RigaDato { Nome = "Temperature" };
        rigaGpuCarico = new RigaDato { Nome = "Load" };
        rigaGpuClock  = new RigaDato { Nome = "Core clock", Separatore = false };
        foreach (Control c in new Control[] { rigaGpuTemp, rigaGpuCarico, rigaGpuClock })
            schedaNvidia.Controls.Add(c);
        p.Controls.Add(schedaNvidia);
        return p;
    }

    void Disponi()
    {
        // Due fattori distinti, ed e qui che sbagliavo: le posizioni sono in
        // pixel fisici e vanno scalate con s, ma i font sono in PUNTI e i
        // punti crescono gia da soli col DPI. Usare s anche per loro voleva
        // dire raddoppiare due volte: da cui l aspetto ultra ingrandito.
        // Il DPI vero lo chiedo alla finestra: DeviceDpi di WinForms riporta
        // 96 anche quando si disegna a 192, ed e quello che mi aveva fatto
        // sbagliare due volte.
        float dpi = 1f;
        try { if (IsHandleCreated) dpi = Math.Max(1f, GetDpiForWindow(Handle) / 96f); } catch { }
        // La tela non resta a dimensione fissa in mezzo al vuoto: si ingrandisce
        // fino a riempire la finestra mantenendo le proporzioni del bozzetto,
        // che e come e disegnato il riferimento.
        // NESSUN pavimento legato al DPI: mettendolo, su una finestra piccola
        // la tela restava piu grande della finestra e il contenuto usciva dai
        // bordi - tagliato, esattamente quello che non deve succedere. Che
        // resti leggibile lo garantisce la dimensione minima qui sotto, non
        // una scala che ignora lo spazio disponibile.
        float s = Math.Min(ClientSize.Width / RIF_L, ClientSize.Height / RIF_A);
        if (s < 0.5f) s = 0.5f;

        // La finestra non puo rimpicciolirsi sotto poco piu di meta bozzetto,
        // e il limite cresce col DPI: 940 px fissi su uno schermo al 200%
        // erano meno di mezza tela.
        var minimo = new Size((int)(RIF_L * dpi * 0.58f), (int)(RIF_A * dpi * 0.58f));
        if (MinimumSize != minimo) MinimumSize = minimo;
        float sf = s;
        Func<float, int> S = delegate(float v) { return (int)Math.Round(v * s); };

        // Anche la barra laterale scala: restando a 64 px fisici al 200% era
        // la meta di quello che doveva essere, e le icone dentro pure.
        DisponiBarra(S, sf);

        int W = contenuto.ClientSize.Width, H = contenuto.ClientSize.Height;
        int dx = Math.Max(0, (W - S(RIF_L - 64)) / 2);
        int dy = Math.Max(0, (H - S(RIF_A)) / 2);
        Func<float, int> X = delegate(float v) { return dx + S(v - 64); };
        Func<float, int> Y = delegate(float v) { return dy + S(v); };

        foreach (var p in new[] { pagPerf, pagRgb, pagGpu })
            if (p != null) p.SetBounds(0, 0, W, H);

        titoloPagina.Font = Car.B(21f * sf);
        titoloPagina.Location = new Point(X(92), Y(28));
        pastiglia.Scala = sf;
        pastiglia.SetBounds(X(806), Y(24), S(166), S(30));

        if (schedaAnelli == null) return;

        schedaAnelli.SetBounds(X(92), Y(72), S(880), S(230));
        int lato = S(186);
        anelloCpu.SetBounds(S(46), S(21), lato, lato);
        anelloGpu.SetBounds(S(314), S(21), lato, lato);
        // Le tre tessere stanno centrate sull altezza della scheda come nel
        // riferimento, non appese in alto.
        int lr = S(316), hr = S(50);
        riqRam.SetBounds(S(536), S(52), lr, hr);
        riqDisco.SetBounds(S(536), S(111), lr, hr);
        riqBatteria.SetBounds(S(536), S(170), lr, hr);
        foreach (var r in new[] { riqRam, riqDisco, riqBatteria }) r.Scala = sf;
        anelloCpu.Scala = anelloGpu.Scala = sf;

        etProfilo.Font = etVentole.Font = Car.F(11f * sf);
        etProfilo.Location = new Point(X(92), Y(328));
        selProfilo.SetBounds(X(92), Y(350), S(420), S(44));
        selProfilo.Raggio = S(22); selProfilo.Scala = sf;
        etVentole.Location = new Point(X(552), Y(328));
        selVentole.SetBounds(X(552), Y(350), S(420), S(44));
        selVentole.Raggio = S(22); selVentole.Scala = sf;

        int ls = S(420), hs = S(196);
        schedaSensori.SetBounds(X(92), Y(418), ls, hs);
        schedaGioco.SetBounds(X(552), Y(418), ls, hs);
        int lrig = ls - S(40), hrig = S(42);
        for (int i = 0; i < 3; i++)
        {
            new Control[] { rigaCpu, rigaGpu, rigaVentole }[i].SetBounds(S(20), S(48) + i * hrig, lrig, hrig);
            new Control[] { intWinLock, rigaCtgp, rigaPpab }[i].SetBounds(S(20), S(48) + i * hrig, lrig, hrig);
        }
        foreach (var r in new[] { rigaCpu, rigaGpu, rigaVentole, rigaCtgp, rigaPpab }) r.Scala = sf;
        intWinLock.Scala = sf;
        schedaSensori.Scala = schedaGioco.Scala = schedaAnelli.Scala = sf;

        DisponiTastiera(S, X, Y, sf);
        DisponiGpu(S, X, Y, sf);
    }

    void DisponiBarra(Func<float, int> S, float sf)
    {
        int l = S(64);
        if (barraLaterale.Width != l) barraLaterale.Width = l;
        int t = S(32);                       // lato della tessera
        logo.SetBounds(S(16), S(18), t, t);
        logo.Scala = sf;
        for (int i = 0; i < navigazione.Length; i++)
        {
            navigazione[i].SetBounds(S(16), S(88) + i * S(48), t, t);
            navigazione[i].Scala = sf;
        }
        // La voce in fondo sta ancorata al fondo, non a 584 px dal soffitto:
        // la finestra e piu alta della tela e restava a meta strada.
        iconaInfo.SetBounds(S(16), Math.Max(S(120), barraLaterale.Height - S(56)), t, t);
        iconaInfo.Scala = sf;
    }

    // Le altre due pagine avevano coordinate fisse scritte a mano: al 200%
    // finivano schiacciate in alto a sinistra, grandi la meta del resto.
    // Ora passano dalla stessa scala della pagina Performance.
    void DisponiTastiera(Func<float, int> S, Func<float, int> X, Func<float, int> Y, float sf)
    {
        if (schedaZone == null) return;

        etZona.Font = Car.F(11f * sf);
        etZona.Location = new Point(X(92), Y(78));
        selZona.SetBounds(X(92), Y(100), S(600), S(44));
        selZona.Raggio = S(22); selZona.Scala = sf;

        schedaZone.SetBounds(X(92), Y(166), S(880), S(150));
        etPreset.Font = Car.F(11f * sf);
        etPreset.SetBounds(S(560), S(8), S(300), S(20));
        int lz = S(190), hz = S(88);
        for (int i = 0; i < 4; i++)
        {
            zone[i].SetBounds(S(40) + i * S(212), S(44), lz, hz);
            zone[i].Scala = sf;
        }

        schedaColore.SetBounds(X(92), Y(332), S(880), S(140));
        int lt = S(64);
        for (int i = 0; i < palette.Length; i++)
        {
            palette[i].SetBounds(S(40) + i * S(80), S(50), lt, lt);
            palette[i].Scala = sf;
        }

        schedaLuci.SetBounds(X(92), Y(488), S(880), S(100));
        intLuci.SetBounds(S(20), S(44), S(840), S(42));
        intLuci.Scala = sf;
        schedaZone.Scala = schedaColore.Scala = schedaLuci.Scala = sf;
    }

    void DisponiGpu(Func<float, int> S, Func<float, int> X, Func<float, int> Y, float sf)
    {
        if (schedaMux == null) return;

        schedaMux.SetBounds(X(92), Y(72), S(880), S(230));
        selMux.SetBounds(S(40), S(52), S(420), S(44));
        selMux.Raggio = S(22); selMux.Scala = sf;
        // Il marchio sta in alto a destra nella scheda, all altezza del
        // selettore: e un'etichetta di stato, non un pulsante.
        marchioGpu.SetBounds(S(776), S(48), S(52), S(52));
        rigaMuxOra.SetBounds(S(40), S(112), S(800), S(42));
        rigaMuxOra.Scala = sf;
        notaMux.Font = Car.F(12f * sf);
        notaMux.SetBounds(S(40), S(162), S(800), S(56));

        schedaNvidia.SetBounds(X(92), Y(322), S(880), S(196));
        int lrig = S(840), hrig = S(42);
        var righe = new[] { rigaGpuTemp, rigaGpuCarico, rigaGpuClock };
        for (int i = 0; i < righe.Length; i++)
        {
            righe[i].SetBounds(S(20), S(48) + i * hrig, lrig, hrig);
            righe[i].Scala = sf;
        }
        schedaMux.Scala = schedaNvidia.Scala = sf;
    }

    void CambiaMux(bool discreta)
    {
        var r = MessageBox.Show(
            "Switch to " + (discreta ? "Discrete (RTX 5060 only)" : "Hybrid (Radeon + RTX)") + "?\n\n"
            + "A restart is required.", "Project Ananke", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning);
        if (r == DialogResult.OK) Wmi.Mux(discreta);
        // Annullando, il selettore deve tornare dov'era: lasciarlo sulla voce
        // appena toccata direbbe che la modalita e cambiata, e non lo e.
        else { selMux.Selezionato = MuxStato.Attuale(); selMux.Invalidate(); }
    }

    static Color ColoreTemp(double t)
    {
        return t >= 85 ? Color.FromArgb(248, 113, 113)
             : t >= 70 ? Tema.Ambra : Tema.Ciano;
    }

    // I colori delle zone si rileggono dal BIOS, ma non a ogni giro: e una
    // chiamata WMI e la tastiera cambia solo quando la cambio io. Nel giro
    // normale la lettura la fa il thread di fondo; questa versione serve
    // subito dopo un click, dove aspettare cinque secondi sarebbe assurdo.
    DateTime ultimeZone = DateTime.MinValue;
    void AggiornaZone(bool subito)
    {
        if (!subito && (DateTime.UtcNow - ultimeZone).TotalSeconds < 5) return;
        ultimeZone = DateTime.UtcNow;
        DipingiZone(Wmi.Zone());
    }

    void DipingiZone(int[] z)
    {
        if (z == null || z.Length != 4)
        {
            for (int i = 0; i < 4; i++)
            { zone[i].Selezionata = (selZona.Selezionato == i + 1); zone[i].Invalidate(); }
            return;
        }

        bool cambiato = false;
        if (coloriNoti != null)
            for (int i = 0; i < 4; i++) if (coloriNoti[i] != z[i]) cambiato = true;
        // Colori che si muovono senza che li abbia scritti io vogliono dire una
        // cosa sola: sta comandando il firmware, cioe i preset di Fn+Spazio.
        // Inseguirli con una dissolvenza ogni cinque secondi produrrebbe
        // un'animazione finta e sempre in ritardo, quindi le tessere si
        // fermano sull'ultima lettura e si dice chi comanda.
        bool entraOra = cambiato && !nostraScrittura && !presetHw;
        if (entraOra) presetHw = true;
        nostraScrittura = false;
        coloriNoti = z;
        etPreset.Visible = presetHw;

        for (int i = 0; i < 4; i++)
        {
            zone[i].Selezionata = (selZona.Selezionato == i + 1);
            if (presetHw && !entraOra) { zone[i].Invalidate(); continue; }
            var c = Color.FromArgb((z[i] >> 16) & 255, (z[i] >> 8) & 255, z[i] & 255);
            if (presetHw) zone[i].ImpostaSubito(c);
            else zone[i].Dissolvi(c, i * 80);      // sfalsate: si legge da sinistra a destra
        }
        if (!presetHw) dissolvenza.Start();
    }

    // Le tessere partono spente e si accendono: mezzo secondo, una volta sola,
    // all'ingresso nella pagina.
    void IntroZone()
    {
        if (presetHw) { etPreset.Visible = true; return; }
        foreach (var t in zone) t.ImpostaSubito(Tema.Traccia);
        AggiornaZone(true);
    }
    // Tutto quello che si legge in un giro. Esiste perche la raccolta non
    // avviene piu sul thread grafico: la CLI di Ryzen Master e un processo
    // esterno e l attesa bloccava la finestra per interi secondi - da fuori
    // sembrava che l app non ridisegnasse le icone e non aggiornasse i valori.
    class Letture
    {
        public int[] Ventole;
        public double[] Gpu, Ram, Disco, Batteria;
        public double TempCpu, CaricoCpu, MhzCpu, CaricoGpuWin, RamTotale;
        public byte[] ModiGpu;
        public bool MaxFan, Luci;
        public string Profilo = "balanced";
        public int Mux = -1;
        public int[] Zone;
        public bool VuoiRgb, VuoiGpu;
    }

    bool inLettura;

    void Campiona()
    {
        if (inLettura) return;
        inLettura = true;

        // Cosa serve lo decide il thread grafico, prima di partire: leggere
        // Visible da un altro thread non si fa.
        bool rgb = pagRgb != null && pagRgb.Visible;
        bool grafica = pagGpu != null && pagGpu.Visible;
        bool zoneOra = rgb && (DateTime.UtcNow - ultimeZone).TotalSeconds >= 5;
        if (zoneOra) ultimeZone = DateTime.UtcNow;

        System.Threading.ThreadPool.QueueUserWorkItem(delegate
        {
            var d = new Letture { VuoiRgb = rgb, VuoiGpu = grafica };
            try
            {
                d.Ventole = Wmi.Ventole();
                d.Gpu = Nvml.Leggi();
                d.Ram = Sistema.Ram();
                d.Disco = Sistema.Disco();
                d.Batteria = Sistema.Batteria();
                d.RamTotale = Sistema.RamInstallata();
                d.TempCpu = Ryzen.Temperatura();
                d.CaricoCpu = Sistema.CpuCarico();
                d.MhzCpu = Sistema.CpuMhz();
                d.CaricoGpuWin = GpuWin.CaricoTotale();
                d.ModiGpu = Wmi.ModiGpu();
                d.MaxFan = Wmi.MaxFan();
                d.Profilo = Impostazioni.LeggiProfilo();
                if (rgb) { d.Luci = Wmi.LuciAccese(); if (zoneOra) d.Zone = Wmi.Zone(); }
                if (grafica) d.Mux = MuxStato.Attuale();
            }
            catch { }
            try { BeginInvoke((MethodInvoker)delegate { Applica(d); }); }
            catch { inLettura = false; }
        });
    }

    void Applica(Letture d)
    {
        try
        {
            double[] gpu = d.Gpu;
            int[] v = d.Ventole;

            anelloCpu.Aggiorna(d.CaricoCpu, d.TempCpu, (d.MhzCpu / 1000.0).ToString("0.00") + " GHz");
            double nv = gpu != null ? gpu[1] : 0;
            anelloGpu.Aggiorna(nv >= 1 ? nv : Math.Max(nv, d.CaricoGpuWin),
                               gpu != null ? gpu[0] : 0,
                               gpu != null ? (gpu[2] / 1000.0).ToString("0.00") + " GHz" : "");

            // Il totale e la RAM INSTALLATA, non quella visibile al sistema:
            // 32 GB tondi invece di 31,3, perche il resto se lo riserva
            // l hardware e vederlo sparire dal totale sembra un errore.
            double ramTot = d.RamTotale > 0 ? d.RamTotale : d.Ram[1];
            riqRam.Aggiorna(string.Format("{0:N1} / {1:N0} GB", d.Ram[0] / 1073741824.0, ramTot / 1073741824.0),
                            d.Ram[1] > 0 ? d.Ram[0] / d.Ram[1] : 0);
            riqDisco.Aggiorna(string.Format("{0:N0} / {1:N0} GB", d.Disco[0] / 1073741824.0, d.Disco[1] / 1073741824.0),
                              d.Disco[1] > 0 ? d.Disco[0] / d.Disco[1] : 0);
            riqBatteria.Aggiorna(string.Format("{0:N0}% \u00b7 {1}", d.Batteria[0],
                                               d.Batteria[1] == 1 ? "plugged in" : "on battery"),
                                 d.Batteria[0] / 100.0);

            rigaCpu.Aggiorna(d.TempCpu > 0 ? (int)Math.Round(d.TempCpu) + "\u00b0C" : "--", ColoreTemp(d.TempCpu));
            rigaGpu.Aggiorna(gpu != null ? (int)Math.Round(gpu[0]) + "\u00b0C" : "--",
                             ColoreTemp(gpu != null ? gpu[0] : 0));
            rigaVentole.Aggiorna(v != null ? (v[0] * 100) + " / " + (v[1] * 100) : "--", Tema.Testo);

            byte[] gm = d.ModiGpu;
            rigaCtgp.Aggiorna(gm != null && gm[0] != 0 ? "on" : "off",
                              gm != null && gm[0] != 0 ? Tema.Verde : Tema.Tenue);
            rigaPpab.Aggiorna(gm != null && gm[1] != 0 ? "on" : "off",
                              gm != null && gm[1] != 0 ? Tema.Verde : Tema.Tenue);
            intWinLock.Imposta(bloccoWin);

            string prof = d.Profilo;
            string nomeProf = prof == "quiet" ? "Quiet" : prof == "performance" ? "Performance" : "Balanced";
            int indiceProf = prof == "quiet" ? 0 : prof == "performance" ? 2 : 1;
            rigaStato = nomeProf + (v != null ? " \u00b7 " + (v[0] * 100) + " rpm" : "");
            // Nel pannellino il profilo lo dicono gia i tre pulsanti: nella
            // pastiglia ci stanno solo i giri, altrimenti il testo va a capo.
            rigaRpm = v != null ? (v[0] * 100) + " rpm" : "";
            pastiglia.Aggiorna(rigaStato);
            if (vassoio != null) vassoio.Text = "Ananke \u00b7 " + rigaStato;
            if (widget != null) widget.Aggiorna(indiceProf, rigaRpm);

            int atteso = d.MaxFan ? 2 : (prof == "performance" ? 1 : 0);
            if (selVentole.Selezionato != atteso) { selVentole.Selezionato = atteso; selVentole.Invalidate(); }
            int ip = prof == "quiet" ? 0 : prof == "performance" ? 2 : 1;
            if (selProfilo.Selezionato != ip) { selProfilo.Selezionato = ip; selProfilo.Invalidate(); }

            if (d.VuoiRgb)
            {
                intLuci.Imposta(d.Luci);
                if (d.Zone != null) DipingiZone(d.Zone);
            }
            if (d.VuoiGpu)
            {
                int m = d.Mux;
                if (m >= 0 && selMux.Selezionato != m) { selMux.Selezionato = m; selMux.Invalidate(); }
                rigaMuxOra.Aggiorna(m == 1 ? "RTX 5060" : m == 0 ? "Radeon (hybrid)" : "--", Tema.Testo);
                MostraMarchioGpu(m);
                rigaGpuTemp.Aggiorna(gpu != null ? (int)Math.Round(gpu[0]) + "\u00b0C" : "--",
                                     ColoreTemp(gpu != null ? gpu[0] : 0));
                rigaGpuCarico.Aggiorna(gpu != null ? (int)Math.Round(gpu[1]) + "%" : "--", Tema.Testo);
                rigaGpuClock.Aggiorna(gpu != null ? (gpu[2] / 1000.0).ToString("0.00") + " GHz" : "--", Tema.Testo);
            }
        }
        catch { }
        finally { inLettura = false; }
    }

    // ---------------------------------------------------------------- vassoio,
    // scorciatoie, notifica e pannellino rapido.

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool UnregisterHotKey(IntPtr h, int id);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    static extern bool SetProcessWorkingSetSize(IntPtr h, IntPtr min, IntPtr max);

    const int SCORCIATOIA_PROFILO = 1, SCORCIATOIA_WIDGET = 2;
    static readonly string[] CHIAVI = { "quiet", "balanced", "performance" };
    static readonly string[] NOMI   = { "Quiet", "Balanced", "Performance" };

    NotifyIcon vassoio;
    ToolStripMenuItem vociAvvio;
    Widget widget;
    string rigaStato = "", rigaRpm = "";
    // Sveglia lenta che rende al sistema le pagine di lavoro finche la
    // finestra e via: un solo giro di trim all uscita non basta, WinForms
    // continua ad allocare per qualche secondo dopo che si nasconde.
    Timer risparmio;

    void CostruisciVassoio()
    {
        vassoio = new NotifyIcon { Text = "Project Ananke", Visible = true };
        // Senza icona il vassoio mostrerebbe uno spazio vuoto cliccabile.
        vassoio.Icon = Risorse.Icona();
        if (vassoio.Icon == null) vassoio.Icon = SystemIcons.Application;

        var menu = new ContextMenuStrip
        {
            Renderer = new MenuModerno(),
            BackColor = Tema.Scheda,
            ForeColor = Tema.Testo,
            ShowImageMargin = false,
            Font = new Font("Segoe UI", 10f),
            Padding = new Padding(4)
        };
        // Angoli tondi: il menu di serie e uno spigolo vivo, e accanto alle
        // finestre di Windows 11 si vede subito che stona.
        menu.Opened += delegate
        {
            try
            {
                using (var perc = Tema.Arrotonda(new Rectangle(0, 0, menu.Width, menu.Height), 8))
                    menu.Region = new Region(perc);
            }
            catch { }
        };
        menu.Items.Add("Open Project Ananke", null, delegate { MostraFinestra(); });
        menu.Items.Add("Quick panel", null, delegate { ApriWidget(); });
        menu.Items.Add(new ToolStripSeparator());
        for (int i = 0; i < 3; i++)
        {
            int p = i;
            var voce = new ToolStripMenuItem(NOMI[i], null, delegate { ImpostaProfilo(p); });
            voce.Padding = new Padding(6, 3, 6, 3);
            menu.Items.Add(voce);
        }
        menu.Items.Add(new ToolStripSeparator());
        // L'avvio con Windows resta una scelta, non un fatto compiuto: la voce
        // mostra com'e adesso e la si spunta o si toglie da qui.
        vociAvvio = new ToolStripMenuItem("Start with Windows");
        vociAvvio.Click += delegate
        {
            bool nuovo = !vociAvvio.Checked;
            Avvio.Imposta(nuovo);
            vociAvvio.Checked = Avvio.Attivo();
        };
        menu.Items.Add(vociAvvio);
        menu.Opening += delegate { vociAvvio.Checked = Avvio.Attivo(); };
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, delegate
        {
            vassoio.Visible = false;
            Application.Exit();
        });
        vassoio.ContextMenuStrip = menu;
        vassoio.DoubleClick += delegate { MostraFinestra(); };
    }

    void RegistraScorciatoie()
    {
        // MOD_ALT|MOD_CONTROL|MOD_NOREPEAT. Il tasto Fn non si puo mettere in
        // una scorciatoia: lo gestisce l'EC del portatile e Windows non lo
        // vede come modificatore, quindi Fn+F1 arriva qui come un tasto
        // qualunque (o come niente). Cosa manda davvero lo scopre Spia, che
        // annota i tasti speciali in tasti.log: quando si sa, si lega quello.
        try
        {
            RegisterHotKey(Handle, SCORCIATOIA_PROFILO, 0x0001 | 0x0002 | 0x4000, 0x70);   // Ctrl+Alt+F1
            RegisterHotKey(Handle, SCORCIATOIA_WIDGET,  0x0001 | 0x0002 | 0x4000, 0x71);   // Ctrl+Alt+F2
        }
        catch { }
    }

    protected override void WndProc(ref Message m)
    {
        // Windows avvisa cosi quando si cambia tema o colore d accento: senza
        // questo l app restava scura in un sistema passato al chiaro finche
        // non la si riavviava.
        if (m.Msg == 0x001A)          // WM_SETTINGCHANGE
        {
            TemaSistema.Rileggi();
            ApplicaTema();
        }
        if (m.Msg == 0x0312)          // WM_HOTKEY
        {
            int id = m.WParam.ToInt32();
            // Primo colpo: compare il pannellino con il profilo attuale, senza
            // cambiarlo - guardare non deve voler dire toccare. Dal secondo in
            // poi, finche resta a schermo, ogni colpo passa al profilo dopo.
            if (id == SCORCIATOIA_PROFILO)
            {
                if (widget == null || !widget.Visible) ApriWidget();
                else CicloProfilo();
                if (widget != null) widget.Riarma();
            }
            else if (id == SCORCIATOIA_WIDGET) MostraFinestra();
        }
        base.WndProc(ref m);
    }

    void ImpostaProfilo(int i)
    {
        if (i < 0 || i > 2) return;
        byte[] modi = { 0x50, 0x30, 0x31 };
        Wmi.Profilo(modi[i]);
        Impostazioni.SalvaProfilo(CHIAVI[i]);
        if (selProfilo.Selezionato != i) { selProfilo.Selezionato = i; selProfilo.Invalidate(); }
        if (widget != null) widget.Aggiorna(i, rigaRpm);
    }

    void CicloProfilo()
    {
        int i = selProfilo.Selezionato;
        if (i < 0) i = 1;
        ImpostaProfilo((i + 1) % 3);
    }

    void ApriWidget()
    {
        if (widget == null)
        {
            widget = new Widget();
            widget.Scelto += delegate(object s, int i) { ImpostaProfilo(i); };
            // Chiuso il pannellino, se anche la finestra grande e' via non
            // resta niente da disegnare: si ferma il campionamento.
            widget.VisibleChanged += delegate
            {
                if (!widget.Visible && !Visible && orologio != null) { orologio.Stop(); AlleggerisciRam(); }
            };
        }
        if (orologio != null) orologio.Start();
        Campiona();
        widget.Marchio(MuxStato.Attuale());
        widget.Apri(selProfilo.Selezionato < 0 ? 1 : selProfilo.Selezionato, rigaRpm);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr h, IntPtr pid);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    static extern uint GetCurrentThreadId();
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool AttachThreadInput(uint da, uint a, bool attacca);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool BringWindowToTop(IntPtr h);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr h);

    // Portare davvero la finestra davanti.
    //
    // Windows non lascia che un processo si metta in primo piano da solo: il
    // diritto ce l'ha solo chi ha appena ricevuto input dall'utente. Il tasto
    // OMEN pero NON e un tasto - e un evento del BIOS - quindi per Windows noi
    // non abbiamo toccato niente e Activate() veniva ignorata: la finestra si
    // apriva DIETRO a quella attiva, e sembrava che il tasto non funzionasse.
    // Il rimedio riconosciuto e agganciarsi per un istante alla coda di input
    // del thread che ha il primo piano: per quel momento condividiamo il suo
    // diritto, e la chiamata passa.
    void PortaDavanti()
    {
        try
        {
            IntPtr davanti = GetForegroundWindow();
            uint mio = GetCurrentThreadId();
            uint suo = GetWindowThreadProcessId(davanti, IntPtr.Zero);
            bool agganciato = (suo != 0 && suo != mio && AttachThreadInput(suo, mio, true));
            BringWindowToTop(Handle);
            SetForegroundWindow(Handle);
            if (agganciato) AttachThreadInput(suo, mio, false);
        }
        catch { }
        Activate();
    }

    void MostraFinestra()
    {
        if (risparmio != null) risparmio.Stop();
        // La finestra arriva da un periodo nascosta, e Windows la riapriva
        // dove stava l'ultima volta: ogni tanto con il bordo sinistro fuori
        // dallo schermo, e la barra laterale finiva tagliata via. Le si danno
        // coordinate valide MENTRE E ANCORA NASCOSTA - cosi non si vede
        // nessun salto - e solo dopo la si massimizza.
        if (!Visible)
        {
            var area = Screen.PrimaryScreen.WorkingArea;
            WindowState = FormWindowState.Normal;
            int l = Math.Max(MinimumSize.Width,  area.Width  * 3 / 4);
            int a = Math.Max(MinimumSize.Height, area.Height * 3 / 4);
            Bounds = new Rectangle(area.X + (area.Width - l) / 2,
                                   area.Y + (area.Height - a) / 2, l, a);
        }
        WindowState = FormWindowState.Maximized;
        Show();
        PortaDavanti();
        Disponi();
        if (orologio != null) orologio.Start();
        Campiona();
    }
    void NascondiInVassoio()
    {
        Hide();
        if (orologio != null && (widget == null || !widget.Visible)) orologio.Stop();
        AlleggerisciRam();
    }

    // A finestra chiusa le pagine di lavoro non servono: si restituiscono al
    // sistema e il set di lavoro crolla. Tornano da sole alla riapertura, e
    // quello che conta e' quanto pesa mentre non la si guarda.
    void AlleggerisciRam()
    {
        if (risparmio == null)
        {
            risparmio = new Timer { Interval = 15000 };
            risparmio.Tick += delegate
            {
                if (Visible || (widget != null && widget.Visible)) { risparmio.Stop(); return; }
                Stringi();
            };
        }
        risparmio.Start();
        Stringi();
    }

    void Stringi()
    {
        try
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            SetProcessWorkingSetSize(System.Diagnostics.Process.GetCurrentProcess().Handle,
                                     (IntPtr)(-1), (IntPtr)(-1));
        }
        catch { }
    }

    bool partiNascosto;

    protected override void SetVisibleCore(bool valore)
    {
        if (partiNascosto)
        {
            partiNascosto = false;
            // Il manico va creato lo stesso: senza finestra RegisterHotKey non
            // ha dove mandare WM_HOTKEY e le scorciatoie non funzionerebbero.
            if (!IsHandleCreated) CreateHandle();
            base.SetVisibleCore(false);
            AlleggerisciRam();
            return;
        }
        base.SetVisibleCore(valore);
    }

    // ---------------------------------------------------------------- tasti OMEN
    //
    // Il tasto "tachimetro" e il tasto OMEN non mandano scancode: il gancio di
    // basso livello sulla tastiera non vedeva NIENTE, e i vk=0x70/0x71 che si
    // erano visti erano F1 e F2 premuti a mano. Quello che fanno davvero e
    // alzare un evento WMI sulla stessa istanza ACPI da cui si parla al BIOS.
    // Verificato con tre pressioni per tasto:
    //     tachimetro (Fn+F1) -> EventID 27, EventData 7
    //     OMEN       (Fn+F2) -> EventID 29, EventData 8613
    // Vale solo da processo elevato, come tutto il resto di hpqBIntM.

    const int TASTO_TACHIMETRO = 27, TASTO_OMEN = 29;

    // Stato del blocco tasto Windows: non e leggibile dal BIOS, si insegue con
    // gli eventi e si ricorda fra un avvio e l altro, altrimenti ogni riavvio
    // dell app lo mostrerebbe spento anche se e acceso.
    bool bloccoWin = Impostazioni.LeggiBloccoWin();
    ManagementEventWatcher guardiaTasti;

    void AscoltaTastiOmen()
    {
        try
        {
            guardiaTasti = new ManagementEventWatcher(
                new ManagementScope(@"root\wmi"), new WqlEventQuery("SELECT * FROM hpqBEvnt"));
            guardiaTasti.EventArrived += delegate(object s, EventArrivedEventArgs e)
            {
                int id = -1, dati = -1;
                try { id = Convert.ToInt32(e.NewEvent["EventID"]); } catch { }
                try { dati = Convert.ToInt32(e.NewEvent["EventData"]); } catch { }
                // L evento arriva su un thread di WMI: toccare la finestra da
                // li e vietato, si rimbalza sul thread grafico.
                try { BeginInvoke((MethodInvoker)delegate { TastoOmen(id, dati); }); } catch { }
            };
            guardiaTasti.Start();
        }
        catch { }
    }

    void TastoOmen(int id, int dati)
    {
        try
        {
            System.IO.File.AppendAllText(
                System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    @"ananke\eventi.log"),
                string.Format("{0:HH:mm:ss}  EventID={1}  EventData={2}{3}",
                              DateTime.Now, id, dati, Environment.NewLine));
        }
        catch { }

        // Il blocco del tasto Windows arriva come evento, non come stato da
        // leggere: lo si segna qui e basta.
        if (id == Wmi.EVENTO_WINLOCK)
        {
            bloccoWin = !bloccoWin;
            Impostazioni.SalvaBloccoWin(bloccoWin);
            intWinLock.Imposta(bloccoWin);
            return;
        }

        if (id == TASTO_TACHIMETRO)
        {
            if (widget == null || !widget.Visible) ApriWidget();
            else CicloProfilo();
            if (widget != null) widget.Riarma();
        }
        // Il tasto OMEN apre E chiude: premuto due volte deve riportare la
        // finestra da dove e venuta, non lasciarla li aperta.
        else if (id == TASTO_OMEN)
        {
            // Nasconde solo se e gia davanti: se e aperta ma sepolta sotto
            // altre finestre, il tasto deve tirarla su, non farla sparire.
            bool davanti = (GetForegroundWindow() == Handle);
            if (Visible && WindowState != FormWindowState.Minimized && davanti) NascondiInVassoio();
            else MostraFinestra();
        }
    }

    // I controlli disegnati non hanno un fondo proprio: lo ereditano dal
    // genitore, e il genitore aveva preso il colore del tema in vigore quando
    // e stato costruito. In scuro non si vedeva perche sfondo e scheda sono
    // quasi lo stesso nero; passando al chiaro restavano riquadri neri in
    // mezzo alle schede bianche. Qui si riassegna tutto: le schede prendono
    // il fondo della pagina (servono gli angoli tondi), quello che ci sta
    // dentro prende la superficie della scheda.
    void Ridipingi(Control padre)
    {
        foreach (Control c in padre.Controls)
        {
            if (c == barraLaterale) continue;
            if (c is Scheda)
            {
                c.BackColor = Tema.Sfondo;
                foreach (Control dentro in c.Controls) dentro.BackColor = Tema.Scheda;
                continue;                       // dentro le schede non si scende oltre
            }
            c.BackColor = Tema.Sfondo;
            Ridipingi(c);
        }
    }

    // Il logo del produttore si carica una volta sola e solo quando la
    // modalita e nota: caricarlo a ogni giro sarebbe un file letto al secondo.
    int marchioMostrato = -2;
    void MostraMarchioGpu(int modo)
    {
        if (marchioMostrato == modo) return;
        marchioMostrato = modo;
        try
        {
            if (marchioGpu.Image != null) { marchioGpu.Image.Dispose(); marchioGpu.Image = null; }
            if (modo == 0 || modo == 1)
            {
                marchioGpu.Image = Image.FromFile(Risorse.File(modo == 1 ? "gpu-nvidia.png" : "gpu-amd.png"));
                marchioGpu.Visible = true;
            }
            else marchioGpu.Visible = false;
        }
        catch { marchioGpu.Visible = false; }
    }

    void ApplicaTema()
    {
        BackColor = Tema.Sfondo;
        ForeColor = Tema.Testo;
        if (contenuto != null) contenuto.BackColor = Tema.Sfondo;
        foreach (var p in new[] { pagPerf, pagRgb, pagGpu }) if (p != null) p.BackColor = Tema.Sfondo;
        if (titoloPagina != null) titoloPagina.ForeColor = Tema.Testo;
        if (notaMux != null) notaMux.ForeColor = Tema.Tenue;
        // Anche la barra del titolo, che la disegna Windows e non io.
        try
        {
            if (IsHandleCreated)
            {
                int scuro = TemaSistema.Chiaro ? 0 : 1;
                DwmSetWindowAttribute(Handle, 20, ref scuro, sizeof(int));
            }
        }
        catch { }
        // La barra laterale e fatta di controlli con un fondo proprio: al
        // cambio di tema va ridipinta a mano, o resta una striscia scura in
        // mezzo a una finestra chiara.
        if (barraLaterale != null)
        {
            barraLaterale.BackColor = Tema.Barra;
            foreach (Control c in barraLaterale.Controls) c.BackColor = Tema.Barra;
        }
        foreach (var et in new Label[] { etProfilo, etVentole, etZona })
            if (et != null) et.ForeColor = Tema.Tenue;
        if (contenuto != null) Ridipingi(contenuto);
        Invalidate(true);
    }
}

