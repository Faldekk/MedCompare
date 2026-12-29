# RPL → PubChem → FDA: dokładne struktury / Exact structures

## Wynik na nowej kopii

Cały katalog: **22 785 produktów**. Z 3930 brakujących nazw dodano **183 nazwy / 353 aliasy**. Pełne rozpoznanie produktów: **6983 → 8695** (+1712), częściowe 1707, nierozpoznane 12 372, bez składu 11. Końcowy niezależny audyt katalogu potwierdza **3747 brakujących nazw**. Zachowano wszystkie wcześniejsze pełne dopasowania, integralność i klucze obce. Źródłowa kopia pozostała niezmienionym backupem.

Największe dopasowane grupy składników: Rivaroxabanum (187 produktów), Lenalidomidum (126), Rosuvastatinum (108), Paliperidonum (59), Pomalidomidum (56), Estradiolum (54), Desloratadinum (52) i Lidocainum (52). To wpływ per składnik, nie sumowalne liczby odrębnych preparatów.

Pozostałe decyzje: 3015 nazw kwalifikowanych/niewystarczająco prostych do tej metody, 715 bez dokładnego synonimu w pobranym zbiorze, 17 wcześniejszych konfliktów słownikowych. Nie twierdzimy, że PubChem globalnie nie zawiera tych 715 nazw — pobrano tylko CID-y z udowodnionym lokalnym mostem FDA. Sole, hydraty i złożone nazwy wymagają osobnego źródła i przeglądu, nie usuwania kwalifikatorów.

## Źródła, dowody i prawa

- [NCBI PubChem PUG REST](https://pubchem.ncbi.nlm.nih.gov/pug_rest/PUG_REST.html): publiczne odpowiedzi synonimów, pełnego InChIKey i dokładnego wyszukiwania pełnej nazwy (`name_type=complete`). [Zasady cytowania](https://pubchem.ncbi.nlm.nih.gov/citations.html), [polityka danych](https://pubchem.ncbi.nlm.nih.gov/docs/data-submission-policy). PubChem agreguje dane wielu dostawców; ich ograniczenia prawne pozostają istotne. Nie deklarujemy CC0 dla całego PubChem ani zgody na redystrybucję całej bazy.
- FDA UNII: te same [datowane pliki z 2026-08-04](https://precision.fda.gov/uniisearch/archive), co w [poprzednim etapie](RPL_URPL_UNII_MAPPING.md). FDA wskazuje CID i pełny InChIKey; UNII nie oznacza zatwierdzenia preparatu ani klinicznej walidacji.
- [Manifest publicznych URL-i i SHA-256](../data/datasets/pubchem-fda-v1.manifest.json): 1277 identyfikatorów FDA, 64 odpowiedzi zbiorczych i 183 dodatkowe odpowiedzi wyszukiwania nazw; **0 błędów pobierania** w tej partii. Surowe odpowiedzi i bazy pozostają poza Git. Publiczny manifest ma dodatkowe pola opisu i odbioru; `ArtifactManifestSha256` dotyczy oryginalnego roboczego manifestu, nie pliku z dodanymi metadanymi.

Warunki przyjęcia, sprawdzane niezależnie w importerze C#:

1. Lokalna nazwa kanoniczna ma jeden dokładny UNII w FDA i odpowiada etykiecie preferowanej FDA (case/whitespace only).
2. Rekord FDA jest `chemical` / `INGREDIENT SUBSTANCE`, ma jeden liczbowy CID; pełny InChIKey FDA i PubChem musi być identyczny. Nie porównujemy wyłącznie pierwszego bloku ani aktywnego ugrupowania.
3. RPL i lokalna nazwa występują dosłownie w synonimach tego samego CID. Każdy wariant nazwy RPL ma dodatkowe globalne wyszukanie pełnej nazwy, zwracające wyłącznie ten CID.
4. Ta partia dopuszcza tylko proste jednowyrazowe nazwy literowe, bez rozpoznanych kwalifikatorów soli/hydratów. Brak fuzzy match, tłumaczenia końcówek, OCR i modelu. Jest to konserwatywna bramka, nie kompletny parser chemiczny.
5. Poprzednie konflikty i sprzeczne lokalne tożsamości blokują zapis. Równoważne duplikaty pozostają osobnymi ID i przechodzą wspólną regułę zgodności nazwy/DDInter.

## Odtworzenie

Opcjonalny Python (stdlib; bez bibliotek PDF) służy wyłącznie do przygotowania danych. Odczytuje wskazaną kopię SQLite w trybie read-only i pobiera publiczne CID-y/nazwy, nie historię ani dane pacjentów. Żądania są sekwencyjne, z limitem czasu/rozmiaru i odstępami poniżej limitu NCBI 5/s. Błędy trafiają do manifestu, nie są zastępowane domysłami. Pierwsze pobranie wymaga nowego katalogu; osobna walidacja nazw dopisuje checkpointy metadanych i nie nadpisuje surowych odpowiedzi.

```powershell
python tools/vocabulary/prepare_pubchem.py C:\Copies\urpl-mapped.db C:\Vocabulary\FDA C:\Vocabulary\PubChem-new
python tools/vocabulary/validate_pubchem_names.py C:\Vocabulary\PubChem-new C:\Reports\urpl-current-plan.json
dotnet run --project tools/MedCompare.Snapshot -c Release -- plan-rpl-pubchem C:\Copies\urpl-mapped.db C:\Vocabulary\FDA C:\Vocabulary\PubChem-new C:\Reports\urpl-current-plan.json C:\Reports\new-plan.json
dotnet run --project tools/MedCompare.Snapshot -c Release -- map-rpl-pubchem C:\Copies\urpl-mapped.db C:\Copies\pubchem-new.db C:\Vocabulary\FDA C:\Vocabulary\PubChem-new C:\Reports\urpl-current-plan.json C:\Reports\new-applied.json
```

FDA wymaga oryginalnych dwóch ZIP-ów i `source.manifest.json` poprzedniego etapu. Raport klasyfikacji musi mieć fingerprint bieżącego katalogu. Zestaw pobrań jest związany z SHA-256 źródłowej kopii. Upstream PubChem jest żywy: nowe pobrania mogą się różnić, wymagają osobnej oceny, a nie deklarowania ich jako stare wydanie. Pinned URL/hash w publicznym manifeście dokumentuje ten konkretny odbiór.

Importer nie wykonuje sieci. Weryfikuje manifesty i wszystkie odpowiedzi, odrzuca aktywny domyślny profil, junctiony, nadpisanie raportu/bazy i niezgodne ścieżki. Dopiero nowy snapshot otrzymuje aliasy w jednej transakcji. Błąd zapisu wycofuje wszystkie aliasy; nie promuj nieudanego pliku. Integralność/FK i zachowanie wcześniejszych pełnych rozpoznań są warunkami sukcesu. Nowa kopia nie jest automatycznie podpinana do UI.

Testy: 9 nowych przypadków C# (dokładne struktury, niejednoznaczność globalna, brak synonimów, kwalifikatory, duplikaty ID, zmienione pliki, nieaktualny katalog, aktywna ścieżka, rollback). Pełna regresja: **313 passed / 14 operational skipped**, narzędzia Python **5/5**. CI nie pobiera słowników i nie wymaga działającego PubChem, bazy użytkownika ani Ollama. Pokrycie składników nie jest pokryciem dokumentów/wektorów ani kliniczną oceną bezpieczeństwa.

## English

An independent full-catalog audit confirms 183 additional names / 353 aliases and 8,695 fully resolved products, up from 6,983. 3,747 ingredient names remain. Exact PubChem synonyms and globally unique complete-name lookups must agree with the FDA CID and **full** InChIKey of an existing local chemical identity. Qualified/salt/hydrate forms and earlier ambiguity stay blocked. Evidence URLs/checksums are versioned; raw responses and databases are not published. Source backup unchanged, new-copy integrity/FK verified. No active-profile changes, model calls, OCR, embedding rebuilds or packaging. PubChem contributor rights and combined-database distribution restrictions remain separate from this technical acceptance.
