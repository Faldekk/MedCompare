using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows.Data;
using System.Windows.Markup;

namespace MedCompare.Presentation;

public sealed partial class UiLanguage : INotifyPropertyChanged
{
    public static UiLanguage Current { get; } = new();
    public string[] Languages { get; } = ["pl","en"];
    private string _language="pl";
    private string? _settingsPath;
    private bool _languageSaveFailed;
    public string PersistenceNotice => _languageSaveFailed ? this["LanguageSaveFailed"] : string.Empty;
    public event PropertyChangedEventHandler? PropertyChanged;
    public string Language
    {
        get=>_language;
        set
        {
            if(value is not ("pl" or "en")||value==_language)return;
            _language=value;
            MedCompare.Localization.DiagnosticText.Language=value;
            PropertyChanged?.Invoke(this,new(nameof(Language)));
            PropertyChanged?.Invoke(this,new("Item[]"));
            if(_settingsPath is not null)
            {
                var temporary = _settingsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath)!);
                    File.WriteAllText(temporary, JsonSerializer.Serialize(new { Language = value }));
                    File.Move(temporary, _settingsPath, true);
                    _languageSaveFailed = false;
                }
                catch(Exception error)when(error is IOException or UnauthorizedAccessException)
                { _languageSaveFailed = true; }
                finally
                {
                    try { File.Delete(temporary); }
                    catch(Exception error)when(error is IOException or UnauthorizedAccessException) { }
                }
            }
            PropertyChanged?.Invoke(this,new(nameof(PersistenceNotice)));
        }
    }
    public void Initialize(string path)
    {
        _settingsPath=null;
        _languageSaveFailed=false;
        try { if(File.Exists(path)){using var json=JsonDocument.Parse(File.ReadAllText(path));Language=json.RootElement.GetProperty("Language").GetString()??"pl";} }
        catch(Exception error)when(error is IOException or JsonException or KeyNotFoundException or InvalidOperationException or UnauthorizedAccessException) { }
        _settingsPath=path;
    }
    public string this[string key] => (Text.TryGetValue(key,out var value)||AdditionalText.TryGetValue(key,out value)||ScreenText.TryGetValue(key,out value))?Language=="en"?value.En:value.Pl:MedCompare.Localization.DiagnosticText.Get(key);

    public string TranslateDiagnostic(string value)
    {
        if (Text.ContainsKey(value) || AdditionalText.ContainsKey(value) || ScreenText.ContainsKey(value)) return this[value];
        foreach (var text in Text.Values.Concat(AdditionalText.Values).Concat(ScreenText.Values))
            if (value == text.Pl || value == text.En) return Language == "en" ? text.En : text.Pl;
        return MedCompare.Localization.DiagnosticText.TranslateExisting(value);
    }
    private static readonly Dictionary<string,(string Pl,string En)> Text=new()
    {
        ["Narzędzia kliniczne"]=("Narzędzia kliniczne","Clinical tools"),["Dane"]=("Dane","Data"),["System"]=("System","System"),
        ["Evidence Assistant"]=("Asystent źródeł","Evidence Assistant"),["ChPL Navigator"]=("Nawigator ChPL","SmPC Navigator"),
        ["Interaction Checker"]=("Interakcje lekowe","Interaction Checker"),["Polski Rejestr Leków"]=("Polski Rejestr Leków","Polish Drug Registry"),
        ["ICD Looker"]=("Wyszukiwarka ICD","ICD Lookup"),["Zarządzanie danymi"]=("Zarządzanie danymi","Data management"),
        ["Status bazy"]=("Status bazy","Database status"),["Database Status"]=("Status bazy","Database status"),
        ["Audit Log"]=("Dziennik zdarzeń","Audit log"),["Historia interakcji"]=("Historia interakcji","Interaction history"),["Interaction History"]=("Historia interakcji","Interaction history"),
        ["Ustawienia"]=("Ustawienia","Settings"),["Settings"]=("Ustawienia","Settings"),
        ["Język aplikacji"]=("Język aplikacji","Application language"),
        ["LanguageHint"]=("Zmiana działa od razu. Język danych ICD wybierasz oddzielnie w wyszukiwarce.","Applied immediately. Select the ICD data language separately in ICD Lookup."),
        ["LanguageSaveFailed"]=("Język zmieniono w tej sesji, ale nie udało się zapisać preferencji. Sprawdź dostęp do katalogu profilu.","Language changed for this session, but the preference could not be saved. Check access to the profile directory."),
        ["SettingsIntro"]=("Preferencje użytkownika i zasady działania MedCompare.","User preferences and MedCompare operating principles."),
        ["Wyszukiwarka kodów ICD-11"]=("Wyszukiwarka kodów ICD-11","ICD-11 code lookup"),["Kod, nazwa lub opis"]=("Kod, nazwa lub opis","Code, name or description"),
        ["Dział"]=("Dział","Chapter"),["Szukaj"]=("Szukaj","Search"),["Wyczyść"]=("Wyczyść","Clear"),["Wyniki"]=("Wyniki","Results"),
        ["Kod"]=("Kod","Code"),["Kod rodzica"]=("Kod rodzica","Parent code"),["Nazwa"]=("Nazwa","Name"),["Pełny opis"]=("Pełny opis","Full description"),
        ["Gotowe."]=("Gotowe.","Ready."),["Ładowanie działów ICD..."]=("Ładowanie działów ICD...","Loading ICD chapters..."),
        ["Wyszukiwanie kodów ICD..."]=("Wyszukiwanie kodów ICD...","Searching ICD codes..."),["Wyczyszczono."]=("Wyczyszczono.","Cleared."),
        ["Nie znaleziono kodów. Zmień zapytanie lub dział."]=("Nie znaleziono kodów. Zmień zapytanie lub dział.","No codes found. Change your query or chapter."),
        ["FoundCodes"]=("Znaleziono {0} kodów ICD.","Found {0} ICD codes."),["SearchFailed"]=("Nie udało się wyszukać kodów ICD. Spróbuj ponownie.","ICD lookup failed. Try again."),
        ["ChaptersFailed"]=("Nie udało się załadować działów ICD; możesz szukać bez filtra.","Could not load chapters; search without a filter."),
        ["Offline Clinical Decision Support"]=("Lokalny prototyp edukacyjny","Offline educational prototype")
    };
}

[MarkupExtensionReturnType(typeof(string))]
public sealed class UiTextExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var escaped=key.Replace("^","^^").Replace(",","^,").Replace("]","^]").Replace("[","^[");
        return new Binding($"[{escaped}]"){Source=UiLanguage.Current,Mode=BindingMode.OneWay}.ProvideValue(serviceProvider);
    }
}

public sealed class LanguageSelectionConverter : IValueConverter
{
    public object Convert(object value,Type targetType,object parameter,System.Globalization.CultureInfo culture)
        => string.Equals(value as string,parameter as string,StringComparison.Ordinal);
    public object ConvertBack(object value,Type targetType,object parameter,System.Globalization.CultureInfo culture)
        => value is true ? parameter : Binding.DoNothing;
}
