# Manifest datasetów / Dataset manifest

- [audited-snapshot.manifest.json](audited-snapshot.manifest.json): metadane konkretnej sprawdzonej kopii, bez danych pacjentów, haseł, ścieżek profilu ani pełnych tabel.
- [manifest.schema.json](manifest.schema.json): kontrakt formatu v1.
- [chebi-258.manifest.json](chebi-258.manifest.json): oficjalny słownik ChEBI 258, CC BY 4.0, sumy pobranych plików i wynik kontrolowanego importu wyłącznie na nowej kopii. Nie zmienia historycznego manifestu ani praw do innych datasetów.

Manifest nie zmienia bazy. `snapshot.sha256` opisuje cały zamknięty plik i jest przechowywany poza nim. `schemaMigrations` opisuje zaobserwowany stan schematu. Wersja formatu JSON nie jest wersją wydania DDInter/RPL/ICD.

`observedSources` i `observedSourceVersions` pokazują dosłowne etykiety zastane w bazie (maks. 50 wartości). `observedImportLexicalMin/Max` to porządek tekstowy SQL, nie zweryfikowany zakres chronologiczny — występują różne formaty dat. Żadne z tych pól nie jest potwierdzeniem daty publikacji upstream. Nieznane wersje, daty wydań, checksumy plików wejściowych i prawa do redystrybucji pozostają `null`, a pochodzenie ma status `unverified`.

## Powtórzenie audytu — z katalogu repozytorium

```powershell
dotnet run --project tools/MedCompare.Snapshot/MedCompare.Snapshot.csproj -c Release -- audit C:\Copies\snapshot.db C:\Reports\new-manifest.json
```

Wymagana jest jawna, samodzielna kopia (bez WAL/SHM), nigdy aktywna baza. Narzędzie używa `Mode=ReadOnly` i `query_only`, nie uruchamia inicjalizatora/migracji, odmawia nadpisania istniejącego manifestu i porównuje hash przed/po. Znane pary sprawdza agregatami całej tabeli; dodatkowo testuje oba kierunki zapytań repozytorium dla próby do 100 różnych par z pierwszych 100 poprawnie powiązanych rekordów. Próba zapytań nie zastępuje walidacji wszystkich wariantów nazw.

Dokładny duplikat to grupa jednakowych wartości wszystkich kolumn poza `id`; lista kolumn jest zapisana w raporcie. Powtórzenia tej samej nieukierunkowanej pary/źródła/severity są liczone osobno od dokładnych duplikatów. Konflikty severity między źródłami nie są automatycznie rozstrzygane ani usuwane.

Oficjalne [warunki DDInter 2.0](https://ddinter2.scbdd.com/terms/) wskazują CC BY-NC-SA 4.0. To informacja o warunkach upstream, a nie dowód pochodzenia konkretnego eksportu ani zgoda na dystrybucję połączonej bazy. [Przegląd praw i ograniczeń](../DATA_PROVENANCE.md) rozdziela DDInter, WHO, polskie tłumaczenie, EMA, RPL i dokumenty ChPL.

[local-artifacts.review.json](local-artifacts.review.json) jest oddzielnym rejestrem czterech lokalnych CSV: SHA-256, rozmiar, rzeczywiście sparsowane rekordy oraz braki w łańcuchu pochodzenia. Nie zmienia historycznego manifestu snapshotu ani jego statusów `unverified`; nie zawiera surowych danych klinicznych. Równość licznika CSV z licznikiem logicznych par snapshotu nie dowodzi identyczności treści. Brak oryginalnego URL/wydania/importera pozostaje jawną bramką dystrybucji.

## English

This external version-1 JSON manifest records one audited standalone snapshot, its checksum, observed schema migrations, table counts, source labels, pair statistics and normalization checks. Unknown provenance is explicit; import timestamps and database labels are not promoted to verified upstream releases. No clinical rows are modified. Source licences remain separate from any future code licence.

The audit CLI opens only an explicit copy read-only, rejects WAL/SHM sidecars, checks the file hash before/after, and creates a new manifest without overwriting. Snapshot acceptance is technical, not clinical validation. Repeat it for each new dataset; this file is not a claim about a user's current database.
