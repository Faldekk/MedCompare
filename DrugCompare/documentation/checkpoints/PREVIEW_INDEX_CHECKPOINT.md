# Pełny indeks kopii — zakończony

Wynik końcowy: 195 816 / 195 816 unikalnych tekstów, pokrycie 282 678 / 282 678 źródeł, brakujących sekcji 0. Proces zakończył się kodem 0. Kolejka Ollama: 5/5 scenariuszy spełniło oczekiwania (3 odpowiedzi modelu, 2 żądania doprecyzowania bez wywołania modelu). Raporty wskazane poniżej są lokalne. Stan i trzy odpowiedzi wraz ze źródłami pokazano również w developerskim UI na kopii bazy.

## Zakres

- Baza: `reports/portable-acceptance-20261222-184559/data/medcompare.db` — używana odczytowo przez test indeksowania.
- Osobny indeks: `reports/portable-acceptance-20261222-184559/search/embeddings.db`.
- Backup przed pełnym przebiegiem: `reports/embeddings-before-full-20261226-224457.db`.
- Model: `embeddinggemma`; wszystkie sekcje, cel 195 816 unikalnych tekstów / 282 678 źródeł.
- Bez importu, zmiany statusów, pakowania portable, przebudowy Dockera i bez dostępu do aktywnej bazy.

## Obserwacja i kolejka

Proces uruchomiono w sesji poleceń `18423`. Trwały postęp po każdej zatwierdzonej partii: `reports/full-index-20261226-224457.json`.

Po pomyślnym `CompleteExplicitSnapshotIndex_Resumable` automatycznie uruchomi się `LiveAdditionalQuestions_UseSnapshotAndCountRealModelRequests` z hybrydowym retrieverem i tym samym indeksem. Wynik pięciu przypadków: `reports/rag-after-full-index-20261226-224457.json`. Testy jawnie dopuszczają needs_review tylko w konfiguracji roboczej; nie zmieniają statusów. Raport clinical content nie jest walidacją kliniczną.

Nie uznawać zadania za zakończone na podstawie istnienia pliku indeksu. Wymagane: `state=completed`, `IndexedUniqueTexts=UniqueTexts`, a następnie wyniki testów Ollama. Przy `state=failed` sprawdzić `error`; zapisane partie pozostają do wznowienia.

## Wznowienie

Ustawić `CLINICDADDY_TEST_DATABASE` i `CLINICDADDY_TEST_INDEX` na powyższe **bezwzględne ścieżki kopii**, `CLINICDADDY_FULL_INDEX_REPORT` na nowy raport w `reports`, potem:

```powershell
dotnet test DrugCompare.Tests/DrugCompare.Tests.csproj -c Release --filter FullyQualifiedName~CompleteExplicitSnapshotIndex_Resumable
```

Nie uruchamiać drugiego indeksującego procesu równocześnie. Ten sam korpus i model pomijają już zapisane hashe. Nie ustawiać flagi testu jednej partii `CLINICDADDY_TEST_BUILD_INDEX`, jeśli celem jest pełny przebieg.

## UI

Nowy developerski podgląd: `reports/ui-preview-rag-index/DrugCompare.exe`, uruchomiony z procesowym `CLINICDADDY_DATA_ROOT` wskazującym powyższy profil kopii. Nie uruchamiać go bez izolowanego profilu.

RPL: ręcznie wpisano `ibu`; lista pokazała produkty i substancje z rejestru. Wybranie `Ibuprofenum` zwróciło 100 produktów. Panel źródeł/wektorów otwiera się w Evidence Assistant → Indeks wyszukiwania hybrydowego → Sprawdź źródła i wektory. Ostateczne pokazanie aktualnego licznika pozostaje do wykonania: działania UI kolidowały z równoczesnym sterowaniem użytkownika.
