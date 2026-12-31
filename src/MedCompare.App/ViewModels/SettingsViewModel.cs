using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MedCompare.Infrastructure;
using Microsoft.Extensions.Configuration;

namespace MedCompare.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly UserSettingsStore _store;
    [ObservableProperty] private bool enabled;
    [ObservableProperty] private string endpoint;
    [ObservableProperty] private string model;
    [ObservableProperty] private string timeoutSeconds;
    [ObservableProperty] private string status = MedCompare.Localization.DiagnosticText.Get("Zmiany zaczną działać po ponownym uruchomieniu aplikacji.");
    public string SettingsPath => _store.FilePath;

    public SettingsViewModel(IConfiguration configuration, UserSettingsStore store)
    {
        _store = store;
        enabled = !bool.TryParse(configuration["Rag:Ollama:Enabled"], out var value) || value;
        endpoint = configuration["Rag:Ollama:Endpoint"] ?? "http://127.0.0.1:11434/";
        model = configuration["Rag:Ollama:Model"] ?? "qwen3:8b";
        timeoutSeconds = configuration["Rag:Ollama:TimeoutSeconds"] ?? "180";
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        try
        {
            if (!int.TryParse(TimeoutSeconds, out var timeout))
                throw new ArgumentException(MedCompare.Localization.DiagnosticText.Get("Limit czasu musi być liczbą całkowitą od 30 do 600."));
            await _store.SaveAsync(new(Enabled, Endpoint, Model, timeout));
            Status = MedCompare.Localization.DiagnosticText.Get("Zapisano ustawienia. Uruchom aplikację ponownie, aby je zastosować.");
        }
        catch (ArgumentException ex) { Status = ex.Message; }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        { Status = MedCompare.Localization.DiagnosticText.Get("Nie udało się zapisać ustawień. Sprawdź dostęp do pliku i wolne miejsce. Poprzedni zapis nie został celowo usunięty."); }
    }
}
