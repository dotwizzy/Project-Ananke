// Lavoro.cs - quello che l'installatore fa davvero.
//
// Separato dalla finestra apposta: cosi si legge in fila cosa tocca del
// sistema, senza cercarlo in mezzo al codice dei pulsanti. In tutto sono
// quattro cose: una cartella in Program Files, un'attivita pianificata, un
// collegamento nel menu Start e una voce in "App installate".
//
// Non si scrive niente nel registro fuori dalla chiave di disinstallazione,
// non si installano servizi ne driver, e le impostazioni dell'utente restano
// in %LOCALAPPDATA%\ananke, fuori da qui.

using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using Microsoft.Win32;

static class Lavoro
{
    public delegate void Passo(int quanto, string cosa);

    // --------------------------------------------------------------- installa
    public static void Installa(string dove, bool conAvvio, bool conMenu, Passo avanti)
    {
        avanti(5, "closing the running copy");
        Chiudi();

        avanti(20, "copying files");
        Directory.CreateDirectory(dove);
        Scompatta(dove);

        // L'installatore si copia dentro: e lui stesso il disinstallatore, e
        // la voce in "App installate" deve puntare a qualcosa che resta.
        string mio = Assembly.GetExecutingAssembly().Location;
        string copia = Path.Combine(dove, "Setup.exe");
        if (!string.Equals(mio, copia, StringComparison.OrdinalIgnoreCase))
            File.Copy(mio, copia, true);

        avanti(55, "registering startup");
        RegistraAttivita(Path.Combine(dove, "Ananke.exe"), dove, conAvvio);

        avanti(75, "creating shortcut");
        if (conMenu) Collegamento(dove);

        avanti(88, "registering in Installed apps");
        VoceDisinstallazione(dove, copia);

        avanti(96, "starting");
        Esegui("schtasks.exe", "/run /tn \"" + Programma.TASK + "\"");
        avanti(100, "done");
    }

    // --------------------------------------------------------------- rimuovi
    public static void Rimuovi(Passo avanti)
    {
        avanti(10, "closing");
        Chiudi();

        avanti(35, "removing startup");
        Esegui("schtasks.exe", "/delete /f /tn \"" + Programma.TASK + "\"");

        avanti(55, "removing shortcut");
        try { File.Delete(PercorsoCollegamento()); } catch { }

        avanti(70, "removing the entry from Installed apps");
        try { Registry.LocalMachine.DeleteSubKeyTree(Programma.CHIAVE, false); } catch { }

        avanti(85, "removing files");
        // La cartella non si puo cancellare da dentro: questo eseguibile ci
        // sta dentro e Windows lo tiene aperto finche gira. La si affida a un
        // comando che aspetta la nostra uscita e poi la porta via.
        string dove = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        var p = new ProcessStartInfo("cmd.exe",
            "/c timeout /t 3 /nobreak >nul & rmdir /s /q \"" + dove + "\"")
        { UseShellExecute = false, CreateNoWindow = true };
        try { Process.Start(p); } catch { }
        avanti(100, "done");
    }

    // ----------------------------------------------------------------- pezzi
    static void Chiudi()
    {
        foreach (var p in Process.GetProcessesByName("Ananke"))
        { try { p.Kill(); p.WaitForExit(4000); } catch { } }
        System.Threading.Thread.Sleep(600);
    }

    // Il programma sta dentro questo eseguibile come risorse incorporate, con
    // il percorso relativo scritto nel nome: "payload/resources/icons/gpu.png"
    // finisce in "<dove>\resources\icons\gpu.png".
    static void Scompatta(string dove)
    {
        var asm = Assembly.GetExecutingAssembly();
        foreach (string nome in asm.GetManifestResourceNames())
        {
            if (!nome.StartsWith("payload/")) continue;
            string relativo = nome.Substring("payload/".Length).Replace('/', '\\');
            string destinazione = Path.Combine(dove, relativo);
            Directory.CreateDirectory(Path.GetDirectoryName(destinazione));
            using (var s = asm.GetManifestResourceStream(nome))
            using (var d = File.Create(destinazione))
                s.CopyTo(d);
        }
    }

    // L'attivita pianificata e il modo di avere privilegi alti senza un UAC a
    // ogni avvio: l'interfaccia WMI del BIOS HP da utente normale non e
    // nemmeno visibile. Esiste sempre, anche con l'avvio automatico spento -
    // in quel caso semplicemente non ha un innesco, e serve solo al
    // collegamento del menu Start per lanciare l'app gia elevata.
    static void RegistraAttivita(string exe, string dove, bool alLogon)
    {
        string utente = Environment.UserDomainName + "\\" + Environment.UserName;
        string innesco = alLogon
            ? "$i = New-ScheduledTaskTrigger -AtLogOn -User '" + utente + "'; "
            : "$i = $null; ";
        string comando =
            "$a = New-ScheduledTaskAction -Execute '" + exe + "' -Argument '/vassoio' -WorkingDirectory '" + dove + "'; "
          + innesco
          + "$c = New-ScheduledTaskPrincipal -UserId '" + utente + "' -LogonType Interactive -RunLevel Highest; "
          + "$s = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries "
          + "-ExecutionTimeLimit ([TimeSpan]::Zero) -MultipleInstances IgnoreNew -StartWhenAvailable; "
          + "Unregister-ScheduledTask -TaskName '" + Programma.TASK + "' -Confirm:$false -EA SilentlyContinue; "
          + "if ($i) { Register-ScheduledTask -TaskName '" + Programma.TASK + "' -Action $a -Trigger $i -Principal $c -Settings $s "
          + "-Description '" + Programma.NOME + " - native control for HP OMEN laptops' | Out-Null } "
          + "else { Register-ScheduledTask -TaskName '" + Programma.TASK + "' -Action $a -Principal $c -Settings $s "
          + "-Description '" + Programma.NOME + " - native control for HP OMEN laptops' | Out-Null }";
        Esegui("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"" + comando + "\"");
    }

    static string PercorsoCollegamento()
    {
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
            Programma.NOME + ".lnk");
    }

    // Il collegamento punta a schtasks, non all'eseguibile: lanciato a mano
    // l'exe non sarebbe elevato e non vedrebbe il BIOS. Cosi un doppio click
    // apre l'app con i privilegi giusti e senza chiedere niente.
    static void Collegamento(string dove)
    {
        string lnk = PercorsoCollegamento();
        string exe = Path.Combine(dove, "Ananke.exe");
        string comando =
            "$s = (New-Object -ComObject WScript.Shell).CreateShortcut('" + lnk + "'); "
          + "$s.TargetPath = '" + Environment.GetFolderPath(Environment.SpecialFolder.System) + "\\schtasks.exe'; "
          + "$s.Arguments = '/run /tn \"" + Programma.TASK + "\"'; "
          + "$s.WorkingDirectory = '" + dove + "'; "
          + "$s.IconLocation = '" + exe + ",0'; "
          + "$s.Description = '" + Programma.MOTTO + "'; "
          + "$s.WindowStyle = 7; $s.Save()";
        Esegui("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"" + comando + "\"");
    }

    static void VoceDisinstallazione(string dove, string setup)
    {
        using (var k = Registry.LocalMachine.CreateSubKey(Programma.CHIAVE))
        {
            if (k == null) return;
            string versione = "1.0.0";
            try { versione = FileVersionInfo.GetVersionInfo(Path.Combine(dove, "Ananke.exe")).FileVersion; }
            catch { }
            long peso = 0;
            try
            {
                foreach (var f in Directory.GetFiles(dove, "*", SearchOption.AllDirectories))
                    peso += new FileInfo(f).Length;
            }
            catch { }
            k.SetValue("DisplayName", Programma.NOME);
            k.SetValue("DisplayVersion", versione);
            k.SetValue("DisplayIcon", Path.Combine(dove, "Ananke.exe"));
            k.SetValue("InstallLocation", dove);
            k.SetValue("UninstallString", "\"" + setup + "\" /uninstall");
            k.SetValue("Publisher", Programma.NOME);
            k.SetValue("Comments", Programma.MOTTO);
            k.SetValue("EstimatedSize", (int)(peso / 1024), RegistryValueKind.DWord);
            k.SetValue("NoModify", 1, RegistryValueKind.DWord);
            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }
    }

    static void Esegui(string programma, string argomenti)
    {
        var i = new ProcessStartInfo(programma, argomenti)
        { UseShellExecute = false, CreateNoWindow = true };
        using (var p = Process.Start(i)) { if (p != null) p.WaitForExit(30000); }
    }
}
