// Vassoio.cs - il pannellino rapido dei profili.
//
// Widget: la stessa UI della pagina Performance ridotta all'osso, in un
// riquadro senza cornice sopra l'orologio. Serve a cambiare profilo senza
// aprire la finestra grande, che a schermo intero e' un'esagerazione per
// tre pulsanti.
//
// Si apre con il tasto tachimetro del portatile: quel tasto non manda
// scancode, alza un evento WMI, e la sottoscrizione sta in Finestra.cs.

using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

class Widget : Form
{
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);

    Label titolo;
    Segmentato sel;
    Pastiglia stato;
    PictureBox marchio;
    public event EventHandler<int> Scelto;

    const float RIF_L = 420f, RIF_A = 132f;

    // Si chiude da solo: e un pannellino che compare su un tasto, restare li
    // in eterno sopra tutto non e quello che ci si aspetta. Ogni colpo di
    // scorciatoia rimanda indietro il conto.
    Timer chiusura;

    public Widget()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Tema.Sfondo;
        KeyPreview = true;
        AutoScaleMode = AutoScaleMode.None;

        titolo = new Label { Text = "PERFORMANCE MODE", ForeColor = Tema.Tenue, AutoSize = true };
        sel = new Segmentato { Voci = new[] { "Quiet", "Balanced", "Performance" }, Selezionato = 1 };
        sel.Scelto += delegate(object s, int i) { if (Scelto != null) Scelto(this, i); };
        stato = new Pastiglia();
        // Il marchio della scheda che sta pilotando lo schermo: nel pannellino
        // e l unico posto dove si vede a colpo d occhio se si sta girando in
        // ibrida o in discreta.
        marchio = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom, Visible = false };
        Controls.Add(titolo); Controls.Add(sel); Controls.Add(stato); Controls.Add(marchio);

        // Cornice scura e angoli tondi come le finestre di sistema: senza,
        // un riquadro senza bordo sembra un pezzo di finestra rimasto li.
        HandleCreated += delegate
        {
            int scuro = 1; DwmSetWindowAttribute(Handle, 20, ref scuro, sizeof(int));
            int angoli = 2; DwmSetWindowAttribute(Handle, 33, ref angoli, sizeof(int));
        };
        // Cliccare altrove lo chiude: e' un pannellino, non una finestra da
        // gestire. Stessa cosa con Esc.
        chiusura = new Timer { Interval = 4000 };
        chiusura.Tick += delegate { chiusura.Stop(); Hide(); };
        Deactivate += delegate { chiusura.Stop(); Hide(); };
        MouseMove += delegate { Riarma(); };
        KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Hide(); };
    }

    void Disponi()
    {
        float s = 1f;
        try { if (IsHandleCreated) s = Math.Max(1f, GetDpiForWindow(Handle) / 96f); } catch { }
        Func<float, int> S = delegate(float v) { return (int)Math.Round(v * s); };

        Size = new Size(S(RIF_L), S(RIF_A));
        var area = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(area.Right - Width - S(16), area.Bottom - Height - S(16));

        titolo.Font = Car.F(11f * s);
        titolo.Location = new Point(S(52), S(16));
        marchio.SetBounds(S(20), S(12), S(24), S(24));
        stato.Scala = s;
        stato.SetBounds(S(230), S(12), S(170), S(26));
        sel.SetBounds(S(20), S(48), S(380), S(44));
        sel.Raggio = S(22); sel.Scala = s;
    }

    public void Apri(int profilo, string riga)
    {
        // Il manico prima di tutto: GetDpiForWindow su una finestra che non
        // esiste ancora non risponde, e il pannellino nasceva a meta scala
        // con i margini calcolati su misure sbagliate.
        IntPtr manico = Handle;
        Disponi();
        sel.Selezionato = profilo; sel.Invalidate();
        stato.Aggiorna(riga);
        Show();
        Disponi();
        PortaDavanti();
        Riarma();
    }

    // Il logo si carica una volta sola: il pannellino si apre e si chiude di
    // continuo, rileggere il file a ogni apertura non ha senso.
    int marchioMostrato = -2;
    public void Marchio(int modo)
    {
        if (marchioMostrato == modo) return;
        marchioMostrato = modo;
        try
        {
            if (marchio.Image != null) { marchio.Image.Dispose(); marchio.Image = null; }
            if (modo == 0 || modo == 1)
            {
                marchio.Image = Image.FromFile(Risorse.File(modo == 1 ? "gpu-nvidia.png" : "gpu-amd.png"));
                marchio.Visible = true;
            }
            else marchio.Visible = false;
        }
        catch { marchio.Visible = false; }
    }

    // Stesso problema della finestra grande: il pannellino compare su un
    // evento del BIOS, quindi Windows non ci riconosce il diritto al primo
    // piano e senza questo aggancio resterebbe senza fuoco.
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, IntPtr pid);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint da, uint a, bool attacca);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

    void PortaDavanti()
    {
        try
        {
            uint mio = GetCurrentThreadId();
            uint suo = GetWindowThreadProcessId(GetForegroundWindow(), IntPtr.Zero);
            bool agganciato = (suo != 0 && suo != mio && AttachThreadInput(suo, mio, true));
            SetForegroundWindow(Handle);
            if (agganciato) AttachThreadInput(suo, mio, false);
        }
        catch { }
        Activate();
    }

    public void Riarma()
    {
        if (!Visible) return;
        chiusura.Stop();
        chiusura.Start();
    }

    public void Aggiorna(int profilo, string riga)
    {
        if (!Visible) return;
        if (sel.Selezionato != profilo) { sel.Selezionato = profilo; sel.Invalidate(); }
        stato.Aggiorna(riga);
    }
}


// Menu del vassoio con l'aspetto di Windows 11 invece di quello di serie.
//
// Il ContextMenuStrip predefinito e' grigio con i bordi netti: sembra XP
// accanto a tutto il resto. Qui si sostituiscono tavolozza, disegno del bordo
// e angoli, e si segue il tema di sistema come fa la finestra.
class TavolozzaMenu : ProfessionalColorTable
{
    public override Color ToolStripDropDownBackground { get { return Tema.Scheda; } }
    public override Color MenuBorder                  { get { return Tema.Bordo; } }
    public override Color MenuItemBorder              { get { return Color.Transparent; } }
    public override Color MenuItemSelected            { get { return Tema.Selezione; } }
    public override Color MenuItemSelectedGradientBegin { get { return Tema.Selezione; } }
    public override Color MenuItemSelectedGradientEnd   { get { return Tema.Selezione; } }
    public override Color MenuItemPressedGradientBegin  { get { return Tema.Selezione; } }
    public override Color MenuItemPressedGradientEnd    { get { return Tema.Selezione; } }
    public override Color ImageMarginGradientBegin    { get { return Tema.Scheda; } }
    public override Color ImageMarginGradientMiddle   { get { return Tema.Scheda; } }
    public override Color ImageMarginGradientEnd      { get { return Tema.Scheda; } }
    public override Color SeparatorDark               { get { return Tema.Separatore; } }
    public override Color SeparatorLight              { get { return Tema.Separatore; } }
    public override Color CheckBackground             { get { return Tema.Selezione; } }
    public override Color CheckSelectedBackground     { get { return Tema.Selezione; } }
}

class MenuModerno : ToolStripProfessionalRenderer
{
    public MenuModerno() : base(new TavolozzaMenu()) { }

    // Il testo lo decide il tema, non il grigio di sistema: senza questo le
    // voci restano nere su fondo scuro.
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? Tema.Testo : Tema.Tenue;
        base.OnRenderItemText(e);
    }

    // Voce selezionata a pillola, come nei menu di Windows 11.
    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected || !e.Item.Enabled) return;
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var r = new Rectangle(4, 1, e.Item.Width - 8, e.Item.Height - 2);
        using (var perc = Tema.Arrotonda(r, 6))
        using (var b = new SolidBrush(Tema.Selezione))
            g.FillPath(b, perc);
    }
}
