namespace MedCompare.Presentation;

public sealed partial class UiLanguage
{
    private static readonly Dictionary<string,(string Pl,string En)> AdditionalText=new()
    {
        ["Krótko o lekach"]=("Krótko o lekach","About the medicines"),
        ["Potwierdzam pokazane powiązanie soli/hydratu z substancją Checkera (bez równoważności dawki). Ponów sprawdzenie."]=("Potwierdzam pokazane powiązanie soli/hydratu z substancją Checkera (bez równoważności dawki). Ponów sprawdzenie.","I confirm the displayed salt/hydrate-to-checker link (not dose equivalence). Run the check again."),
        ["Ollama — konfiguracja"]=("Ollama — konfiguracja","Ollama configuration"),
        ["Włącz generowanie odpowiedzi przez Ollama"]=("Włącz generowanie odpowiedzi przez Ollama","Enable Ollama answer generation"),
        ["Adres serwera"]=("Adres serwera","Server address"),["Model"]=("Model","Model"),
        ["Limit czasu (30–600 sekund)"]=("Limit czasu (30–600 sekund)","Timeout (30–600 seconds)"),
        ["Zapisz ustawienia"]=("Zapisz ustawienia","Save settings"),["Tryb aplikacji"]=("Tryb aplikacji","Application mode"),
        ["Nazwa aplikacji"]=("Nazwa aplikacji","Application name"),["Tryb danych"]=("Tryb danych","Data mode"),["Rola systemu"]=("Rola systemu","System role"),
        ["Zasady bezpieczeństwa"]=("Zasady bezpieczeństwa","Usage limitations"),
        ["Te zasady są stałe i nie powinny być wyłączane przez użytkownika."]=("Te zasady są stałe i nie powinny być wyłączane przez użytkownika.","These limitations remain applicable regardless of configuration."),
        ["• System nie podejmuje autonomicznych decyzji klinicznych"]=("• System nie podejmuje autonomicznych decyzji klinicznych","• The application does not make autonomous clinical decisions"),
        ["• Brak danych w bazie nie oznacza bezpieczeństwa"]=("• Brak danych w bazie nie oznacza bezpieczeństwa","• Missing data does not establish safety"),
        ["• Opisy medyczne powinny być oparte na lokalnych źródłach"]=("• Opisy medyczne powinny być oparte na lokalnych źródłach","• Medical descriptions should be supported by local sources"),
        ["• Lekarz interpretuje wynik w kontekście pacjenta"]=("• Lekarz interpretuje wynik w kontekście pacjenta","• Results require interpretation in the patient's clinical context"),
        ["Zdalny adres oznacza wysyłanie pytania i fragmentów źródeł poza komputer. Nie podawaj danych pacjentów."]=("Zdalny adres oznacza wysyłanie pytania i fragmentów źródeł poza komputer. Nie podawaj danych pacjentów.","A remote endpoint sends questions and source passages outside this computer. Do not enter patient data."),
        ["Anuluj"]=("Anuluj","Cancel"),["Źródła"]=("Źródła","Sources"),["Sekcja"]=("Sekcja","Section"),["Status"]=("Status","Status"),
        ["Produkt"]=("Produkt","Product"),["Substancja czynna"]=("Substancja czynna","Active substance"),["Moc"]=("Moc","Strength"),
        ["Dokumenty"]=("Dokumenty","Documents"),["Szczegóły"]=("Szczegóły","Details"),["Odśwież"]=("Odśwież","Refresh"),
        ["Zapytaj Ollama (RAG)"]=("Zapytaj Ollama (RAG)","Ask Ollama (RAG)"),["Szukaj tylko źródeł"]=("Szukaj tylko źródeł","Search sources only"),
        ["Anuluj odpowiedź"]=("Anuluj odpowiedź","Cancel answer"),["Sprawdź parę (bez Ollama)"]=("Sprawdź parę (bez Ollama)","Check pair (without Ollama)"),
        ["Odpowiedź / wynik operacji"]=("Odpowiedź / wynik operacji","Answer / operation result"),["Znalezione źródła"]=("Znalezione źródła","Retrieved sources"),
        ["Otwórz źródło"]=("Otwórz źródło","Open source"),["Sprawdź interakcje"]=("Sprawdź interakcje","Check interactions")
    };
}
