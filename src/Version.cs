// Version.cs - the identity of the executable.
//
// These are the attributes Windows reads in the file's Details tab and shows
// in Task Manager: without them the executable is anonymous. The number also
// answers "which build is this" when two of them are in circulation.

using System.Reflection;

[assembly: AssemblyTitle("Project Ananke")]
[assembly: AssemblyProduct("Project Ananke")]
[assembly: AssemblyDescription("Organon theion pros to panton kratein")]
[assembly: AssemblyCompany("")]
[assembly: AssemblyCopyright("")]
[assembly: AssemblyVersion(Version.Number)]
[assembly: AssemblyFileVersion(Version.Number)]

static class Version
{
    public const string Number = "2.0.0";

    // Which machine this build knows how to talk to. It is shown in the about
    // box and it is the first thing worth quoting in a bug report, because
    // every opcode below was measured on this one and nowhere else.
    public const string Edition = "Legion edition";
    public const string TestedOn = "Lenovo Legion 5 15AHP10 (83M0), BIOS RGCN35WW";

    // The motto, in one place, so the window and the installer cannot
    // disagree about it.
    public const string Description = "Organon theion pros to panton kratein";
}
