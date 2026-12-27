# Diagnostyka indeksu podglądu / Preview index diagnosis

## PL

Badano wyłącznie kopię `reports/portable-acceptance-20261222-184559/data/medcompare.db` i jej osobny `search/embeddings.db`. Nie badano ani nie zmieniano aktywnej bazy użytkownika.

- 282 678 fragmentów: 282 642 `needs_review`, 36 `reviewed`.
- 195 816 unikalnych tekstów dla całej bazy; dla sekcji 4.5: 18 389 unikalnych tekstów z 26 920 źródeł.
- Początkowo indeks podglądu zawierał 0 wektorów.
- Kontrolowana partia zapisała 32 wektory dla `embeddinggemma`; pokrywają 34 źródła. Test przerwano po zatwierdzeniu pierwszej partii. Pełnego indeksowania nie uruchomiono.
- Odczyt hybrydowy na tej kopii przeszedł: 5 wyników FTS, 15 kandydatów wektorowych, 5 wyników po fuzji.

Wektory są przypisane do ścieżki korpusu oraz modelu. Skopiowanie samego `medcompare.db` nie przenosi działającego indeksu. Filtr `reviewed/verified` jest niezależny od indeksu; `LIKE` nie rozwiąże wykluczenia statusami i nie zastąpi weryfikacji źródeł.

UI ma teraz polecenie **Sprawdź źródła i wektory** w Evidence Assistant oraz Stanie bazy. Pokazuje ścieżki i rzeczywiste pokrycie. Indeksowanie i diagnostyka wykonują kosztowną pracę poza wątkiem UI, zachowując anulowanie. Podpowiedzi RPL pobierają produkty i substancje bezpośrednio z rejestru, z opóźnieniem 250 ms i odrzucaniem nieaktualnych odpowiedzi.

Test `EmbeddingDiagnosticTests.InspectExplicitSnapshotAndIndex` wymaga jawnych `CLINICDADDY_TEST_DATABASE` i `CLINICDADDY_TEST_INDEX`. Domyślnie jest tylko odczytowy; `CLINICDADDY_TEST_BUILD_INDEX=1` jawnie włącza zapis jednej partii do wskazanego indeksu kopii. `CLINICDADDY_TEST_VERIFY_VECTORS=1` sprawdza istniejące wektory bez indeksowania. Nie używać tych flag z aktywną bazą.

Bez nowego ZIP-a portable i bez przebudowy Dockera. To walidacja techniczna, nie kliniczna.

## EN

Only the isolated preview database and its separate vector index were inspected. The index initially contained zero vectors. A controlled first batch persisted 32 embeddings covering 34 sources; hybrid retrieval then passed (5 lexical results, 15 semantic candidates, 5 fused results). The full index remains incomplete. Source review policy is independent of embedding availability; no review statuses were changed.

The UI now exposes actual source/vector coverage and paths. Expensive index work runs off the UI thread. Registry autocomplete uses RPL products and substances with debouncing and stale-response protection. Portable and Docker packaging remain paused.
