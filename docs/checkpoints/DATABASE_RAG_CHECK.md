# Kontrola bazy i RAG — 2026-12-26

## Zakres

Sprawdzono istniejący snapshot `reports/snapshots/docker-standalone-20261222-153104.db`, nie aktywną bazę. Poniższe liczby opisują tę kopię, nie gwarantują aktualności profilu użytkownika. Nie uruchamiano importu, odbudowy FTS, budowania embeddingów ani zmiany statusów źródeł.

## Baza

| Kontrola | Wynik |
| --- | --- |
| Rejestr produktów | 22785 |
| Dokumenty ChPL | 6255 |
| Chunki | 282678 |
| Brak dokumentu przy istniejącym linku ChPL | 7246 pozycji |
| `integrity_check` | `ok` |
| Naruszenia kluczy obcych | 0 |
| Chunki bez wpisu FTS / osierocone FTS | 0 / 0 |
| Puste chunki | 0 |
| `needs_review` / `reviewed` | 282642 / 36 |

SHA256 kopii po kontroli: `8C94DD68B3E7B2B95D2C542FDE4A3D2E2D6CBF5C9230F60B9C33EED3D1D31A73` (porównanie z wcześniejszym checkpointem).

Brakujące dokumenty i ogromny udział źródeł roboczych pozostają problemem pokrycia/jakości danych, nie błędem integralności SQLite. Nie promowano źródeł automatycznie. W trybie reviewed-only tylko 36 chunków tej kopii może być dopuszczonych do odpowiedzi, więc brak odpowiedzi dla wielu pytań może być oczekiwanym skutkiem polityki źródeł.

## Odtworzony i naprawiony błąd

Samodzielny FTS ignorował `RequiredInteractionSubstances` przy wyborze top-K. Limit SQL odcinał kandydatów, zanim katalog dowodów sprawdził przydatność dla pary. Dwa z trzech pytań live kończyły się brakiem dowodu i nie wywoływały Ollama, mimo obecności danych.

Dodano syntetyczny test z 60 wysoko punktowanymi, nieistotnymi fragmentami i właściwym dowodem poniżej limitu. Przed poprawką test zwrócił zły rekord (101 zamiast 6). Po poprawce przechodzi: FTS strumieniowo kwalifikuje fragmenty przed naliczeniem limitu, zachowuje filtry statusu/produktu/sekcji i przerywa po uzyskaniu K przydatnych źródeł. Zwykłe pytania bez wymaganej pary nadal mają limit SQL. Nie materializuje się pełnego zbioru kandydatów w pamięci. Przy bardzo dużych wynikach nadal istnieje koszt sortowania i badania fragmentów; w publicznym API/workloadzie potrzebne są limity/cancellation.

Poprawiono również diagnostykę: wybrane testy live wymagają jawnej kopii zamiast zaszytej ścieżki aktywnej bazy; audyt zgłasza niepowodzenie także przy błędach FK, FTS i pustych chunkach, nie tylko SQLite integrity.

## Rzeczywista Ollama — wynik po poprawce

Model `qwen3:8b`, retrieval FTS bez indeksu embeddingów, jawny roboczy tryb `AllowNeedsReview=true` w konfiguracji testu. W każdym przypadku wywołano Ollama, wynik zawierał wybrane cytaty i przeszedł techniczną kontrolę źródeł. To nie jest walidacja kliniczna interpretacji.

| Pytanie testowe | Przed | Po |
| --- | --- | --- |
| ibuprofen + ketorolac | Brak dowodu, model niewywołany | Odpowiedź, ~14,8 s |
| amlodipine + clarithromycin | Brak dowodu, model niewywołany | Odpowiedź, ~29,8 s |
| Ibuprom + Diclofenac | Odpowiedź | Odpowiedź, ~15,1 s |

Każdy wynik miał do 20 widocznych źródeł; odpowiedzi dla par zachowują ekstrakcyjny charakter. Dwie pary NLPZ korzystają z jawnej reguły klasowej i ostrzeżenia o stosowaniu ogólnoustrojowym, nie automatycznego stwierdzenia przeciwwskazania.

EmbeddingGemma odpowiedziała na osobny syntetyczny `/api/embed`: 1 wektor, 768 wymiarów. Testy hybrydowego rankingu/cache na fixture przechodzą w regresji. **Nie potwierdzano ponownie pełnego pokrycia istniejącego indeksu użytkownika ani nie przenoszono go na snapshot**; nie utożsamiać tego testu z audytem całego cache embeddingów.

## Dowody lokalne i regresja

Dodatkowy test pięciu pytań: wszystkie oczekiwania techniczne spełnione (`reports/rag-additional-checked-20261226-141418.json`). Ketorolac + diclofenac, Nurofen + diclofenac oraz odwrócona kolejność clarithromycin + amlodipine wywołały rzeczywistą Ollama. Nurofen + Voltaren (brak dokładnego mapowania produktu) i ibuprofen + fikcyjna nazwa poprawnie zażądały doprecyzowania bez wywołania modelu. Nie zgadywano składu produktu. To test przepływu i cytatów, nie walidacja kliniczna.

- Audyt: `reports/db-rag-check-20261226-131243.json`.
- Nieudany test przed poprawką: `reports/rag-fts-live-20261226-131256.json`.
- Zaliczony test po poprawce: `reports/rag-fts-fixed-20261226-131457.json`.
- Pełny Release build: 0 błędów i ostrzeżeń.
- Regresja offline: 152 zaliczone, 9 operacyjnych pominiętych; `TestResults/jmiku_STUDYCOMPY_2026-12-26_13_16_31_net10.0.trx`.

Raporty i TRX są lokalne i ignorowane przez Git. Instrukcja odtworzenia: [DrugCompare.Tests/README.md](../../DrugCompare/DrugCompare.Tests/README.md). Poprawka jest w źródłach/buildzie; wcześniej utworzony ZIP portable i działający obraz Dockera nie zostały automatycznie zastąpione.

English: snapshot integrity/FK/FTS checks passed. Standalone FTS incorrectly applied top-K before pair evidence qualification, preventing two live questions from reaching Ollama. A failing synthetic regression reproduced the issue; the fixed test and all three real qwen3:8b questions passed. Unreviewed sources were explicitly permitted only in the test configuration; statuses were not changed. Embedding service smoke test passed, but the user's full vector cache was not re-audited. Full build is clean, with 152 regression passes and 9 opt-in skips. Clinical validation and dataset completion remain separate work.
