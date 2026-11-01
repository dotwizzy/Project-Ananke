// Automation.cs - the machine adjusting itself to what is happening, so it
// does not have to be done by hand every time the charger comes out.
//
// Three kinds of rule, all optional:
//   - on battery / on mains: a profile and a refresh rate for each;
//   - apps: while a named program runs (a game, a render), a profile;
//   - Windows power mode follows the Lenovo profile.
//
// Rules act on CHANGES only. The decision is recomputed every few seconds,
// but applied only when the decided target differs from the last one
// applied - so choosing a profile by hand is respected until something
// actually happens (the charger, a game starting or ending), instead of
// being overwritten on the next tick.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

class AutomationRules
{
    public bool Enabled;
    public int ProfileOnMains = -1, ProfileOnBattery = -1;      // UI numbering, -1 leaves it alone
    public int RefreshOnMains = -1, RefreshOnBattery = -1;      // 1 highest, 0 lowest, -1 leaves it
    public bool SyncWindowsPowerMode;
    // No popups (Caps Lock, Fn keys, messages) while something is full
    // screen: a game that uses Caps Lock for an action would otherwise get
    // one at every press. On unless switched off.
    public bool QuietInFullScreen = true;
    public List<KeyValuePair<string, int>> Apps = new List<KeyValuePair<string, int>>();

    public struct Target
    {
        public int Profile;       // -1: no opinion
        public int RefreshHigh;   // -1: no opinion
        public string Reason;
        public bool ForApp;       // the profile comes from a running app's rule

        public bool SameAs(Target t) { return Profile == t.Profile && RefreshHigh == t.RefreshHigh; }
    }

    // What the machine should be doing right now. An app rule beats the
    // power source for the profile; the refresh rate always follows the
    // power source.
    public Target Decide(bool onMains, IEnumerable<string> runningProcesses)
    {
        Target t = new Target();
        t.Profile = -1; t.RefreshHigh = -1; t.Reason = "";
        if (!Enabled) return t;

        t.Profile = onMains ? ProfileOnMains : ProfileOnBattery;
        t.RefreshHigh = onMains ? RefreshOnMains : RefreshOnBattery;
        t.Reason = onMains ? "on mains" : "on battery";

        if (runningProcesses != null && Apps.Count > 0)
        {
            HashSet<string> running = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string p in runningProcesses) running.Add(Normalise(p));
            foreach (KeyValuePair<string, int> app in Apps)
                if (app.Value >= 0 && running.Contains(Normalise(app.Key)))
                {
                    t.Profile = app.Value;
                    t.Reason = app.Key + " is running";
                    t.ForApp = true;
                    break;
                }
        }
        return t;
    }

    // "Game.exe", "game" and "GAME.EXE" are one program.
    public static string Normalise(string name)
    {
        if (name == null) return "";
        name = name.Trim();
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 4);
        return name.ToLowerInvariant();
    }

    // ----------------------------------------------------------- the file
    //
    // Plain "key=value" lines, one "app=name:profile" line per app, so the
    // file can be read and fixed by hand. Unknown or malformed lines are
    // skipped rather than failing the whole file.

    public string Serialise()
    {
        StringBuilder s = new StringBuilder();
        s.AppendLine("# Project Ananke automation rules");
        s.AppendLine("enabled=" + (Enabled ? 1 : 0));
        s.AppendLine("profile.mains=" + ProfileOnMains);
        s.AppendLine("profile.battery=" + ProfileOnBattery);
        s.AppendLine("refresh.mains=" + RefreshOnMains);
        s.AppendLine("refresh.battery=" + RefreshOnBattery);
        s.AppendLine("windows.powermode=" + (SyncWindowsPowerMode ? 1 : 0));
        s.AppendLine("popups.fullscreen=" + (QuietInFullScreen ? "quiet" : "show"));
        foreach (KeyValuePair<string, int> app in Apps)
            s.AppendLine("app=" + app.Key + ":" + app.Value);
        return s.ToString();
    }

    public static AutomationRules Parse(string text)
    {
        AutomationRules r = new AutomationRules();
        if (text == null) return r;
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            string key = line.Substring(0, eq).Trim().ToLowerInvariant();
            string value = line.Substring(eq + 1).Trim();
            int n;
            bool isInt = int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n);
            switch (key)
            {
                case "enabled": if (isInt) r.Enabled = n != 0; break;
                case "profile.mains": if (isInt) r.ProfileOnMains = Clamp(n, 4); break;
                case "profile.battery": if (isInt) r.ProfileOnBattery = Clamp(n, 4); break;
                case "refresh.mains": if (isInt) r.RefreshOnMains = Clamp(n, 1); break;
                case "refresh.battery": if (isInt) r.RefreshOnBattery = Clamp(n, 1); break;
                case "windows.powermode": if (isInt) r.SyncWindowsPowerMode = n != 0; break;
                case "popups.fullscreen": r.QuietInFullScreen = !value.Equals("show", StringComparison.OrdinalIgnoreCase); break;
                case "app":
                    int colon = value.LastIndexOf(':');
                    int p;
                    if (colon > 0 && int.TryParse(value.Substring(colon + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out p)
                        && Clamp(p, 4) >= 0)
                        r.Apps.Add(new KeyValuePair<string, int>(value.Substring(0, colon).Trim(), p));
                    break;
            }
        }
        return r;
    }

    static int Clamp(int v, int max) { return v < 0 || v > max ? -1 : v; }

    public static AutomationRules Load(string path)
    {
        try { return File.Exists(path) ? Parse(File.ReadAllText(path)) : new AutomationRules(); }
        catch { return new AutomationRules(); }
    }

    public bool Save(string path)
    {
        try { File.WriteAllText(path, Serialise()); return true; }
        catch { return false; }
    }
}
