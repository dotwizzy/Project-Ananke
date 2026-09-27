// Setup.cs - the Project Ananke installer.
//
// One file: the program being installed sits INSIDE this executable as an
// embedded resource, so there is no folder to keep together and no way to
// hand over half a package. It unpacks into Program Files, registers the
// startup entry and the "Installed apps" entry, and disappears.
//
// No WiX, no Inno Setup, no MSI: it compiles with the C# compiler Windows
// already has inside it, like the rest of the project. An MSI would have
// meant a toolkit to download in order to build it, and for a 150 KB program
// the wrapping would have outweighed the contents.
//
// Elevation comes from the manifest (requireAdministrator): it is needed to
// write into Program Files and to create a scheduled task with the highest
// privileges. Without those privileges the Lenovo BIOS WMI interface is not
// even visible.

using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

static class Setup
{
    public const string NAME = "Project Ananke";
    public const string MOTTO = "Organon theion pros to panton kratein";
    public const string TASK = "ProjectAnanke";
    public const string KEY =
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\ProjectAnanke";

    public static string Destination
    {
        get
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), NAME);
        }
    }

    [STAThread]
    static void Main(string[] args)
    {
        try { SetProcessDpiAwarenessContext(new IntPtr(-4)); }
        catch { try { SetProcessDPIAware(); } catch { } }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        SystemTheme.Reread();

        bool remove = false;
        foreach (string a in args)
            if (a.Equals("/uninstall", StringComparison.OrdinalIgnoreCase)) remove = true;

        Application.Run(new SetupWindow(remove));
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();
}

class SetupWindow : Form
{
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern uint GetDpiForWindow(IntPtr h);

    readonly bool removing;
    PictureBox badge;
    Label title, motto, path, outcome;
    Card card;
    Toggle toggleStartup, toggleMenu;
    Button action, cancel;
    ProgressBar bar;
    bool finished;

    const float REF_W = 520f, REF_H = 400f;

    public SetupWindow(bool remove)
    {
        removing = remove;
        Text = Setup.NAME + (remove ? " - Uninstall" : " Setup");
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.None;
        HandleCreated += delegate
        {
            int dark = SystemTheme.Light ? 0 : 1;
            DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int)); SystemTheme.StyleWindow(Handle);
            int corners = 2;
            DwmSetWindowAttribute(Handle, 33, ref corners, sizeof(int));
        };

        badge = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom };
        // The mark is loaded from the PNG, not from the icon.
        //
        // This project's .ico has all of its entries stored as PNG - that is
        // how modern icons are made - and .NET's Icon.ToBitmap() throws on
        // those. It fell into the catch and everything vanished: the logo and
        // the title bar icon, which was assigned afterwards.
        try
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("logo.png"))
                if (s != null)
                    // An independent copy, not the image bound to the stream:
                    // Image.FromStream expects the stream to stay open for the
                    // life of the image, and closing it immediately made the
                    // drawing fail in silence, leaving an empty box.
                    using (Image read = Image.FromStream(s))
                        badge.Image = new Bitmap(read);
        }
        catch { }

        // The window icon comes from this executable: it already carries it
        // as a Win32 resource, and that route does not go through GDI+.
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
        catch { }

        title = new Label { Text = Setup.NAME, AutoSize = true, ForeColor = Theme.Text };
        motto = new Label { Text = Setup.MOTTO, AutoSize = true, ForeColor = Theme.Faint };

        card = new Card { Title = remove ? "REMOVE" : "OPTIONS" };
        path = new Label { AutoSize = false, ForeColor = Theme.Faint };
        path.Text = (remove ? "Removing from " : "Installing into ") + Setup.Destination
                  + (remove ? "" : "\r\nSettings stay in %LOCALAPPDATA%\\ananke");
        card.Controls.Add(path);

        if (!remove)
        {
            toggleStartup = new Toggle { Caption = "Start with Windows", On = true };
            toggleMenu = new Toggle { Caption = "Start menu shortcut", On = true, Divider = false };
            card.Controls.Add(toggleStartup);
            card.Controls.Add(toggleMenu);
        }

        outcome = new Label { AutoSize = false, ForeColor = Theme.Faint, Text = "" };
        bar = new ProgressBar { Style = ProgressBarStyle.Continuous, Visible = false, Maximum = 100 };

        action = MakeButton(remove ? "Remove" : "Install", true);
        action.Click += delegate { Go(); };
        cancel = MakeButton("Cancel", false);
        cancel.Click += delegate { Close(); };

        Controls.Add(badge); Controls.Add(title); Controls.Add(motto);
        Controls.Add(card); Controls.Add(outcome); Controls.Add(bar);
        Controls.Add(action); Controls.Add(cancel);

        Shown += delegate { Arrange(); };
        Arrange();
    }

    Button MakeButton(string text, bool primary)
    {
        Button b = new Button
        {
            Text = text, FlatStyle = FlatStyle.Flat, TabStop = false,
            BackColor = primary ? Theme.Selected : Theme.Card,
            ForeColor = Theme.Text, Cursor = Cursors.Hand
        };
        b.FlatAppearance.BorderColor = primary ? Theme.Purple : Theme.Edge;
        return b;
    }

    void Arrange()
    {
        float s = 1f;
        try { if (IsHandleCreated) s = Math.Max(1f, GetDpiForWindow(Handle) / 96f); } catch { }
        Func<float, int> S = delegate(float v) { return (int)Math.Round(v * s); };

        ClientSize = new Size(S(REF_W), S(REF_H));
        badge.SetBounds(S(32), S(28), S(72), S(72));
        title.Font = Px.B(23f * s);
        title.Location = new Point(S(120), S(38));
        motto.Font = Px.R(13f * s);
        motto.Location = new Point(S(122), S(72));

        card.SetBounds(S(32), S(124), S(456), S(168));
        card.Zoom = s;
        path.Font = Px.R(12f * s);
        path.SetBounds(S(20), S(44), S(416), S(44));
        if (toggleStartup != null)
        {
            toggleStartup.SetBounds(S(20), S(96), S(416), S(34));
            toggleMenu.SetBounds(S(20), S(130), S(416), S(34));
            toggleStartup.Zoom = toggleMenu.Zoom = s;
        }

        outcome.Font = Px.R(12f * s);
        outcome.SetBounds(S(32), S(304), S(456), S(34));
        bar.SetBounds(S(32), S(304), S(456), S(8));

        int bw = S(130), bh = S(38);
        action.Font = cancel.Font = Px.R(14f * s);
        action.SetBounds(S(358), S(346), bw, bh);
        cancel.SetBounds(S(218), S(346), bw, bh);
    }

    void Go()
    {
        if (finished) { Close(); return; }
        action.Enabled = cancel.Enabled = false;
        bar.Visible = true; outcome.Visible = false;
        Application.DoEvents();

        string error = null;
        try
        {
            if (removing) Work.Remove(Progress);
            else Work.Install(Setup.Destination, toggleStartup.On, toggleMenu.On, Progress);
        }
        catch (Exception ex) { error = ex.Message; }

        bar.Visible = false; outcome.Visible = true;
        finished = true;
        cancel.Enabled = true;
        action.Enabled = true;
        action.Text = "Close";
        cancel.Visible = false;

        if (error != null)
        {
            outcome.ForeColor = Theme.Red;
            outcome.Text = "Failed: " + error;
        }
        else if (removing)
        {
            outcome.ForeColor = Theme.Green;
            outcome.Text = Setup.NAME + " has been removed.";
        }
        else
        {
            outcome.ForeColor = Theme.Green;
            outcome.Text = "Installed. Ctrl+Alt+F1 opens the quick panel,\r\n"
                         + "Ctrl+Alt+F2 opens the window.";
        }
    }

    void Progress(int percent, string what)
    {
        bar.Value = Math.Max(0, Math.Min(100, percent));
        Text = Setup.NAME + " - " + what;
        Application.DoEvents();
    }
}
