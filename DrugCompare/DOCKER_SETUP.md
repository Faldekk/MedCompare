# Docker — przygotowanie / Preparation

Obecna aplikacja WPF pozostaje na Windows. Podstawowy `compose.yaml` uruchamia opcjonalne zaplecze Ollama. Nakładki `compose.backend.yaml` i `compose.snapshot.yaml` dodają niezależne API odczytowe na kopii bazy. Instrukcje eksportu, endpointy i ograniczenia: [Backend/README.md](Backend/README.md). Aktywna baza nigdy nie trafia do obrazu ani do kontenera jako plik zapisywalny.

```powershell
docker compose config
docker compose up -d
docker compose exec ollama ollama pull embeddinggemma
docker compose exec ollama ollama pull qwen3:8b
docker compose exec ollama ollama list
```

Ustaw oba endpointy aplikacji (`Rag:Ollama:Endpoint` i `Rag:Embeddings:Endpoint`) na `http://127.0.0.1:11435/` i uruchom aplikację ponownie. Nie zmieniaj konfiguracji podczas działającego importu lub indeksowania. Inny endpoint jest częścią klucza indeksu, więc sprawdź jego pokrycie i w razie potrzeby odbuduj wektory. Wolumen kontenera nie korzysta automatycznie z modeli zainstalowanych na hoście.

Domyślna konfiguracja korzysta z CPU. GPU wymaga osobnego sprawdzenia sprzętu, sterowników i integracji Docker/WSL; nie jest tu automatycznie włączane. Zobacz [oficjalną instrukcję Ollama](https://docs.ollama.com/docker).

`docker compose stop` zatrzymuje usługę bez usuwania wolumenu modeli. Nie używaj `down -v`, jeśli chcesz zachować pobrane modele. Konfiguracja nie publikuje API w sieci lokalnej i nie montuje aktywnej bazy SQLite. Obraz można przypiąć zmienną `OLLAMA_IMAGE`; przed wydaniem należy wybrać sprawdzoną wersję/digest.

## English

The base Compose setup runs Ollama on localhost port 11435, with a named model volume. WPF remains a Windows application. The backend and snapshot overlays add a separate read-only API on localhost:18080; see [Backend/README.md](Backend/README.md) for snapshot export and startup instructions. Point generation and embedding endpoints at port 11435 after stopping active jobs. Host models are not automatically reused. GPU support, API authentication and write workers require separate implementation and validation. See [FINISHING_PLAN.md](FINISHING_PLAN.md).

Konfiguracja Compose przeszła walidację, lokalny backend przeszedł testy HTTP i read-only SQLite. Budowa obrazu została zablokowana przez niedostępny silnik Docker Desktop; test kontenera pozostaje do wykonania. / Compose configuration and local backend HTTP/read-only checks passed. Image building was blocked by the unavailable Docker Desktop engine; container runtime validation is still pending.
