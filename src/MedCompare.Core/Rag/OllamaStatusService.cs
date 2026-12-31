using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using MedCompare.Application.Services.Contracts.Rag;
using Microsoft.Extensions.Configuration;

namespace MedCompare.Application.Services.Implementations.Rag;

public sealed class OllamaStatusService(HttpClient client, IConfiguration configuration) : IOllamaStatusService
{
    public async Task<OllamaStatus> CheckAsync(CancellationToken cancellationToken = default)
    {
        var model = configuration["Rag:Ollama:Model"] ?? "qwen3:8b";
        if (bool.TryParse(configuration["Rag:Ollama:Enabled"], out var enabled) && !enabled)
            return new(OllamaState.Disabled, model, MedCompare.Localization.DiagnosticText.Get("Generowanie odpowiedzi jest wyłączone. Wyszukiwanie źródeł działa lokalnie."));

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            var endpoint = new Uri(configuration["Rag:Ollama:Endpoint"] ?? "http://127.0.0.1:11434/");
            if (endpoint.Scheme is not ("http" or "https"))
                return new(OllamaState.Error, model, MedCompare.Localization.DiagnosticText.Get("Adres Ollama musi zaczynać się od http:// lub https://."));
            using var response = await client.GetAsync(new Uri(endpoint, "api/tags"), timeout.Token);
            if (!response.IsSuccessStatusCode)
                return new(OllamaState.Error, model, MedCompare.Localization.DiagnosticText.Get("Ollama zwróciła HTTP {0}. Sprawdź jej adres i uruchom ją ponownie.", (int)response.StatusCode));
            var result = await response.Content.ReadFromJsonAsync<ModelList>(cancellationToken: timeout.Token);
            if (result?.Models is null)
                return new(OllamaState.Error, model, MedCompare.Localization.DiagnosticText.Get("Serwer zwrócił nieprawidłową listę modeli."));
            var configuredName = Normalize(model);
            var found = result.Models.Any(x => Normalize(x.Name ?? x.Model ?? "") == configuredName);
            return found
                ? new(OllamaState.Ready, model, MedCompare.Localization.DiagnosticText.Get("Ollama dostępna • model {0} jest zainstalowany.", model))
                : new(OllamaState.ModelMissing, model, MedCompare.Localization.DiagnosticText.Get("Ollama działa, ale brakuje modelu {0}. Pobierz go poleceniem: ollama pull {1}", model, model));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(OllamaState.Unavailable, model, MedCompare.Localization.DiagnosticText.Get("Ollama nie odpowiedziała w ciągu 5 sekund. Uruchom Ollama i sprawdź połączenie ponownie."));
        }
        catch (HttpRequestException)
        {
            return new(OllamaState.Unavailable, model, MedCompare.Localization.DiagnosticText.Get("Brak połączenia z Ollama. Uruchom aplikację Ollama, a następnie sprawdź połączenie."));
        }
        catch (JsonException)
        {
            return new(OllamaState.Error, model, MedCompare.Localization.DiagnosticText.Get("Serwer nie zwrócił prawidłowej listy modeli Ollama. Sprawdź skonfigurowany adres."));
        }
        catch (UriFormatException)
        {
            return new(OllamaState.Error, model, MedCompare.Localization.DiagnosticText.Get("Adres Ollama w konfiguracji jest nieprawidłowy."));
        }
    }

    private static string Normalize(string name) => (name.Contains(':') ? name : name + ":latest").ToLowerInvariant();
    private sealed class ModelList { public List<ModelItem>? Models { get; set; } }
    private sealed class ModelItem { public string? Name { get; set; } public string? Model { get; set; } }
}
