# Regresja offline i RAG / Offline regression and RAG

## Najnowsza poprawka: cały zestaw substancji / Complete pair context

Dla `warfaryna i ibuprofenum` zdiagnozowano brak polskiego aliasu `warfaryna` w audytowanej kopii (alias `Ibuprofenum` już istniał). Uzupełniono wyłącznie nową kopię: dwa równoważne lokalne rekordy `Warfarin` z tym samym `DDInter1951`, bez scalania. Nazewnictwo PL/EN sprawdzono w urzędowym zestawieniu [Dz.U. 2005 nr 72 poz. 642, pozycja tabeli 203](https://eli.gov.pl/api/acts/DU/2005/642/text/O/D20050642.pdf). To dowód nazwy, nie aktualna wytyczna kliniczna; nie dodano nazw soli ani literówek.

Generator otrzymuje teraz jawne `requiredInteractionSubstances` w JSON zarówno podczas generowania, wyjaśniania braków, jak i naprawy odpowiedzi. Niespójny zestaw blokuje wywołanie modelu; fragment bez adnotacji nie omija filtra pary. Nagłówek odpowiedzi pokazuje wszystkie analizowane substancje. Niepełne rozpoznanie pytania o parę nie może po cichu stać się odpowiedzią o jednym leku.

Nowa regresja: **384/384 PASS**, build **0 błędów / 0 ostrzeżeń**. Rzeczywista próba dokładnego pytania: oba składniki rozpoznane, jeden chat Ollama (23,43 s), 7 fragmentów pobranych / 4 wysłane / 2 cytowane; zero problemów dosłownych cytatów. DDInter oddzielnie zwrócił `Major`. Źródła pozostały `needs_review`; nie jest to walidacja kliniczna.

Raport `.local/reports/warfarin-pair-fix/summary.json`; szczegóły RAG w `.local/reports/rag-copy-regression-v1/warfarin-pair-fix/`. Źródłowa kopia zachowana. Nowa kopia z aliasami ma SHA-256 `7C2B0EC2E245CEC500CF5920EEB7EFC8B5C49CE8A1A60FBE5DA507CE8DE0FE8A`, niezmieniony przez próbę modelu. Po dodaniu aliasów sprawdzono FK, lecz nie powtarzano pełnego PRAGMA integrity_check. Launcher lokalny wybiera `.local/profiles/warfarin-pair-fix` oraz `.local/builds/pair-context-fix`; starego okna nie restartowano. Bez aktywnej bazy, indeksowania, pakowania, commita i pusha. OCR wstrzymano po doprecyzowaniu problemu przez użytkownika.

The pair context, source eligibility and displayed participant set are application-owned, never taken from model-supplied metadata. A missing participant must trigger clarification instead of a single-sided answer. This follow-up changed neither source review statuses nor the active database.

## Poprzedni pełny przebieg / Previous complete run

Regresja offline używa danych syntetycznych i własnych plików tymczasowych. Proces testowy ma wyczyszczone flagi `CLINICDADDY_*`; klasy/metody operational/live są jawnie wykluczone. **373/373 zaliczone**, build Release: **0 błędów / 0 ostrzeżeń**. Nowy zestaw lokalizacji i wyszukiwania: **48/48 dwukrotnie** w oddzielnych procesach. Narzędzia Python vocabulary: **5/5**, bez instalowania runtime/pakietów.

Offline regression uses synthetic fixtures and temporary files, with operational/live tests explicitly excluded. It neither opens a user/developer database nor calls Ollama. Real-model smoke checks are a separate, explicitly authorised operation on isolated read-only copies, not part of offline CI or clinical validation.

## Naprawione problemy / Fixes

- Przywrócony komunikat o ponowieniu wyszukiwania ICD po błędzie / restored ICD lookup recovery hint.
- Klasyfikacja pytań PL/EN, polskie formy „ciąży”/„nerek”, priorytet przedawkowania przed ogólnym dawkowaniem. „Ile” jest całym słowem, nie fragmentem angielskiego „while”/„profile”.
- FTS usuwa standardowe angielskie słowa pytania i rozpoznaje kontrolowany słownik tematów PL/EN. Nie tłumaczy nazw leków ani dokumentów. Własne fixture testy sprawdzają także brak mieszania produktów i zachowanie `needs_review`.
- .NET 10 `NonBacktracking` gubił argument w szablonie z końcowymi nowymi liniami. Zastąpiono go dopasowaniem z timeoutem i bezpiecznym zachowaniem całego oryginału przy przekroczeniu budżetu.
- Testy starego kontraktu zaktualizowano: domyślnie `needs_review` jest dostępne, ale jawny tryb strict nadal je wyklucza. Odpowiedź kontekstowa modelu bez dowodu dla pary musi mieć `insufficientEvidence=true`, zero findings i oddzielne dokumenty kontekstowe. Nie usunięto kontroli cytatów ani pochodzenia.

## Oddzielne próby modelu / Separate model checks

Próby korzystają z produkcyjnego `EvidenceAssistantViewModel`, FTS i istniejącego lokalnego `qwen3:8b`. Harness działa na STA z `DispatcherSynchronizationContext`. Nie buduje indeksu wektorowego, nie importuje dokumentów i nie zmienia statusów źródeł. W raportach odróżniane są fragmenty widoczne w UI, rzeczywiście wysłane do modelu oraz cytowane w odpowiedzi.

Each model run records the question, optional product/section filters, actual `/api/chat` count, `ModelWasCalled`, source identifiers and original statuses, findings, literal-quotation checks, elapsed time and errors. A context-only insufficient-evidence response is not a clinical conclusion or permission to combine medicines. Literal matching does not certify the medical meaning or completeness of an answer.

Nowe kopie utworzono z wcześniej odizolowanej, zamkniętej bazy deweloperskiej, nigdy z aktywnego profilu. SHA-256 źródła i kopii: `27ED3AC7A55D98D056EC0D76E767F081C1D90A21348706950C1FEE31703D818C`. Pełny `PRAGMA integrity_check` na kopii zwrócił `ok`; następne identyczne kopie sprawdzane są hashem, bez deklarowania ponownego wykonania pełnego PRAGMA.

Końcowe **4/4 próby techniczne** na bitowo identycznych App/Core/Sqlite DLL:

| Pytanie / Question | Czas | Wysłane źródła | Wynik techniczny |
| --- | ---: | ---: | --- |
| Xanax + Ibuprofen | 9,35 s | 4 kontekstowe | Model wyjaśnił brak dowodu dla pary; `insufficientEvidence=true`, zero findings. |
| Amlodipine + clarithromycin | 9,87 s | 4 | 2 findings, cytowane ID 174137, sekcja 4.5. |
| APAP dla dzieci FORTE — przeciwwskazania | 6,88 s | 1 | 1 finding, ID 26004, sekcja 4.3. |
| What interactions does Ibuprom RR MAX have? | 9,28 s | 2 | 1 finding, ID 43501, sekcja 4.5; nagłówki EN, cytat PL bez zmian. |

Każda końcowa próba rzeczywiście wywołała Ollama raz; wcześniejsze próby bazowe są raportowane osobno. Zero problemów dosłownych cytatów. Wszystkie źródła zachowały `needs_review`. Dla pary z amlodypiną cytowany dokument to preparat złożony Lisinopril/Amlodipine Holsten, a wybrane fragmenty jawnie wymieniają obie substancje pytania; nie jest to potwierdzenie kompletności ani walidacja kliniczna.

## Raporty i ograniczenia / Reports and limits

- `.local/reports/offline-regression-summary.json`: wyniki, filtry i pliki TRX.
- `.local/reports/offline-final-build.log`, `offline-final-tests.log`, `offline-python-vocabulary.log`.
- `.local/reports/rag-copy-regression-v1/final-summary.json` i `SUMMARY.md`: końcowe wyniki modelu. Przebiegi bazowe pozostają oddzielne od `latest-pl/` i `english-after-fix/` na tym samym poprawionym buildzie.
- `.local/builds/offline-regression`: sprawdzone binaria, oddzielone od otwartego podglądu WPF.

Nie wykonano testu ekranowego w mniejszym oknie: helper computer-use był zablokowany błędem os error 267. Odbiór ekranowy pozostaje osobną bramką. Nie uruchamiano aktywnej bazy, pobierania modeli, importu, indeksowania, pakowania, commita ani pusha.

The recorded checks do not replace current container/Scout checks, a clean-machine distribution test, visual acceptance or clinical review. Local reports and database copies are ignored by Git; no database redistribution is implied.
