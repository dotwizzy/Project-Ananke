// Tema.cs - palette e controlli disegnati a mano.
//
// WinForms non ha nulla di simile all'aspetto della GUI GTK, quindi i pezzi
// che contano (anelli, capsule, schede) sono disegnati con GDI+. In cambio si
// ottiene una finestra nativa che scala da sola e pesa una frazione.

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

static class Tema
{
    // Non piu costanti: la palette cambia con il tema di Windows.
    public static Color Sfondo = Color.FromArgb(13, 12, 17);
    public static Color Scheda = Color.FromArgb(24, 22, 31);
    public static Color Bordo  = Color.FromArgb(45, 42, 58);
    public static Color Testo  = Color.FromArgb(236, 236, 242);
    public static Color Tenue  = Color.FromArgb(140, 140, 158);
    public static Color Viola  = Color.FromArgb(168, 85, 247);

    // Tinte derivate dal tema, non piu numeri sparsi nei controlli: sono le
    // stesse superfici (tracce, righe, selezioni, barra laterale) e devono
    // ribaltarsi tutte insieme quando Windows passa al chiaro. Finche erano
    // scritte a mano dentro OnPaint, in tema chiaro restavano nere.
    public static Color Riquadro   = Color.FromArgb(25, 23, 39);   // fondo delle tessere
    public static Color Traccia    = Color.FromArgb(38, 36, 56);   // anelli e barrette vuote
    public static Color Riga       = Color.FromArgb(201, 199, 214);// nome nelle righe
    public static Color Separatore = Color.FromArgb(34, 31, 51);
    public static Color Selezione  = Color.FromArgb(64, 46, 106);  // capsula scelta
    public static Color Barra      = Color.FromArgb(20, 18, 32);   // barra laterale
    public static Color BarraAtt   = Color.FromArgb(59, 42, 99);   // icona attiva
    public static Color Anello     = Color.FromArgb(96, 72, 154);  // suo bordo

    public static void Applica(bool chiaro, Color accento)
    {
        if (chiaro)
        {
            Sfondo = Color.FromArgb(243, 243, 247);
            Scheda = Color.FromArgb(255, 255, 255);
            Bordo  = Color.FromArgb(220, 219, 228);
            Testo  = Color.FromArgb(26, 25, 33);
            Tenue  = Color.FromArgb(104, 103, 120);
        }
        else
        {
            Sfondo = Color.FromArgb(13, 12, 17);
            Scheda = Color.FromArgb(24, 22, 31);
            Bordo  = Color.FromArgb(45, 42, 58);
            Testo  = Color.FromArgb(236, 236, 242);
            Tenue  = Color.FromArgb(140, 140, 158);
        }
        Viola = accento;
        // Le tinte derivate: al chiaro sono superfici tenui su bianco, allo
        // scuro le stesse di prima. La selezione e la barra prendono una
        // sfumatura dell accento scelto in Windows, cosi seguono anche quello.
        if (chiaro)
        {
            Riquadro   = Color.FromArgb(247, 247, 251);
            Traccia    = Color.FromArgb(223, 222, 233);
            Riga       = Color.FromArgb(58, 56, 72);
            Separatore = Color.FromArgb(231, 230, 239);
            Selezione  = Mescola(accento, Color.White, 0.78);
            Barra      = Color.FromArgb(234, 233, 242);
            BarraAtt   = Mescola(accento, Color.White, 0.68);
            Anello     = Mescola(accento, Color.White, 0.35);
        }
        else
        {
            Riquadro   = Color.FromArgb(25, 23, 39);
            Traccia    = Color.FromArgb(38, 36, 56);
            Riga       = Color.FromArgb(201, 199, 214);
            Separatore = Color.FromArgb(34, 31, 51);
            Selezione  = Mescola(accento, Color.FromArgb(13, 12, 17), 0.62);
            Barra      = Color.FromArgb(20, 18, 32);
            BarraAtt   = Mescola(accento, Color.FromArgb(13, 12, 17), 0.45);
            Anello     = Mescola(accento, Color.FromArgb(13, 12, 17), 0.25);
        }
    }

    // Fonde due colori: quanto vale 0 tiene tutto il primo, 1 tutto il secondo.
    static Color Mescola(Color a, Color b, double quanto)
    {
        return Color.FromArgb((int)(a.R + (b.R - a.R) * quanto),
                              (int)(a.G + (b.G - a.G) * quanto),
                              (int)(a.B + (b.B - a.B) * quanto));
    }
    public static readonly Color Magenta  = Color.FromArgb(236, 72, 153);
    public static readonly Color Ciano    = Color.FromArgb(56, 189, 248);
    public static readonly Color Ambra    = Color.FromArgb(251, 146, 60);
    public static readonly Color Verde    = Color.FromArgb(74, 222, 128);

    public static Font Titolo(float p)  { return new Font("Segoe UI Semibold", p); }
    public static Font Normale(float p) { return new Font("Segoe UI", p); }
    public static Font Mono(float p)    { return new Font("Consolas", p, FontStyle.Bold); }

    public static GraphicsPath Arrotonda(Rectangle r, int raggio)
    {
        // Winding, non il riempimento predefinito: quando il raggio supera
        // meta lato i quattro archi si incrociano, e con la regola Alternate
        // GDI+ considera vuota la parte in comune. Sulle icone della barra
        // usciva una foglia al posto del quadrato arrotondato.
        var p = new GraphicsPath(FillMode.Winding);
        int d = raggio * 2;
        if (d > r.Width) d = r.Width;
        if (d > r.Height) d = r.Height;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void DisegnaScheda(Graphics g, Rectangle r, string titolo, float scala)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var perc = Arrotonda(r, (int)Math.Round(12 * scala)))
        using (var b = new SolidBrush(Scheda))
        using (var pen = new Pen(Bordo))
        {
            g.FillPath(b, perc);
            g.DrawPath(pen, perc);
        }
        if (!string.IsNullOrEmpty(titolo))
            using (var f = Car.F(11f * scala))
            using (var b = new SolidBrush(Tenue))
                g.DrawString(titolo.ToUpper(), f, b, r.X + 14 * scala, r.Y + 10 * scala);
    }
}

// Pulsanti a capsula, come i selettori della GUI originale.
class Segmentato : Control
{
    public string[] Voci = new string[0];
    public int Raggio = 19;
    public float Scala = 1f;            // meta altezza: capsula piena
    public int Selezionato = -1;
    public event EventHandler<int> Scelto;

    public Segmentato()
    {
        DoubleBuffered = true; ResizeRedraw = true;
        Height = 38;
        Cursor = Cursors.Hand;
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (Voci.Length == 0) return;
        int i = e.X * Voci.Length / Math.Max(1, Width);
        if (i < 0) i = 0;
        if (i >= Voci.Length) i = Voci.Length - 1;
        Selezionato = i;
        Invalidate();
        if (Scelto != null) Scelto(this, i);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var tutto = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var perc = Tema.Arrotonda(tutto, Raggio))
        using (var b = new SolidBrush(Tema.Scheda))
        using (var pen = new Pen(Tema.Bordo))
        {
            g.FillPath(b, perc);
            g.DrawPath(pen, perc);
        }
        if (Voci.Length == 0) return;
        int larg = Width / Voci.Length;
        for (int i = 0; i < Voci.Length; i++)
        {
            var cella = new Rectangle(i * larg, 0, larg, Height - 1);
            if (i == Selezionato)
            {
                var dentro = cella; dentro.Inflate(-3, -3);
                using (var perc = Tema.Arrotonda(dentro, dentro.Height / 2))
                using (var b2 = new SolidBrush(Tema.Selezione))
                    g.FillPath(b2, perc);
            }
            using (var f = Car.F(14f * Scala))
            using (var b = new SolidBrush(i == Selezionato ? Tema.Testo : Tema.Tenue))
            {
                var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(Voci[i], f, b, cella, sf);
            }
        }
    }
}

// Scheda scura con titolo, come i riquadri SYSTEM STATUS e GAMING
// OPTIMIZATION dell'originale.
class Scheda : Panel
{
    public string Titolo = "";
    public float Scala = 1f;
    public Scheda() { DoubleBuffered = true; ResizeRedraw = true; BackColor = Tema.Sfondo; }

    // Un controllo messo dentro la scheda eredita lo sfondo della PAGINA, non
    // quello della scheda: si vedeva un riquadro nero attorno a ogni anello e
    // a ogni riga. Glielo cambio appena entra.
    protected override void OnControlAdded(ControlEventArgs e)
    {
        e.Control.BackColor = Tema.Scheda;
        base.OnControlAdded(e);
    }

    public void RiapplicaSfondo()
    {
        BackColor = Tema.Sfondo;
        foreach (Control c in Controls) c.BackColor = Tema.Scheda;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        // Niente riga divisoria sotto il titolo: nel riferimento non c e, e
        // senza il riquadro respira.
        Tema.DisegnaScheda(e.Graphics, new Rectangle(0, 0, Width - 1, Height - 1), Titolo, Scala);
        base.OnPaint(e);
    }
}

// Font in PIXEL, non in punti.
//
// I punti vengono convertiti usando il DPI della superficie: in un processo
// consapevole del DPI un 15pt diventa 40 px mentre la geometria, calcolata da
// me, restava a 1x. Risultato: testi che sfondavano i riquadri. Con i pixel
// comanda un solo numero, il fattore di scala.
static class Car
{
    public static Font F(float px) { return new Font("Segoe UI", px, FontStyle.Regular, GraphicsUnit.Pixel); }
    public static Font B(float px) { return new Font("Segoe UI", px, FontStyle.Bold, GraphicsUnit.Pixel); }
}
