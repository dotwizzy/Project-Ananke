// Anello.cs - i controlli disegnati del nuovo aspetto.
//
// Tutti hanno ResizeRedraw acceso: disegnano in funzione della propria
// dimensione, e senza quella riga WinForms dopo un ridimensionamento
// ridipinge solo la parte scoperta. Alla finestra rimpicciolita restavano
// in barra laterale i pezzi delle icone grandi di prima, tagliati a foglia.
//
// Anello: percentuale grande al centro, sotto frequenza e temperatura sulla
// stessa riga. Nel vecchio disegno la temperatura stava fuori dal cerchio
// perche c'era spazio vuoto da riempire; qui si legge tutto in un punto solo.

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

class Anello : Control
{
    public string Etichetta = "CPU";
    public double Percentuale, Temperatura;
    public string Frequenza = "";
    public Color Accento = Tema.Viola;
    public float Scala = 1f;

    public Anello() { DoubleBuffered = true; ResizeRedraw = true; }

    public void Aggiorna(double pct, double temp, string freq)
    { Percentuale = pct; Temperatura = temp; Frequenza = freq; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;

        int lato = Math.Min(Width, Height) - (int)Math.Round(26 * Scala);
        int cx = Width / 2, cy = Height / 2;
        var cer = new Rectangle(cx - lato / 2, cy - lato / 2, lato, lato);
        // Nel riferimento la traccia e un cerchio INTERO sottile e l arco del
        // valore parte da sinistra: non un tachimetro a 270 gradi.
        float spessore = Math.Max(6f, lato * 0.088f);   // traccia spessa come nel riferimento

        using (var pen = new Pen(Tema.Traccia, spessore))
            g.DrawEllipse(pen, cer);

        double fr = Math.Max(0, Math.Min(100, Percentuale)) / 100.0;
        if (fr > 0.004)
            using (var pen = new Pen(Accento, spessore))
            { pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
              g.DrawArc(pen, cer, 150, (float)(240 * fr)); }

        var c = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        Color tenueAcc = Color.FromArgb(190, Accento);

        using (var f = Car.F(13f * Scala))
        using (var b = new SolidBrush(tenueAcc))
            g.DrawString(Etichetta, f, b, new RectangleF(cx - lato / 2, cy - lato * 0.30f, lato, lato * 0.14f), c);

        using (var f = Car.B(41f * Scala))
        using (var b = new SolidBrush(Tema.Testo))
            g.DrawString(((int)Math.Round(Percentuale)) + "%", f, b,
                         new RectangleF(cx - lato / 2, cy - lato * 0.16f, lato, lato * 0.30f), c);

        string sotto = Frequenza;
        if (Temperatura > 0) sotto += (sotto.Length > 0 ? "  \u00b7  " : "") + (int)Math.Round(Temperatura) + "\u00b0C";
        using (var f = Car.F(12f * Scala))
        using (var b = new SolidBrush(Tema.Tenue))
            g.DrawString(sotto, f, b, new RectangleF(cx - lato / 2, cy + lato * 0.15f, lato, lato * 0.12f), c);
    }
}

// Riquadro statistica: etichetta piccola, valore leggibile, barretta a destra.
// Sostituisce le barre sottili col triangolino, che erano difficili da leggere.
class Riquadro : Control
{
    public string Etichetta = "", Valore = "";
    public double Frazione;
    public Color Colore = Tema.Ciano;
    public float Scala = 1f;

    public Riquadro() { DoubleBuffered = true; ResizeRedraw = true; }

    public void Aggiorna(string valore, double frazione)
    { Valore = valore; Frazione = frazione; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var perc = Tema.Arrotonda(new Rectangle(0, 0, Width - 1, Height - 1), 10))
        using (var b = new SolidBrush(Tema.Riquadro))
            g.FillPath(b, perc);

        using (var f = Car.F(11f * Scala))
        using (var b = new SolidBrush(Tema.Tenue))
            g.DrawString(Etichetta.ToUpper(), f, b, 18 * Scala, Height * 0.20f);

        using (var f = Car.F(15f * Scala))
        using (var b = new SolidBrush(Tema.Testo))
            g.DrawString(Valore, f, b, 18 * Scala, Height * 0.50f);

        int lb = (int)(Width * 0.40f), x = Width - lb - (int)(18 * Scala), y = Height / 2 - 3;
        using (var perc = Tema.Arrotonda(new Rectangle(x, y, lb, 6), 3))
        using (var b = new SolidBrush(Tema.Traccia))
            g.FillPath(b, perc);
        int pieno = (int)(lb * Math.Max(0, Math.Min(1, Frazione)));
        if (pieno > 4)
            using (var perc = Tema.Arrotonda(new Rectangle(x, y, pieno, 6), 3))
            using (var b = new SolidBrush(Colore))
                g.FillPath(b, perc);
    }
}

// Riga di una scheda: nome a sinistra, valore a destra, separatore sottile.
class RigaDato : Control
{
    public string Nome = "", Valore = "";
    public Color ColoreValore = Tema.Testo;
    public bool Separatore = true;
    public float Scala = 1f;

    public RigaDato() { DoubleBuffered = true; ResizeRedraw = true; }

    public void Aggiorna(string valore, Color colore)
    { Valore = valore; ColoreValore = colore; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var f = Car.F(13f * Scala))
        using (var b = new SolidBrush(Tema.Riga))
            g.DrawString(Nome, f, b, 0, Height * 0.22f);
        using (var f = Car.B(15f * Scala))
        using (var b = new SolidBrush(ColoreValore))
        {
            var sf = new StringFormat { Alignment = StringAlignment.Far };
            g.DrawString(Valore, f, b, new RectangleF(0, Height * 0.20f, Width, Height * 0.6f), sf);
        }
        if (Separatore)
            using (var pen = new Pen(Tema.Separatore))
                g.DrawLine(pen, 0, Height - 1, Width, Height - 1);
    }
}

// Interruttore a levetta, come quelli delle Impostazioni di Windows.
// Un pulsante con scritto "acceso/spento" costringe a leggere per capire lo
// stato; la levetta si capisce con un colpo d'occhio.
class Interruttore : Control
{
    public string Nome = "";
    public bool Acceso;
    public bool Separatore = true;
    // Alcuni interruttori mostrano soltanto: il blocco del tasto Windows lo
    // comanda l EC con Fn+F10 e non esiste un modo di scriverlo da qui, quindi
    // farlo cliccare sarebbe una promessa che non possiamo mantenere.
    public bool SoloLettura;
    public float Scala = 1f;
    public event EventHandler<bool> Cambiato;

    public Interruttore() { DoubleBuffered = true; ResizeRedraw = true; Cursor = Cursors.Hand; }

    // Cambia lo stato mostrato senza far partire l'evento: serve quando e il
    // rinfresco periodico a scoprire che l'hardware e cambiato per conto suo.
    public void Imposta(bool v) { if (Acceso != v) { Acceso = v; Invalidate(); } }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (SoloLettura) return;
        Acceso = !Acceso;
        Invalidate();
        if (Cambiato != null) Cambiato(this, Acceso);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var f = Car.F(13f * Scala))
        using (var b = new SolidBrush(Tema.Riga))
            g.DrawString(Nome, f, b, 0, Height * 0.22f);

        int la = (int)(44 * Scala), ha = (int)(24 * Scala);
        var lev = new Rectangle(Width - la, (Height - ha) / 2, la, ha);
        using (var perc = Tema.Arrotonda(lev, ha / 2))
        using (var b = new SolidBrush(Acceso ? Tema.Viola : Tema.Traccia))
        using (var pen = new Pen(Acceso ? Tema.Viola : Tema.Bordo))
        { g.FillPath(b, perc); g.DrawPath(pen, perc); }

        int d = ha - (int)(8 * Scala);
        int cx = Acceso ? lev.Right - d - (int)(4 * Scala) : lev.X + (int)(4 * Scala);
        using (var b = new SolidBrush(Acceso ? Color.White : Tema.Tenue))
            g.FillEllipse(b, cx, lev.Y + (ha - d) / 2, d, d);

        if (Separatore)
            using (var pen = new Pen(Tema.Separatore))
                g.DrawLine(pen, 0, Height - 1, Width, Height - 1);
    }
}

// Tessera di colore: sia il campione da scegliere nella palette, sia la
// zona della tastiera che mostra il colore che ha adesso. Quando e
// selezionata prende un anello attorno, non un bordo: si vede anche sui
// colori chiari.
//
// Il colore non cambia di scatto ma in dissolvenza, e le quattro zone
// partono sfalsate: mezzo secondo in tutto, giusto per far vedere che
// effetto e in uso. Non e un'animazione continua - quella la fa il
// firmware con i suoi preset e non ha senso rincorrerla da qui.
class Tessera : Control
{
    // Assegnare Colore da fuori (la palette lo fa nell inizializzatore) deve
    // dipingere subito: la dissolvenza la chiede chi la vuole, con Dissolvi.
    // Senza questa proprieta i campioni della palette restavano neri, perche
    // il colore disegnato e un altro campo.
    Color colore = Color.Black;
    public Color Colore
    {
        get { return colore; }
        set { colore = value; if (!InCorso) partenza = mostrato = value; Invalidate(); }
    }
    Color partenza = Color.Black;          // da dove e partita
    Color mostrato = Color.Black;          // quello disegnato adesso
    DateTime inizio = DateTime.MinValue;
    int ritardo;                           // ms di attesa prima di partire
    const double DURATA = 420;

    public bool Selezionata;
    public string Sotto = "";
    public float Scala = 1f;

    public Tessera() { DoubleBuffered = true; ResizeRedraw = true; Cursor = Cursors.Hand; }

    // Colore nuovo senza transizione: serve quando i colori li sta cambiando
    // il firmware e una dissolvenza racconterebbe una bugia.
    public void ImpostaSubito(Color c)
    {
        inizio = DateTime.MinValue;
        colore = partenza = mostrato = c;
        Invalidate();
    }

    public void Dissolvi(Color c, int ritardoMs)
    {
        partenza = mostrato;
        colore = c;
        ritardo = ritardoMs;
        inizio = DateTime.UtcNow;
        Invalidate();
    }

    public bool InCorso
    {
        get { return inizio != DateTime.MinValue; }
    }

    // Un passo di dissolvenza. Lo chiama un solo timer della finestra: quattro
    // timer per quattro tessere sarebbero quattro sveglie invece di una.
    public void Passo()
    {
        if (!InCorso) return;
        double ms = (DateTime.UtcNow - inizio).TotalMilliseconds - ritardo;
        if (ms < 0) return;
        double t = ms / DURATA;
        if (t >= 1) { mostrato = colore; inizio = DateTime.MinValue; Invalidate(); return; }
        double e = t * t * (3 - 2 * t);     // partenza e arrivo morbidi
        mostrato = Color.FromArgb(
            (int)(partenza.R + (colore.R - partenza.R) * e),
            (int)(partenza.G + (colore.G - partenza.G) * e),
            (int)(partenza.B + (colore.B - partenza.B) * e));
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int hs = string.IsNullOrEmpty(Sotto) ? 0 : (int)(18 * Scala);
        var r = new Rectangle(0, 0, Width - 1, Height - 1 - hs);
        if (Selezionata)
        {
            var fuori = r; fuori.Inflate(-1, -1);
            using (var perc = Tema.Arrotonda(fuori, (int)(12 * Scala)))
            using (var pen = new Pen(Tema.Testo, 2f * Scala))
                g.DrawPath(pen, perc);
            r.Inflate((int)(-5 * Scala), (int)(-5 * Scala));
        }
        else r.Inflate((int)(-2 * Scala), (int)(-2 * Scala));

        using (var perc = Tema.Arrotonda(r, (int)(9 * Scala)))
        using (var b = new SolidBrush(mostrato))
        using (var pen = new Pen(Color.FromArgb(70, 0, 0, 0)))
        { g.FillPath(b, perc); g.DrawPath(pen, perc); }

        if (hs > 0)
            using (var f = Car.F(11f * Scala))
            using (var b = new SolidBrush(Tema.Tenue))
            {
                var sf = new StringFormat { Alignment = StringAlignment.Center };
                g.DrawString(Sotto, f, b, new RectangleF(0, Height - hs, Width, hs), sf);
            }
    }
}
// Pastiglia di stato in alto a destra: pallino verde, profilo, giri.
// Era una Label con lo sfondo quadrato - il riferimento la vuole a capsula,
// e il pallino e l'unico pezzo di colore in quella zona: dice a colpo
// d'occhio che la lettura e viva.
class Pastiglia : Control
{
    public string Testo = "";
    public Color Punto = Tema.Verde;
    public float Scala = 1f;

    public Pastiglia() { DoubleBuffered = true; ResizeRedraw = true; }

    public void Aggiorna(string t) { if (Testo != t) { Testo = t; Invalidate(); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var perc = Tema.Arrotonda(r, r.Height / 2))
        using (var b = new SolidBrush(Tema.Riquadro))
        using (var pen = new Pen(Tema.Bordo))
        { g.FillPath(b, perc); g.DrawPath(pen, perc); }

        int d = (int)(8 * Scala), x = (int)(14 * Scala);
        using (var b = new SolidBrush(Punto))
            g.FillEllipse(b, x, (Height - d) / 2, d, d);

        using (var f = Car.F(13f * Scala))
        using (var b = new SolidBrush(Tema.Riga))
        {
            var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center,
                                       FormatFlags = StringFormatFlags.NoWrap };
            g.DrawString(Testo, f, b, new RectangleF(x + d, 0, Width - x - d - (int)(6 * Scala), Height), sf);
        }
    }
}

// Icona della barra laterale. Un Button non basta: lo sfondo attivo deve
// essere un quadrato ARROTONDATO con l'anello attorno, e l'immagine va
// ridisegnata alla dimensione giusta a ogni scala invece che a 22 px fissi.
class Icona : Control
{
    public Image Img;
    public bool Attiva;
    public float Scala = 1f;

    public Icona() { DoubleBuffered = true; ResizeRedraw = true; Cursor = Cursors.Hand; }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        if (Attiva)
        {
            // Raggio ricavato dal lato vero della tessera, non da un numero
            // fisso moltiplicato: cosi resta proporzionato a ogni scala.
            using (var perc = Tema.Arrotonda(r, Math.Max(4, Math.Min(r.Width, r.Height) / 3)))
            using (var b = new SolidBrush(Tema.BarraAtt))
            using (var pen = new Pen(Tema.Anello))
            { g.FillPath(b, perc); g.DrawPath(pen, perc); }
        }
        if (Img != null)
        {
            int d = (int)(17 * Scala);
            var dove = new Rectangle((Width - d) / 2, (Height - d) / 2, d, d);
            // Le icone non attive vanno smorzate, altrimenti tre glifi bianchi
            // pieni pesano piu del contenuto della pagina.
            using (var att = new ImageAttributes())
            {
                var m = new ColorMatrix();
                m.Matrix33 = Attiva ? 1f : 0.45f;
                att.SetColorMatrix(m);
                g.DrawImage(Img, dove, 0, 0, Img.Width, Img.Height, GraphicsUnit.Pixel, att);
            }
        }
        else
        {
            // Ripiego quando il png non c'e: un cerchio, come nel riferimento.
            int d = (int)(15 * Scala);
            using (var pen = new Pen(Attiva ? Tema.Testo : Tema.Tenue, Math.Max(1.4f, 1.6f * Scala)))
                g.DrawEllipse(pen, (Width - d) / 2, (Height - d) / 2, d, d);
        }
    }
}
