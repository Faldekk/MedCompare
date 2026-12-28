# Docker — przygotowanie / Preparation

Najprostszy start offline: [QUICKSTART.md](QUICKSTART.md) i `Start-ClinicDaddy.ps1 -Mode Backend -SnapshotPath <kopia>`. Bez `-Prepare` nie ma builda ani pull; skrypt sprawdza gotowość API i niezmienność hasha kopii. / Use the launcher for offline-first startup, readiness checks and snapshot hash verification.

Lista podatności obrazu, konkretne poprawki i instrukcja wznowienia: [DOCKER_SCOUT_FIXES.md](../checkpoints/DOCKER_SCOUT_FIXES.md). / Image vulnerability backlog and restart instructions: [DOCKER_SCOUT_FIXES.md](../checkpoints/DOCKER_SCOUT_FIXES.md).

Obecna aplikacja WPF pozostaje na Windows. Podstawowy `compose.yaml` uruchamia opcjonalne zaplecze Ollama. Nakładki `compose.backend.yaml` i `compose.snapshot.yaml` dodają niezależne API odczytowe na kopii bazy. Instrukcje eksportu, endpointy i ograniczenia: [Backend/README.md](../architecture/BACKEND.md). Aktywna baza nigdy nie trafia do obrazu ani do kontenera jako plik zapisywalny.

```powershell
docker compose -p clinicdaddy -f deploy/docker/compose.yaml config
docker compose -p clinicdaddy -f deploy/docker/compose.yaml up -d
docker compose -p clinicdaddy -f deploy/docker/compose.yaml exec ollama ollama pull embeddinggemma
docker compose -p clinicdaddy -f deploy/docker/compose.yaml exec ollama ollama pull qwen3:8b
docker compose -p clinicdaddy -f deploy/docker/compose.yaml exec ollama ollama list
```

Ustaw oba endpointy aplikacji (`Rag:Ollama:Endpoint` i `Rag:Embeddings:Endpoint`) na `http://127.0.0.1:11435/` i uruchom aplikację ponownie. Nie zmieniaj konfiguracji podczas działającego importu lub indeksowania. Inny endpoint jest częścią klucza indeksu, więc sprawdź jego pokrycie i w razie potrzeby odbuduj wektory. Wolumen kontenera nie korzysta automatycznie z modeli zainstalowanych na hoście.

Domyślna konfiguracja korzysta z CPU. GPU wymaga osobnego sprawdzenia sprzętu, sterowników i integracji Docker/WSL; nie jest tu automatycznie włączane. Zobacz [oficjalną instrukcję Ollama](https://docs.ollama.com/docker).

`docker compose stop` zatrzymuje usługę bez usuwania wolumenu modeli. Nie używaj `down -v`, jeśli chcesz zachować pobrane modele. Konfiguracja nie publikuje API w sieci lokalnej i nie montuje aktywnej bazy SQLite. Obraz można przypiąć zmienną `OLLAMA_IMAGE`; przed wydaniem należy wybrać sprawdzoną wersję/digest.

## English

The base Compose setup runs Ollama on localhost port 11435, with a named model volume. WPF remains a Windows application. The backend and snapshot overlays add a separate read-only API on localhost:18080; see [Backend/README.md](../architecture/BACKEND.md) for snapshot export and startup instructions. Point generation and embedding endpoints at port 11435 after stopping active jobs. Host models are not automatically reused. GPU support, API authentication and write workers require separate implementation and validation. See [FINISHING_PLAN.md](../plans/FINISHING_PLAN.md).

Build obrazu i test kontenera przeszły. Projekt `clinicdaddy` jest widoczny w Docker Desktop, backend słucha na localhost:18080. Używaj snapshotu wyeksportowanego aktualnym narzędziem: docelowy plik ma tryb DELETE i nie wymaga WAL/SHM. Hash kopii pozostał niezmieniony po testach API. / Image building and container HTTP checks passed. The `clinicdaddy` Compose project is visible in Docker Desktop on localhost:18080. Use the current exporter to create a standalone DELETE-mode snapshot without WAL/SHM dependencies. The snapshot hash remained unchanged after API tests.
