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
        try
        {
            InnerMain(args);
        }
        catch (Exception ex)
        {
            System.IO.File.WriteAllText("dist\\crash.txt", ex.ToString());
            Console.WriteLine(ex);
        }
    }

    static void InnerMain(string[] args)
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
            try
            {
                using (MainWindow window = new MainWindow(false))
                {
                    window.WindowState = FormWindowState.Normal;
                    window.ClientSize = new Size(1200, 750);
                    window.Show();
                    Application.DoEvents();
                    MethodInfo showPage = typeof(MainWindow).GetMethod(
                        "ShowPage", BindingFlags.Instance | BindingFlags.NonPublic);
                    int page = int.Parse(args[1]);
                    showPage.Invoke(window, new object[] { page });
                    Application.DoEvents();
                    using (Bitmap bitmap = new Bitmap(window.Width, window.Height))
                    {
                        window.DrawToBitmap(bitmap, new Rectangle(Point.Empty, window.Size));
                        bitmap.Save(args[2], ImageFormat.Png);
                    }
                    window.Hide();
                    Console.WriteLine("Successfully saved snapshot to " + args[2]);
                }
                Environment.Exit(0);
            }
            catch (Exception ex)
            {
                Console.WriteLine("Snapshot error: " + ex);
                if (ex.InnerException != null) Console.WriteLine("Inner: " + ex.InnerException);
                Environment.Exit(1);
            }
            return;
        }
        if (args.Length >= 1 && args[0] == "/all-snapshots")
        {
            try
            {
                using (MainWindow window = new MainWindow(false))
                {
                    window.WindowState = FormWindowState.Normal;
                    window.ClientSize = new Size(1200, 750);
                    window.Show();
                    Application.DoEvents();
                    MethodInfo showPage = typeof(MainWindow).GetMethod(
                        "ShowPage", BindingFlags.Instance | BindingFlags.NonPublic);
                    for (int p = 0; p < 5; p++)
                    {
                        showPage.Invoke(window, new object[] { p });
                        Application.DoEvents();
                        using (Bitmap bitmap = new Bitmap(window.Width, window.Height))
                        {
                            window.DrawToBitmap(bitmap, new Rectangle(Point.Empty, window.Size));
                            bitmap.Save("dist\\test_page" + p + ".png", ImageFormat.Png);
                        }
                    }
                    window.Hide();
                    Console.WriteLine("Successfully saved all snapshots 0-4 to dist\\test_page*.png");
                }
                Environment.Exit(0);
            }
            catch (Exception ex)
            {
                System.IO.File.WriteAllText("dist\\crash.txt", ex.ToString() + (ex.InnerException != null ? "\r\nInner: " + ex.InnerException.ToString() : ""));
                Console.WriteLine("All snapshots error: " + ex);
                if (ex.InnerException != null) Console.WriteLine("Inner: " + ex.InnerException);
                Environment.Exit(1);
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

static class Settings
{
    public static string Folder() { return System.IO.Path.GetTempPath(); }
}

static class Program
{
    public static void Record(Exception ex) { }
}
