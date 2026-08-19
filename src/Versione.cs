// Versione.cs - identita dell'eseguibile.
//
// Sono gli attributi che Windows legge nella scheda Dettagli del file e che
// compaiono nel Task Manager: senza, l'exe risultava anonimo. La versione
// serve anche a sapere quale build gira quando ce ne sono due in giro.

using System.Reflection;

[assembly: AssemblyTitle("Project Ananke")]
[assembly: AssemblyProduct("Project Ananke")]
[assembly: AssemblyDescription("Organon theion pros to panton kratein")]
[assembly: AssemblyCompany("")]
[assembly: AssemblyCopyright("")]
[assembly: AssemblyVersion(Versione.Numero)]
[assembly: AssemblyFileVersion(Versione.Numero)]

static class Versione
{
    public const string Numero = "1.0.0";
}
