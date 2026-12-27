# Odświeżenie WPF / WPF refresh

## PL

- Jasna, płaska paleta medyczna: biel, delikatny błękit i czytelny granat. Usunięto zbędne obramowania sekcji w widokach.
- Wektorowe ikony nawigacji, bez dodatkowych fontów ani zależności. Zwinięta nawigacja zachowuje podpowiedzi i nazwy dostępności.
- Dyskretne animacje naciśnięcia przycisków i pojawiania się sekcji; respektują systemowe wyłączenie animacji.
- Automatyczne zwijanie nawigacji poniżej 1040 px i przywracanie od 1120 px. Test układu obejmuje 960×640, 1100×700 i 1400×900.
- Przyciski dokumentów rejestru zawijają się zamiast wymuszać stałą szerokość.
- Regresja Release: 152 zaliczone, 10 testów operacyjnych pominiętych, 0 błędów.

Podgląd developerski uruchomiono na oddzielnym profilu z kopią bazy. Na prośbę użytkownika **nie aktualizowano paczki portable ani obrazu Dockera**. Ocena wizualna na dodatkowych skalach DPI pozostaje osobnym testem manualnym.

## EN

The shared WPF theme now uses flat white surfaces, soft blue accents, vector navigation icons and subtle system-animation-aware transitions. Redundant section frames were removed across views. Navigation automatically collapses below 1040 px and restores from 1120 px; layout tests cover 960×640, 1100×700 and 1400×900. Registry document actions wrap instead of forcing a fixed width.

Release regression: 152 passed, 10 opt-in tests skipped, no failures. The developer preview uses a separate database-copy profile. Portable and Docker packaging are deliberately paused. Additional manual DPI checks are still recommended.
