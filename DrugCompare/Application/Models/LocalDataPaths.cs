using System.IO;

namespace DrugCompare.Application.Models;

// Set only for an explicitly isolated process (portable acceptance, test profile).
// No override preserves the established desktop data location.
public static class LocalDataPaths
{
    public static string Root => ResolveRoot(Environment.GetEnvironmentVariable("CLINICDADDY_DATA_ROOT"),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    public static string ResolveRoot(string? overridePath, string localApplicationData)
    {
        if (string.IsNullOrWhiteSpace(overridePath)) return Path.Combine(localApplicationData, "ClinicDaddy");
        if (!Path.IsPathFullyQualified(overridePath)) throw new ArgumentException("CLINICDADDY_DATA_ROOT must be an absolute path.");
        return Path.GetFullPath(overridePath);
    }
}
