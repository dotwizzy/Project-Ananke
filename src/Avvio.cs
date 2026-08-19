// Avvio.cs - l'avvio con Windows resta una scelta.
//
// L'app parte da un task pianificato (e l'unico modo di avere i privilegi
// alti che servono a vedere hpqBIntM senza un UAC a ogni accesso), quindi
// accendere e spegnere l'avvio automatico vuol dire abilitare o disabilitare
// quel task. Si passa da schtasks perche non c'e il modulo ScheduledTasks di
// PowerShell da chiamare, e perche l'app gira gia elevata: il comando riesce
// senza chiedere niente all'utente.

using System;
using System.Diagnostics;
using System.Windows.Forms;

static class Avvio
{
    const string TASK = "ProjectAnanke";

    static string Esegui(string argomenti)
    {
        try
        {
            var p = new Process();
            p.StartInfo = new ProcessStartInfo("schtasks.exe", argomenti)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            p.Start();
            string uscita = p.StandardOutput.ReadToEnd();
            p.WaitForExit(5000);
            return uscita;
        }
        catch { return ""; }
    }

    // Si legge dall'XML, non dall'elenco a video: quello e tradotto nella
    // lingua di Windows ("Disabilitato", "Disabled", ...) e confrontare
    // stringhe localizzate e un modo sicuro di sbagliare.
    public static bool Attivo()
    {
        string xml = Esegui("/query /tn \"" + TASK + "\" /xml ONE");
        if (string.IsNullOrEmpty(xml)) return false;
        if (xml.IndexOf("<Enabled>false</Enabled>", StringComparison.OrdinalIgnoreCase) >= 0) return false;
        // Senza un innesco al logon il task esiste ma non parte da solo.
        return xml.IndexOf("LogonTrigger", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    // Accendere l'avvio automatico non e solo "abilita il task": qui il task
    // poteva esistere SENZA innesco al logon (era il caso in sviluppo, veniva
    // lanciato a mano), e in quel caso abilitarlo non avrebbe cambiato nulla.
    // Percio quando si accende il task viene riscritto con l'innesco giusto.
    public static void Imposta(bool acceso)
    {
        if (!acceso) { Esegui("/change /tn \"" + TASK + "\" /disable"); return; }

        string exe = Application.ExecutablePath;
        Esegui("/create /f /tn \"" + TASK + "\""
             + " /tr \"\\\"" + exe + "\\\" /vassoio\""
             + " /sc onlogon /rl highest");
        Esegui("/change /tn \"" + TASK + "\" /enable");
    }
    public static bool Esiste()
    {
        return !string.IsNullOrEmpty(Esegui("/query /tn \"" + TASK + "\" /xml ONE"));
    }
}
