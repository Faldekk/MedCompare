# Próba ekranowa dopasowania interakcji — 2026-12-27

Uruchomiono aktualny Release WPF w osobnym procesie z `CLINICDADDY_DATA_ROOT` wskazującym `reports/ui-identity-20261227-164231`. Katalog `data/medcompare.db` utworzono przez skopiowanie wyłącznie snapshotu `reports/snapshots/docker-standalone-20261222-153104.db`. Nie użyto aktywnej bazy ani profilu użytkownika. Zapis historii podczas próby dotyczy tylko nowego profilu. Bez pakowania i bez zapytań do modelu.

Próba przez rzeczywiste kontrolki Interaction Checker:

| Wpisana nazwa | Partner | Wynik widoczny w UI |
| --- | --- | --- |
| `interferon beta 1a` | Satralizumab | Interferon beta-1a, Moderate, DDInter 2.0, name fallback |
| `paclitaxel (protein bound)` | Ascorbic acid | Paclitaxel (protein-bound), Minor, DDInter 2.0, name fallback |
| `PEGINTERFERON_ALFA_2A` | Remdesivir | Peginterferon alfa-2a, Moderate, DDInter 2.0, ID match |

Do listy dodano sześć substancji, więc sprawdzanie objęło także pozostałe kombinacje: UI pokazał łącznie sześć znalezionych interakcji (pięć Moderate, jedną Minor). Nie oznacza to bezpieczeństwa pozostałych kombinacji. Wyniki to odczyt bazy, nie walidacja kliniczna.

Okno około 1269 × 747. Po przewinięciu widoczne są wszystkie sześć wierszy, severity, źródła i szczegóły wybranego wyniku; brak nakładania komórek w obserwowanym widoku. Pozostawiono aplikację otwartą na tabeli wyników.

Wykryta niespójność do osobnej poprawki: lista wejściowa pokazuje `Manual - not found in SQLite database` dla wariantów ze spacją zamiast myślnika, chociaż późniejszy resolver interakcji poprawnie je rozpoznaje. Wynika to z oddzielnej ścieżki początkowego wyszukiwania substancji; nie należy mylić tego opisu z niepowodzeniem samego sprawdzenia pary. W tej próbie nie zmieniano kodu tej ścieżki.

## Poprawka po próbie ekranowej

`SqliteSubstanceRepository` używa teraz tej samej normalizacji i reguły tożsamości DDInter co repozytorium interakcji. Rozpoznane warianty od razu zwracają kanoniczną nazwę, lokalne ID, DDInter ID i źródło. Dla równoważnych lokalnych ID wybierany jest deterministycznie najmniejszy ID, bez scalania bazy. Nie ma już automatycznego wyboru pierwszego częściowego trafienia `LIKE`. Nieznany wpis i rzeczywista niejednoznaczność mają odrębne polskie komunikaty. Regresja poprawki: 172 zaliczone, 12 pominiętych. Istniejące okno uruchomione przed przebudowaniem nie ładuje poprawki automatycznie — wymaga ponownego uruchomienia; wcześniejszy screenshot pozostaje dowodem stanu sprzed poprawki.
