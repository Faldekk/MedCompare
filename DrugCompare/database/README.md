# Schemat SQLite / SQLite schema

Ten katalog zawiera wyłącznie wersjonowane DDL aplikacji i triggery FTS, bez rekordów klinicznych, dumpów i sekretów.

Kolejność migracji:

1. `migrations/000_core_schema.sql` — substancje, leki, powiązania, synonimy, interakcje, ICD, RPL, historia i audyt.
2. `schema_sqlite.sql` / `001_knowledge_base` — dokumenty ChPL, sekcje, chunki, FTS i triggery.
3. Migracje 002–004 — metadane kliniczne/przeglądu i powiązanie chunków z sekcjami.

Każda migracja i jej wpis do `schema_migrations` są zatwierdzane w tej samej transakcji. Powtórny start pomija zastosowane migracje. `000` używa `CREATE ... IF NOT EXISTS`, nie kopiuje, nie normalizuje ani nie deduplikuje istniejących danych. Nie naprawia arbitralnego uszkodzonego/starszego schematu pozbawionego wymaganych kolumn.

Jedyne źródło SQL to `../src/MedCompare.Sqlite/database/` (ścieżka względem operacyjnego katalogu `DrugCompare/`). Projekt Sqlite kopiuje SQL-e do wyjścia zależnych projektów: WPF, testów i narzędzia Snapshot. Obraz backendu otrzymuje je z projektu Sqlite, ale host odczytowy nadal nie uruchamia migracji. Ten katalog zawiera wyłącznie dokumentację zgodności, nie drugą kopię schematu.

## Jawne utworzenie pustej bazy — tylko narzędzie developerskie/testowe

Z katalogu aplikacji:

```powershell
dotnet run --project ../tools/MedCompare.Snapshot/MedCompare.Snapshot.csproj -c Release -- schema C:\Temp\new-empty.db
```

Wymagana jest nowa ścieżka bezwzględna poza standardowym aktywnym profilem. Narzędzie odmawia nadpisania i przejścia przez dowiązania. Buduje schemat w unikalnym pliku tymczasowym, sprawdza integralność i przenosi go dopiero po sukcesie. Baza nie ma datasetów ani wektorów. Zwykły start WPF nadal wymaga poprawnej bazy startowej i nie tworzy pustej bazy w zastępstwie brakujących danych.

## Weryfikacja świeżego źródła

```powershell
pwsh -File scripts/Test-CleanClone.ps1
```

Skrypt tworzy prywatny indeks Git z bieżącym stanem źródeł i tymczasowy commit/ref, nie zmienia `main` ani indeksu użytkownika. Następnie wykonuje prawdziwy płytki klon lokalnego repozytorium i sprawdza build, testy oraz komendy schema/audit. Nie kopiuje ignorowanych baz, konfiguracji, eksportów ani `bin/obj`. Wynik i klon zostają w ignorowanym `reports/clean-clone-*`; tymczasowy ref źródłowy jest usuwany z kontrolą jego wartości. To nie jest commit wydania ani push. NuGet przy pierwszym restore może wymagać internetu.

## English

Only application schema/migration SQL is tracked; broad SQL dump ignores remain in place. The explicit `schema` CLI creates a new, empty, integrity-checked database atomically and refuses existing destinations or the default active profile. It does not import clinical data or alter ordinary desktop startup policy. `Test-CleanClone.ps1` tests a shallow local clone of a temporary working-tree candidate without changing main or the user's staging index.
