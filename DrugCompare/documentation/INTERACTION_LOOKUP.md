# Dobór interakcji / Interaction lookup

Obie ścieżki SQLite (ID i nazwy), sortowanie wyników, podsumowania/audyt/raport UI oraz zapis najwyższej severity w historii używają jednej polityki `InteractionSeverity.GetRank` z Core. Ranking jest niezależny od wielkości liter i skrajnych spacji:

| Severity / alias | Ranking |
| --- | --- |
| Contraindicated / X | 5 |
| Major / D | 4 |
| Moderate / C | 3 |
| Minor / B | 2 |
| A | 1 |
| Unknown, NULL, inne | 0 |

W zapytaniu SQLite przy remisie wybierane jest źródło w porządku ordinalnym (najpierw lowercase/trim, potem oryginalny zapis), następnie najmniejsze ID rekordu. Kierunek pary i kolejność wstawienia rekordów z tymi samymi ID nie zmieniają wyniku. Podsumowania UI i historia zachowują kolejność wejściową dla równych rang; nie wprowadzają nowej polityki rozstrzygania źródeł. Ranking to polityka prezentacji, nie kliniczne rozstrzygnięcie sprzecznych źródeł. Ranga 0 nie oznacza bezpieczeństwa. Rekordy nie są usuwane ani scalane; oryginalna severity pozostaje widoczna.

`InteractionSeverityTests` niezależnie sprawdza oczekiwane rangi i aliasy, kultury tr-TR/pl-PL/en-US, SQL po ID i nazwach oraz zgodność niesortowanych wyników UI z rzeczywistym zapisem historii w syntetycznej bazie. Dotychczasową rozbieżność unknown=1 w UI/historii usunięto: wszystkie warstwy stosują unknown=0, jak repozytorium. Nie ma migracji ani przepisywania istniejących rekordów historii.

Nazwy wejściowe i przechowywane klucze są porównywane wspólną funkcją: lowercase invariant, ASCII myślnik/podkreślenie na spację, redukcja whitespace. Polskie znaki pozostają znaczące. Nie zmieniamy zapisanych `normalized_name`. Wiele lokalnych ID można uwzględnić w dopasowaniu tylko wtedy, gdy wszystkie mają identyczny, niepusty identyfikator o formacie `DDInter[0-9]+` oraz zgodną z kluczem znormalizowaną nazwę wyświetlaną. Inne kolizje zatrzymują dopasowanie. Znane ID są nadrzędne: brak interakcji po dwóch ID nie uruchamia zastępowania substancji przez nazwy. Przy pojedynczym ID zapytanie pozostaje ograniczone do tego konkretnego ID.

Funkcje SQLite są rejestrowane tylko na połączeniu repozytorium. Nie ma migracji ani przebudowy indeksów. Resolver skanuje klucze substancji, następnie zapytanie o interakcje używa parametryzowanych list ID, zamiast normalizować nazwy dla całej tabeli interakcji. Przy równoważnych ID stosowany jest wspólny ranking severity/źródło/ID; żadne rekordy nie są scalane ani usuwane. Brak wyniku, również przy niejednoznacznej nazwie, nigdy nie oznacza bezpieczeństwa połączenia leków.

Testy `InteractionDeterminismTests` używają wyłącznie syntetycznych baz tymczasowych: symetria A–B/B–A, konflikty i aliasy severity, remis źródeł/ID, odwrotna kolejność INSERT, NULL/unknown, myślniki, podkreślenia, whitespace, polskie znaki, kolizje nazw i brak pary.

English: both lookup paths share a severity ranking and stable source/record-ID tie-breaker. Duplicate local rows may participate in name lookup only when their nonempty DDInter identity and normalized display names agree. Conflicting or missing upstream identifiers remain ambiguous. No rows are merged; explicit IDs remain authoritative. Missing evidence does not establish safety.

## Komunikaty dopasowania / Lookup diagnostics

`ActiveSubstanceItem.MatchStatus` przekazuje diagnostykę osobno od tekstu pochodzenia `Source`. Dla grupy kolidujących nazw rozróżniamy `ConflictingUpstreamIds`, `MissingUpstreamId`, `InvalidUpstreamId` i `AmbiguousName`. Zgodne duplikaty pozostają `Matched`; pojedynczy rekord może być dopasowany po lokalnym ID także bez ID upstream. `NotFound` nadal umożliwia dotychczasowy wpis ręczny i nie jest mylony z konfliktem tożsamości. Status dopasowania nie jest statusem weryfikacji klinicznej ani `review_status` źródeł RAG.

Interaction Checker pokazuje przy polu nazwy konkretny powód i wskazówkę: wyszukać konkretny preparat oraz wybrać wykrytą substancję z lokalnym ID albo zweryfikować dane źródłowe. Nierozstrzygnięty wpis nie jest automatycznie dodawany; tekst zapytania pozostaje do poprawienia. Akceptacja pojedyncza/zbiorcza i sprawdzenie interakcji mają tę samą blokadę, także gdy nierozstrzygnięty model został wstawiony do listy inną ścieżką. Stary wynik jest unieważniany zamiast prezentowania go jako sprawdzenia nowego wpisu. Ostrzeżenie zawiera informację, że brak dopasowania nie oznacza braku interakcji ani bezpieczeństwa; jest zachowane także w raporcie. Poprawne ponowne dopasowanie i wyczyszczenie przypadku usuwają ostrzeżenie.

Testy `SubstanceResolutionTests` używają syntetycznych SQLite i atrap usług. Sprawdzają powody konfliktu, warianty spacji/myślników, zgodne aliasy, brak zapisów i wywołań sprawdzania dla nierozstrzygniętych modeli, ponowną próbę, raport oraz SHA-256 kopii przed/po odczycie. `ViewLoadingTests` sprawdza binding, zawijanie i ukrywanie komunikatu WPF bez uruchamiania produkcyjnego App.

English: typed match diagnostics distinguish identity conflicts from missing names without parsing provenance text. Unresolved collisions cannot be silently accepted or checked; the UI explains the reason and an available next step, preserves the query, invalidates old results and never implies safety. Equivalent aliases and explicit local identities remain supported. No database merge, schema migration or upstream-ID rewrite is performed.

## Pierwszy audyt 65 nazw — stan przed obsługą równoważnych ID

Snapshot `docker-standalone-20261222-153104.db`, 3 628 substancji. SHA-256 przed i po: `8C94DD68B3E7B2B95D2C542FDE4A3D2E2D6CBF5C9230F60B9C33EED3D1D31A73`. `PRAGMA integrity_check`: `ok`.

Sprawdzono 65/65 kluczy z myślnikiem, dla każdego jednego rzeczywistego partnera (preferując jednoznaczną nazwę partnera), 4 zapisy nazwy w obu kierunkach (520 prób), plus symetrię po ID. Wszystkie 65 par ma zgodną symetrię po ID. Brak błędów wykonania i nieoczekiwanych wyników według polityki kolizji.

- 58 kluczy ma więcej niż jeden ID po normalizacji. Przykład: `Interferon beta-1a`, ID 6 i 2520, identyczny zapis nazwy i klucza. To nie jest wyłącznie problem zamiany myślnika.
- Z pozostałych 7 kluczy: 6 ma jedynie partnerów o kolidujących nazwach w tej próbie; 1 para daje zgodny wynik po nazwach i ID (`Pfizer-BioNTech Covid-19 Vaccine`, ID 1922, partner ID 35).
- Łącznie 64/65 par jest odrzucanych w ścieżce bez ID jako niejednoznaczne; nie są to 64 znalezione interakcje. Ścieżka z jawnymi ID działa. Dane nie zostały scalone ani zmienione.

Pełny lokalny raport: `reports/p02-name-verification-complete.json` (poza Git, zawiera listy kolidujących ID). Pierwszy przebieg `p02-name-verification.json` celowo zachowano: wykazał, że założenie o jednoznaczności wszystkich 65 nazw jest fałszywe. Wynik końcowy rozróżnia zgodne dopasowanie i oczekiwaną blokadę kolizji.

Powtórzenie bez importu, migracji i indeksowania:

```powershell
dotnet run --project Backend/Snapshot/ClinicDaddy.Snapshot.csproj -c Release -- verify-interaction-names C:\Snapshots\copy.db C:\Reports\new-name-report.json
```

To audyt techniczny jednej pary na nazwę, nie wszystkich par ani kliniczna walidacja. Otwarte zadanie danych: wyjaśnić duplikaty tożsamości i zapewnić świadomy wybór ID, bez zgadywania ani automatycznego scalania.

## Wyjaśnienie duplikatów i audyt po poprawce — 2026-12-27

W kopii znaleziono **1 689 grup po dwa lokalne ID** (3 378 z 3 628 rekordów). We wszystkich grupach zgadzają się nazwa wyświetlana, wspólny DDInter ID i liczba referencji interakcji. Wszystkie grupy spełniają nową regułę równoważności. Przykład: ID 6 i 2520 to `Interferon beta-1a`, `DDInter947`, źródło `DDInter 2.0`, po 558 referencji. Zatem nie są to 1 689 różnych cząsteczek przypadkowo podobnych po zamianie myślnika, lecz zdublowane lokalne reprezentacje zadeklarowanych tożsamości DDInter.

To zgodne ze zdublowanym załadowaniem danych. **Dokładnego importera, czasu ani operacji, która utworzyła oba zestawy ID, nie ustalono** — sam snapshot nie dowodzi historii importu. Równa liczba referencji również sama nie dowodzi zgodności każdego rekordu. Dlatego dodatkowo sprawdzono całą tabelę interakcji po nieukierunkowanej parze upstream ID i źródle: **160 235 grup, 0 konfliktów zapisanej severity** (porównanie lower/trim, bez utożsamiania aliasów severity).

Po poprawce: **65/65** nazw, **520/520** prób nazwowych (4 zapisy × 2 kierunki) zgodnych z referencyjnym wynikiem po ID oraz **65/65** symetrycznych prób ID. Żadna z wcześniejszych 64 blokad nie występuje w tej próbie. Porównanie par jest nieukierunkowane: zmiana lokalnego ID może odwrócić kolejność etykiet A/B, co nie jest różnicą interakcji. Severity i źródło muszą pozostać zgodne.

Końcowy raport: `reports/p02-duplicate-identities-audited.json`, z listami lokalnych ID, DDInter ID, źródłami, licznikami referencji i wynikami prób. Integralność `ok`; SHA-256 przed i po niezmieniony. Regresja obejmuje również różne/brakujące DDInter ID, sprzeczną nazwę przy wspólnym ID, sprzeczne severity oraz zachowanie pojedynczego jawnego ID. Jest to nadal lokalna deklaracja tożsamości w danych, nie niezależna weryfikacja chemiczna upstream ani walidacja kliniczna.
