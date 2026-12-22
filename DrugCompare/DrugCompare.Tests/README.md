# Testy / Tests

## Powtarzalny przebieg / Reproducible run

Najprostszy niezależny zestaw, również gdy polityka Windows blokuje skrypty:

```powershell
dotnet test DrugCompare.Tests/DrugCompare.Tests.csproj -c Release --filter "TestCategory=Deterministic" --logger trx --results-directory TestResults
```

Jeżeli system blokuje `.ps1`, nie zmieniaj automatycznie jego polityki. / If Windows blocks scripts, use the direct contract-test command above without changing execution policy.

```powershell
powershell -File scripts/Test-Offline.ps1
powershell -File scripts/Test-Offline.ps1 -ContractsOnly
```

Uruchamiaj z katalogu aplikacji. Skrypt usuwa flagi operacyjne tylko na czas procesu i potem je przywraca. Nie uruchamia importu, indeksowania ani rzeczywistej Ollama. Przy pierwszym odtworzeniu zależności NuGet może wymagać sieci; wykonanie testów nie wymaga modelu. Wynik i liczby testów zapisuje MSTest w `TestResults/*.trx`; kod wyjścia różny od zera oznacza błąd.

`Contracts/GeneralContractTests.cs` sprawdza zamkniętą macierz polityki statusów, identyfikatory i dosłowność cytatów, znane wartości wektorów oraz niezmienniki fuzji wyników dla stałych ziaren losowania. Dane są syntetyczne. Oczekiwany wynik jest wyliczany z jawnego kontraktu, nie oceniany przez model ani asystenta. Nie potwierdza to prawdziwości porad medycznych.

Pozostałe pliki sprawdzają repozytoria na tymczasowym SQLite, stany ViewModeli, anulowanie, historię, backupy, ustawienia, parser i układ WPF. Testy z `Operations/` oraz metody live wymagają jawnych flag; domyślnie są pomijane. Nie ustawiaj tych flag w zwykłym CI. Nowe testy mają używać fixture, atrap HTTP i tymczasowych baz, nigdy produkcyjnej bazy użytkownika.

## English

The commands above run reproducible tests without operational flags, real Ollama calls, imports or indexing. NuGet restore may require network access initially. MSTest writes machine-readable TRX results and a nonzero exit code indicates failure.

General contract tests use synthetic fixtures, an exhaustive status matrix, literal citation checks, known vector values and fixed-seed fusion invariants. No AI judge is involved. Other tests cover temporary SQLite repositories, ViewModel state, cancellation, history, backups, settings, parsing and WPF layout. Explicitly enabled operational/live tests are separate from routine regression. Technical correctness is not clinical validation.
