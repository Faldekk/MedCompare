using System.IO;
using System.Text.Json;

namespace MedCompare.Infrastructure;

public sealed record OllamaUserSettings(bool Enabled, string Endpoint, string Model, int TimeoutSeconds)
{
    public OllamaUserSettings Validate()
    {
        if (!Uri.TryCreate(Endpoint.Trim(), UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("http" or "https") || string.IsNullOrEmpty(uri.Host) ||
            !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment) || Endpoint.Any(char.IsControl))
            throw new ArgumentException(MedCompare.Localization.DiagnosticText.Get("Podaj adres HTTP(S) Ollama bez hasła, parametrów ani fragmentu."));
        if (string.IsNullOrWhiteSpace(Model) || Model.Length > 200 || Model.Any(char.IsWhiteSpace) || Model.Any(char.IsControl))
            throw new ArgumentException(MedCompare.Localization.DiagnosticText.Get("Podaj nazwę modelu bez spacji, np. qwen3:8b (maksymalnie 200 znaków)."));
        if (TimeoutSeconds is < 30 or > 600)
            throw new ArgumentException(MedCompare.Localization.DiagnosticText.Get("Limit czasu musi wynosić od 30 do 600 sekund."));
        return this with { Endpoint = uri.AbsoluteUri.TrimEnd('/') + "/", Model = Model.Trim() };
    }
}

public sealed class UserSettingsStore
{
    public static string DefaultPath => Path.Combine(
        MedCompare.Application.Models.LocalDataPaths.Root, "user-settings.json");
    public string FilePath { get; }
    public UserSettingsStore() : this(DefaultPath) { }
    public UserSettingsStore(string filePath) => FilePath = filePath;

    public async Task SaveAsync(OllamaUserSettings settings)
    {
        settings = settings.Validate();
        var directory = Path.GetDirectoryName(Path.GetFullPath(FilePath))!;
        Directory.CreateDirectory(directory);
        var temporaryPath = Path.Combine(directory, $".settings-{Guid.NewGuid():N}.tmp");
        try
        {
            var json = JsonSerializer.Serialize(new { Rag = new { Ollama = settings } },
                new JsonSerializerOptions { WriteIndented = true });
            await File.WriteAllTextAsync(temporaryPath, json);
            File.Move(temporaryPath, FilePath, overwrite: true);
        }
        finally { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); }
    }
}
