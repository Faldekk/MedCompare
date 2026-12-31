# Sole i hydraty: osobne postacie chemiczne / Distinct chemical forms

## Stan lokalny — bez commita i publikacji

Partia obejmuje 40 największych nierozpoznanych nazw soli/hydratów, dla których poprzedni raport URPL/FDA dostarczył dokładny wiersz nomenklatury i UNII. Nie usuwa końcówek łacińskich ani przeciwjonów. Źródło: publiczne rekordy [NCATS GSRS](https://gsrs.ncats.nih.gov/) po dokładnym UNII; [FDA opisuje rolę GSRS/UNII](https://precision.fda.gov/uniisearch). UNII ani relacja `ACTIVE MOIETY` nie dowodzą wymienności klinicznej, równych dawek czy identycznych interakcji wszystkich postaci.

Pobrano 40/40 rekordów, **0 błędów sieciowych**. Zapisano na nowej kopii:

- **37 odrębnych postaci / nazw** z potwierdzoną dokładną angielską nazwą URPL w rekordzie GSRS;
- **22 nazwy** z jawnym `ACTIVE MOIETY` oraz relacją zawierającą `SALT/SOLVATE` wskazującymi ten sam lokalny parent UNII; **43 powiązania do lokalnych ID**, ponieważ równoważne duplikaty pozostają osobne;
- 14 postaci z aktywnym ugrupowaniem, lecz bez wystarczającego lokalnego powiązania według tej metody;
- 1 postać z wieloma aktywnymi ugrupowaniami — brak automatycznego wyboru jednego;
- 3 rekordy pominięte przez warunek aktualnej tożsamości typu `chemical`: Neomycini sulfas, Polymyxini B sulfas, Gentamicini sulfas. Nie spłaszczamy ich do pojedynczej cząsteczki.

Przykłady z powiązaniem do lokalnego rodzica: Bisoprololi fumaras, Metformini hydrochloridum, Metoprololi succinas, Diclofenacum natricum, Amlodipini besilas, Tramadoli hydrochloridum, Formoteroli fumaras dihydricus. Zapis zachowuje UNII postaci, wzór, pełne źródło ze strukturą/moieties, oryginalne relacje, URL i SHA-256. Nazwa typu relacji nie służy do zgadywania kierunku: odrębny cel `ACTIVE MOIETY` musi być zgodny z rekordem relacji sól/solwat.

## Ważne: to nie 37 nowych synonimów

Nowa kopia ma dodatkowe, odizolowane tabele dowodowe:

- `registry_chemical_forms`: odrębna tożsamość postaci oraz źródło; stały zakres `evidence_only_not_for_interaction_transfer`;
- `registry_chemical_form_names`: oryginalna nazwa RPL → dokładna postać;
- `registry_chemical_form_parent_links`: jawne powiązanie do lokalnego parent ID, zawsze `needs_review` i z FK do substancji.

**Nie zmieniono** `active_substances`, synonimów ani par interakcji. Resolver i UI mają teraz osobną ścieżkę **`ChemicalFormConfirmationRequired`**, nie zwykłe dopasowanie tożsamości. Dla 22 nazw podgląd pokazuje postać i UNII, wzór, substancję DDInter, UNII rodzica i źródło GSRS. Wymagane jest zaznaczenie osobnego potwierdzenia oraz kliknięcie „Potwierdź i dodaj pełny skład”. Przy zmianie produktu/podglądu potwierdzenie jest kasowane. Przy dodawaniu ponownie sprawdzany jest fingerprint wszystkich dowodów; niepełny skład, sprzeczne ID, niezgodna nazwa rodzica, uszkodzony hash i zmieniona baza blokują transfer.

W Checkerze zachowana jest oryginalna postać i źródło w potwierdzonych wyborach RPL. Interakcje wymagają nadal osobnego przycisku. Potwierdzenie użytkownika dotyczy zakresu wyszukiwania DDInter, **nie zatwierdza równoważności klinicznej, dawki ani drogi podania**. Wiersze bazy nadal mają `needs_review` i zakres evidence-only — sam zapis dowodu nigdy nie uprawnia do transferu. Zgoda dotyczy tylko świeżego podglądu, nie zmienia statusu źródła w bazie.

Na kopii: **8695 produktów** z pełnymi zwykłymi dopasowaniami, **1339 produktów** z kompletnym składem wymagającym potwierdzenia postaci, 1620 częściowych, 11 120 nierozpoznanych, 11 bez składu. **22 nazwy są obsługiwane warunkowo**, a **3725 nazw nadal nie ma dopasowania**. Nie przedstawiamy tych 22 jako nowych synonimów ani automatycznie rozpoznanych tożsamości.

Te tabele są rozszerzeniem kopii, **nie automatyczną migracją aktywnej bazy**. Resolver korzysta z nich tylko wtedy, gdy wszystkie trzy istnieją; zwykła baza bez nich działa jak wcześniej. Nie pobiera danych ani nie tworzy tabel podczas odczytu. Brak automatycznej podmiany aktywnego profilu. Prawa do całej bazy i materiałów dostawców nadal wymagają osobnej oceny; publiczna dostępność GSRS nie jest blanket clearance dla dystrybucji projektu.

## Odtworzenie na kopii

```powershell
python tools/vocabulary/prepare_gsrs_forms.py C:\Copies\pubchem.db C:\Reports\current-audit.json C:\Reports\urpl-plan.json C:\Vocabulary\GSRS-new --limit 40
dotnet run --project tools/MedCompare.Snapshot -c Release -- stage-rpl-gsrs-forms C:\Copies\pubchem.db C:\Copies\forms-new.db C:\Vocabulary\FDA C:\Vocabulary\GSRS-new C:\Reports\urpl-plan.json C:\Reports\new-forms-report.json
```

Przygotowanie pobiera wyłącznie publiczne identyfikatory, bez danych pacjentów/historii. Nowy katalog jest obowiązkowy; hashe źródeł i audytu są zapisywane. Importer działa offline, odrzuca aktywny domyślny profil, junctiony i istniejące cele. Sprawdza UNII, typ/aktualność rekordu, dokładne nazwy, wcześniejsze konflikty, unikalną lokalną tożsamość FDA i zgodność źródeł przed zapisem. Nie interpretuje relacji prodrug/metabolite jako soli. Nowe tabele i wpisy powstają w jednej transakcji; błąd nie daje raportu sukcesu ani zgody na promowanie kopii.

Integralność/FK, brak automatycznie dodanych uprawnień transferu i SHA-256 źródłowej kopii są sprawdzane przed raportem sukcesu. Fingerprint resolvera obejmuje teraz również tabele dowodowe, więc ich dodanie lub zmiana unieważnia stary podgląd. Raporty i surowe pobrania pozostają lokalne w `.local/reports/`; źródłowa kopia jest zachowanym backupem. Testy używają syntetycznych rekordów, bez sieci, OCR i Ollama.

Lokalna regresja: **321 testów zaliczonych, 15 operacyjnych pominiętych**, Python **5/5**; build bez błędów i ostrzeżeń. Osobny test na jawnie wskazanej kopii sprawdził wszystkie 22 nazwy oraz podgląd/potwierdzenie/przekazanie Bisocardu, Metformaxu 500 i Foradilu. Hash kopii po teście jest niezmieniony. Test WPF sprawdza widoczność potwierdzenia i przewijanie w 620×480 i 900×600. Nie wykonano commita, pusha ani zdalnego CI.

Test operacyjny (wyłącznie jawna kopia, read-only): ustaw `CLINICDADDY_FORM_ACCEPTANCE_COPY` i uruchom `dotnet test tests/MedCompare.Tests/MedCompare.Tests.csproj -c Release --filter FullyQualifiedName~ChemicalFormSnapshotTests`. Nie uruchamia modelu, sprawdzania interakcji ani historii. Standardowy `Test-CI.ps1` usuwa tę zmienną i pomija test operacyjny.

## English

Forty source-backed salt/hydrate candidates were assessed; thirty-seven distinct forms were staged. Twenty-two names now have a separate form-aware resolver/UI path (43 local-ID links), never ordinary identity aliases. A checkbox acknowledgement and explicit add action are required; catalog/evidence fingerprints are rechecked before handoff. Original forms and sources remain visible in Checker provenance. This enables 1,339 complete product previews requiring confirmation, in addition to 8,695 ordinary resolved products; 3,725 ingredient names remain unmatched. No clinical equivalence, dosage or route inference is asserted. Source links remain review-only in SQLite; acknowledgement is per selection, not database approval. Local tests: 321 passed / 15 operational skipped, plus explicit-copy acceptance covering all 22 names and three UI ViewModel handoffs, with unchanged snapshot hash. WPF layout tested at smaller sizes. No commit, push, hosted CI, active-database access, model/OCR calls or packaging.
