// Setup.cs - l'installatore di Project Ananke.
//
// Un solo file: il programma da installare sta DENTRO questo eseguibile come
// risorsa incorporata, quindi non c'e una cartella da tenere insieme e non si
// puo consegnare mezzo pacchetto. Si scompatta in Program Files, registra
// l'avvio e la voce in "App installate", e sparisce.
//
// Niente WiX, niente Inno Setup, niente MSI: si compila con il compilatore C#
// che Windows ha gia dentro, come il resto del progetto. Un MSI avrebbe
// richiesto un toolkit da scaricare per costruirlo, e per un'app da 150 KB
// sarebbe stato piu pesante l'imballaggio del contenuto.
//
// L'elevazione arriva dal manifesto (requireAdministrator): serve per scrivere
// in Program Files e per creare un'attivita pianificata con privilegi massimi.
// Senza quei privilegi l'interfaccia WMI del BIOS HP non e nemmeno visibile.

using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

static class Programma
{
    public const string NOME = "Project Ananke";
    public const string MOTTO = "Organon theion pros to panton kratein";
    public const string TASK = "ProjectAnanke";
    public const string CHIAVE =
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\ProjectAnanke";

    public static string Destinazione
    {
        get
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), NOME);
        }
    }

    [STAThread]
    static void Main(string[] args)
    {
        try { SetProcessDpiAwarenessContext(new IntPtr(-4)); }
        catch { try { SetProcessDPIAware(); } catch { } }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        TemaSistema.Rileggi();

        bool rimuovi = false;
        foreach (var a in args)
            if (a.Equals("/uninstall", StringComparison.OrdinalIgnoreCase)) rimuovi = true;

        Application.Run(new Finestra(rimuovi));
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();
}

class Finestra : Form
{
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern uint GetDpiForWindow(IntPtr h);

    readonly bool rimozione;
    PictureBox marchio;
    Label titolo, motto, percorso, esito;
    Scheda scheda;
    Interruttore intAvvio, intMenu;
    Button azione, chiudi;
    ProgressBar barra;
    bool fatto;

    const float RIF_L = 520f, RIF_A = 400f;

    public Finestra(bool rimuovi)
    {
        rimozione = rimuovi;
        Text = Programma.NOME + (rimuovi ? " - Uninstall" : " Setup");
        BackColor = Tema.Sfondo;
        ForeColor = Tema.Testo;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.None;
        HandleCreated += delegate
        {
            int scuro = TemaSistema.Chiaro ? 0 : 1;
            DwmSetWindowAttribute(Handle, 20, ref scuro, sizeof(int));
            int angoli = 2;
            DwmSetWindowAttribute(Handle, 33, ref angoli, sizeof(int));
        };

        marchio = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom };
        // Il marchio si carica dal PNG, non dall'icona.
        //
        // L'.ico di questo progetto ha tutte le voci compresse in PNG (e cosi
        // che si fanno le icone moderne), e Icon.ToBitmap() di .NET su quelle
        // solleva un'eccezione. Finiva nel catch e spariva tutto: sia il logo
        // sia l'icona della barra del titolo, che veniva assegnata dopo.
        try
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("logo.png"))
                if (s != null)
                    // Copia indipendente, non l'immagine legata al flusso:
                    // Image.FromStream pretende che il flusso resti aperto per
                    // tutta la vita dell'immagine, e chiudendolo subito il
                    // disegno falliva in silenzio lasciando il riquadro vuoto.
                    using (var letta = Image.FromStream(s))
                        marchio.Image = new Bitmap(letta);
        }
        catch { }

        // L'icona della finestra si prende da se stessi: l'eseguibile ce l'ha
        // gia dentro come risorsa Win32, e quella strada non passa da GDI+.
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
        catch { }
        titolo = new Label { Text = Programma.NOME, AutoSize = true, ForeColor = Tema.Testo };
        motto  = new Label { Text = Programma.MOTTO, AutoSize = true, ForeColor = Tema.Tenue };

        scheda = new Scheda { Titolo = rimuovi ? "REMOVE" : "OPTIONS" };
        percorso = new Label { AutoSize = false, ForeColor = Tema.Tenue };
        percorso.Text = (rimuovi ? "Removing from " : "Installing into ") + Programma.Destinazione
                      + (rimuovi ? "" : "\r\nSettings stay in %LOCALAPPDATA%\\ananke");
        scheda.Controls.Add(percorso);

        if (!rimuovi)
        {
            intAvvio = new Interruttore { Nome = "Start with Windows", Acceso = true };
            intMenu  = new Interruttore { Nome = "Start menu shortcut", Acceso = true, Separatore = false };
            scheda.Controls.Add(intAvvio);
            scheda.Controls.Add(intMenu);
        }

        esito = new Label { AutoSize = false, ForeColor = Tema.Tenue, Text = "" };
        barra = new ProgressBar { Style = ProgressBarStyle.Continuous, Visible = false, Maximum = 100 };

        azione = Pulsante(rimuovi ? "Remove" : "Install", true);
        azione.Click += delegate { Esegui(); };
        chiudi = Pulsante("Cancel", false);
        chiudi.Click += delegate { Close(); };

        Controls.Add(marchio); Controls.Add(titolo); Controls.Add(motto);
        Controls.Add(scheda); Controls.Add(esito); Controls.Add(barra);
        Controls.Add(azione); Controls.Add(chiudi);

        Shown += delegate { Disponi(); };
        Disponi();
    }

    Button Pulsante(string testo, bool principale)
    {
        var b = new Button
        {
            Text = testo, FlatStyle = FlatStyle.Flat, TabStop = false,
            BackColor = principale ? Tema.Selezione : Tema.Scheda,
            ForeColor = Tema.Testo, Cursor = Cursors.Hand
        };
        b.FlatAppearance.BorderColor = principale ? Tema.Viola : Tema.Bordo;
        return b;
    }

    void Disponi()
    {
        float s = 1f;
        try { if (IsHandleCreated) s = Math.Max(1f, GetDpiForWindow(Handle) / 96f); } catch { }
        Func<float, int> S = delegate(float v) { return (int)Math.Round(v * s); };

        ClientSize = new Size(S(RIF_L), S(RIF_A));
        marchio.SetBounds(S(32), S(28), S(72), S(72));
        titolo.Font = Car.B(23f * s);
        titolo.Location = new Point(S(120), S(38));
        motto.Font = Car.F(13f * s);
        motto.Location = new Point(S(122), S(72));

        scheda.SetBounds(S(32), S(124), S(456), S(168));
        scheda.Scala = s;
        percorso.Font = Car.F(12f * s);
        percorso.SetBounds(S(20), S(44), S(416), S(44));
        if (intAvvio != null)
        {
            intAvvio.SetBounds(S(20), S(96), S(416), S(34));
            intMenu.SetBounds(S(20), S(130), S(416), S(34));
            intAvvio.Scala = intMenu.Scala = s;
        }

        esito.Font = Car.F(12f * s);
        esito.SetBounds(S(32), S(304), S(456), S(34));
        barra.SetBounds(S(32), S(304), S(456), S(8));

        int lp = S(130), hp = S(38);
        azione.Font = chiudi.Font = Car.F(14f * s);
        azione.SetBounds(S(358), S(346), lp, hp);
        chiudi.SetBounds(S(218), S(346), lp, hp);
    }

    void Esegui()
    {
        if (fatto) { Close(); return; }
        azione.Enabled = chiudi.Enabled = false;
        barra.Visible = true; esito.Visible = false;
        Application.DoEvents();

        string errore = null;
        try
        {
            if (rimozione) Lavoro.Rimuovi(Avanzamento);
            else Lavoro.Installa(Programma.Destinazione, intAvvio.Acceso, intMenu.Acceso, Avanzamento);
        }
        catch (Exception ex) { errore = ex.Message; }

        barra.Visible = false; esito.Visible = true;
        fatto = true;
        chiudi.Enabled = true;
        azione.Enabled = true;
        azione.Text = "Close";
        chiudi.Visible = false;

        if (errore != null)
        {
            esito.ForeColor = Color.FromArgb(248, 113, 113);
            esito.Text = "Failed: " + errore;
        }
        else if (rimozione)
        {
            esito.ForeColor = Tema.Verde;
            esito.Text = Programma.NOME + " has been removed.";
        }
        else
        {
            esito.ForeColor = Tema.Verde;
            esito.Text = "Installed. Performance key opens the quick panel,\r\n"
                       + "OMEN key opens the window.";
        }
    }

    void Avanzamento(int quanto, string cosa)
    {
        barra.Value = Math.Max(0, Math.Min(100, quanto));
        Text = Programma.NOME + " - " + cosa;
        Application.DoEvents();
    }
}
