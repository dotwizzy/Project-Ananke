// preview.cs - opens the real interface without the firmware availability
// gate, for visual layout checks on a development machine.

using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class Preview
{
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    [STAThread]
    static void Main(string[] args)
    {
        try { SetProcessDpiAwarenessContext(new IntPtr(-4)); }
        catch { try { SetProcessDPIAware(); } catch { } }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        if (args.Length == 2 && args[0] == "/quick-snapshot")
        {
            using (QuickPanel panel = new QuickPanel())
            {
                panel.Badge(1);
                panel.Open(2, "1,920 rpm");
                panel.Refresh(2, "1,920 rpm", "58°C  ·  24%", "51°C  ·  8%",
                              "1,920 / 1,740 rpm", "86%  ·  AC");
                using (Bitmap bitmap = new Bitmap(panel.Width, panel.Height))
                {
                    panel.DrawToBitmap(bitmap, new Rectangle(Point.Empty, panel.Size));
                    bitmap.Save(args[1], ImageFormat.Png);
                }
                panel.Hide();
            }
            return;
        }
        if (args.Length == 3 && args[0] == "/page-snapshot")
        {
            using (MainWindow window = new MainWindow(false))
            {
                window.WindowState = FormWindowState.Normal;
                window.ClientSize = new Size(1000, 640);
                window.Show();
                Application.DoEvents();
                MethodInfo showPage = typeof(MainWindow).GetMethod(
                    "ShowPage", BindingFlags.Instance | BindingFlags.NonPublic);
                int page = int.Parse(args[1]);
                showPage.Invoke(window, new object[] { page });
                if (page == 2)
                {
                    FieldInfo listField = typeof(MainWindow).GetField(
                        "profileList", BindingFlags.Instance | BindingFlags.NonPublic);
                    ProfileList list = listField.GetValue(window) as ProfileList;
                    if (list != null) list.Selected = 0;
                    typeof(MainWindow).GetMethod("UpdateWriteButton",
                        BindingFlags.Instance | BindingFlags.NonPublic).Invoke(window, null);
                    typeof(MainWindow).GetMethod("UpdateEffectPreview",
                        BindingFlags.Instance | BindingFlags.NonPublic).Invoke(window, null);
                }
                Application.DoEvents();
                using (Bitmap bitmap = new Bitmap(window.Width, window.Height))
                {
                    window.DrawToBitmap(bitmap, new Rectangle(Point.Empty, window.Size));
                    bitmap.Save(args[2], ImageFormat.Png);
                }
                window.Hide();
            }
            return;
        }
        if (args.Length == 2 && args[0] == "/about-snapshot")
        {
            SystemTheme.Reread();
            using (AboutWindow window = new AboutWindow())
            {
                window.Show();
                Application.DoEvents();
                using (Bitmap bitmap = new Bitmap(window.Width, window.Height))
                {
                    window.DrawToBitmap(bitmap, new Rectangle(Point.Empty, window.Size));
                    bitmap.Save(args[1], ImageFormat.Png);
                }
                window.Hide();
            }
            return;
        }
        Application.Run(new MainWindow(false));
    }
}
