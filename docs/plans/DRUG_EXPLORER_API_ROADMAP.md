# Drug Explorer / RPL → Interaction Checker → API

Status: kontrakt Core, resolver SQLite i potwierdzane przekazanie RPL → Checker wdrożone. Nowe endpointy i szerszy Drug Explorer nadal oczekują wdrożenia. WPF pozostaje klientem; API pracuje na oddzielnym snapshocie.

## Zasady architektury

- Modularny monolit: istniejące App, Core, Sqlite, Host i Snapshot, bez nowych mikroserwisów.
- Core definiuje przypadki użycia i DTO. App odpowiada za prezentację/nawigację, Sqlite za dostęp do danych, Host za kontrakt HTTP. Host nie referencjonuje ViewModeli.
- Jeden katalog produktów RPL; Drug Explorer to szczegóły tego katalogu, nie druga baza leków.
- ID produktu RPL nie jest ID rekordu w `drugs`. `ActiveSubstanceText` nie jest wiarygodnym kluczem obcym ani gotową listą rozpoznanych ID.
- Nie rozbijać automatycznie składu po dowolnych separatorach ani nie wybierać substancji po podobieństwie nazwy. Używać jawnych relacji/mapowania; brak dopasowania pozostaje widoczny.
- Zachować `SubstanceMatchStatus`, rozróżnienie konfliktu/braku danych oraz oryginalną nazwę i pochodzenie. Bez scalania rekordów i automatycznego promowania weryfikacji.
- Aktywna baza nie jest wejściem testów ani zapisywalnym montowaniem API. Jeden właściciel zapisów SQLite.

## 0. Kontrakt przekazania — mały fundament

- [x] Sprawdzić istniejące modele: produkt RPL, tekst składu, lokalne ID i diagnostyka dopasowania.
- [x] Zdefiniować `MedicationSelection` w Core: identyfikator datasetu, lokalne ID produktu RPL, nazwa produktu, zewnętrzne RPL ID i niemutowalna lista substancji.
- [x] Każda substancja zachowuje lokalne ID, nazwę, ID upstream oraz status dopasowania. Przekazanie kompletnego składu dopuszcza tylko jawnie rozpoznane substancje z poprawnym lokalnym ID.
- [x] Kontrakt kopiuje kolekcję; późniejsze zmiany listy UI nie zmieniają już przygotowanego wyboru. Nie wybiera kandydatów i nie scala duplikatów.
- [x] Podłączyć resolver i widoki z kontrolą tożsamości katalogu oraz diagnostyką składu.

### DatasetId i SnapshotId

- [x] Ustalić źródło `DatasetId`: hash danych katalogowych opisany niżej, nie ścieżka ani data uruchomienia.
- [x] Nie używać zmiennego SHA-256 całej zapisywalnej bazy jako tożsamości katalogu — zapis historii nie zmienia tokenu.
- [ ] Dla nieruchomej kopii API można dodatkowo podawać `SnapshotId`/hash pliku. Oddzielić to od wersji katalogu.
- [x] Resolver porównuje token żądania z aktualnym datasetem; niezgodność oznacza ponowny wybór, bez fallbacku.
- [x] Token pochodzi z odczytanych danych; brak zapisów metadanych do aktywnej bazy.

## 1. Resolver produktu — odczyt i testy

- [x] Na kopii/syntetycznych danych ustalić relacje RPL → skład → lokalne substancje, bez utożsamiania ID z `drugs`.
- [x] W Core zdefiniować `IRegistryMedicationResolver.ResolveAsync` i wynik z pełnym składem oraz diagnostyką.
- [x] Adapter Sqlite: jawne mapowania i wspólna normalizacja; bez zapisu, importu, indeksowania i modeli.
- [x] Zachować wszystkie składniki; częściowy wynik nie jest kompletnym produktem.
- [x] Testy nazw, mocy/postaci, składów, konfliktów, aliasów, braków, kolizji ID i zmiany datasetu.

## 2. UI — najpierw RPL → Checker, potem Explorer

### Zakończony fundament resolvera

- [x] `IRegistryMedicationResolver` / `SqliteRegistryMedicationResolver`: wybór po ID RPL, pełna lista składników, dokładne nazwy i jawne synonimy; wspólne `SubstanceIdentityRules` z repozytorium interakcji.
- [x] Diagnostyka braków i konfliktów DDInter; zgodne duplikaty zachowują wszystkich kandydatów. Nie scala rekordów. Częściowy skład nie pozwala na pełne przekazanie.
- [x] DatasetId `catalog-sha256-v1` obliczany w jednej transakcji odczytowej z uporządkowanych pól RPL, substancji i synonimów. Nie zależy od ścieżki ani historii; zmiana katalogu unieważnia stary wybór.
- [x] Testy syntetyczne: różne moce tego samego produktu, skład wieloskładnikowy, konflikty, aliasy, brak składu, kolizja ID z `drugs`, niezgodny dataset i niezmienny plik kopii.
- [x] Próby na kopii: RPL 269 Advagraf → Tacrolimus rozpoznany; 142 Apap i 3129 Apap Extra nierozpoznane z powodu braku jawnych aliasów. SHA-256 przed/po identyczny. Tabela synonimów tej kopii jest pusta — to luka danych, nie powód do zgadywania.

Gramatyka importowanego pola v1 rozdziela wyłącznie średniki. Plus, przecinek i ukośnik mogą należeć do nazwy; puste segmenty są błędem. To rozpoznanie lokalnej tożsamości, nie potwierdzenie kliniczne.
Narzędzie offline: `MedCompare.Snapshot resolve-rpl <absolute-copy> <RPL-ID> <new-report.json>` — odczytowa fabryka, kontrola SHA-256, raport bez nadpisywania.
Przy podłączaniu UI token musi pochodzić z tej samej wersji katalogu co wynik wyszukiwania; pobranie nowego tokenu dopiero po kliknięciu starego wyniku nie zabezpiecza przed zmianą ID.

English: the read-only resolver, immutable Core selection and preview/confirmation UI handoff are implemented. Exact names and explicit aliases preserve all components; incomplete compositions cannot transfer. Catalog identity excludes history/path. Search checks the token before/after its query; confirmation resolves again against that token. Snapshot ViewModel tests confirm two Advagraf strengths with one shared ingredient and preserve both product origins; APAP components remain blocked without explicit mappings. HTTP endpoints remain pending. Product origins are kept in the current UI case, not a new persistent history schema.

- [x] Przyciski podglądu i potwierdzenia dla zaznaczonego produktu RPL; nie przekazują samej nazwy.
- [x] Produkt, moc/postać, pełny skład, kandydaci i diagnostyka przed potwierdzeniem. Bez automatycznego sprawdzania interakcji.
- [x] Anulowanie, zajęty Checker, zmiana zaznaczenia i spóźnione wyniki podczas podglądu/potwierdzania; testy z sygnałami, bez opóźnień czasowych.
- [x] Pochodzenie każdego preparatu w bieżącym przypadku; deduplikacja listy po lokalnym ID, bez zmian danych. Nie jest to migracja historii produktów.
- [x] Po dodaniu nawigacja App przechodzi do Checkera; Core bez WPF.
- [ ] Drug Explorer rozbudowuje te same szczegóły produktu; korzysta z istniejących repozytoriów i przypadków użycia.
- [x] Testy ViewModeli i kopii: pełny/częściowy skład, duplikaty, wspólne substancje, token katalogu, anulowanie, błędy. Automatyczny layout WPF: 620×480, 900×600 i 1100×760, przewijany podgląd.
- [ ] Osobny ręczny odbiór ekranowy z użytkownikiem; automatyczny layout nie zastępuje oceny wizualnej.

## 3. Wspólne przypadki użycia WPF/API

- [ ] Ustabilizować `SearchMedications`, `GetMedicationDetails`, `ResolveRegistryProduct` i `CheckInteractions` w Core.
- [ ] WPF i Host mają wywoływać te same reguły, zamiast kopiować logikę do endpointów.
- [ ] Zachować wspólny ranking severity i komunikaty braku danych; DDInter oddzielnie od modelu.
- [ ] Oddzielić obliczenie interakcji od zapisu historii. Historia desktopu nie może być przypadkowym skutkiem wywołania API.

## 4. API v1 — nadal odczytowe

Proponowany kontrakt (jeszcze niewdrożony):

```text
GET  /api/v1/medications
GET  /api/v1/medications/{id}
POST /api/v1/interactions/check
GET  /api/v1/dataset/status
```

- [ ] Zachować obecne trasy jako kompatybilne do czasu jawnego wycofania; opisać nowe DTO/OpenAPI.
- [ ] `POST` tylko oblicza odpowiedź na wybranym snapshocie, bez historii, migracji i endpointów zapisu.
- [ ] Sprawdzać DatasetId/SnapshotId, rozmiar żądania, liczbę substancji, limity wyników i anulowanie. Nie przyjmować ścieżek plików od klienta.
- [ ] Sanitizowane błędy: brak danych, nierozpoznany skład, niezgodny dataset, snapshot niedostępny. Brak wycieków lokalnych ścieżek/SQL.
- [ ] TestHost + syntetyczna SQLite: te same przypadki co WPF, statusy HTTP, brak zapisów i niezmienny hash snapshotu.
- [ ] Dopiero potem build kontenera i test HTTP na kopii; przed ekspozycją poza localhost uwierzytelnianie i limity.
- [ ] Jeśli kiedyś dojdą zapisy API: najpierw decyzja o jednym właścicielu zapisów i dostępie desktopu przez API. Nie uruchamiać dwóch niezależnych pisarzy SQLite.

## 5. Historia Git — osobna operacja, nie blokuje funkcji

- [ ] Ustalić miejsce dystrybucji kodu/paczek i prawnie dopuszczonych datasetów. Nie publikować połączonej bazy bez wyjaśnienia praw.
- [ ] Spisać duże bloby, dotknięte branche/tagi oraz użytkowników klonów.
- [ ] Przygotować lokalny backup/bundle i sprawdzić możliwość odtworzenia; backup nie może przypadkowo trafić do publicznego repo.
- [ ] Uzyskać osobną zgodę na rewrite historii i force push. Zwykła zgoda na commit/push nie obejmuje tej operacji.
- [ ] Dopiero po zgodzie wykonać kontrolowane czyszczenie, opublikować instrukcję ponownego klonowania i sprawdzić CI/release refs. Uwzględnić utratę ważności starych SHA/linków.
- [ ] Alternatywa: pozostawić historię i pilnować higieny przyszłych commitów. To poprawny wybór, nie niedokończona funkcja runtime.

## Kolejność i bramki

1. Kontrakt + tożsamość datasetu → resolver na fixture/kopii.
2. RPL → Checker z potwierdzeniem składu → rozszerzenie szczegółów do Explorer.
3. Te same przypadki użycia przez API → TestHost → kontener na kopii.
4. Historia Git dopiero jako osobny, uzgodniony etap.

Po każdym kroku build i testy offline. Osobne zgody pozostają wymagane dla aktywnych danych, modeli, importu, pakowania oraz rewrite/force push; samo dopisanie planu niczego z tego nie uruchamia.

English: keep a modular monolith with shared Core use cases and separate WPF/API adapters. Product selection carries catalog identity, RPL product identity and a complete typed substance list; free-text composition and unrelated integer IDs must not be silently equated. Partial/unresolved compositions remain explicit and block complete transfer. API stays snapshot-read-only; computing a POST response does not imply persistence. History rewriting is optional and separately authorized.
