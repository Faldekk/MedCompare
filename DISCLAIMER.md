# Disclaimer / Ograniczenia projektu

## English

MedCompare (desktop branding ClinicDaddy, technical project name DrugCompare) is an **educational software prototype**, not a clinically validated decision-support system or a certified medical device. It is not intended for diagnosis, prescribing, treatment decisions, emergency triage or determining whether medicines can be safely combined. Do not start, stop or change treatment based on its output; consult qualified professionals and current authoritative product information.

- **Missing records do not establish safety.** A failed/ambiguous name match, absent interaction, empty source list or model error is not evidence that a combination is safe. DDInter severity is a source classification, not an automatic contraindication or patient-specific conclusion.
- **Incomplete patient context:** the application does not comprehensively evaluate dose, route, timing, age, pregnancy/lactation, renal/hepatic function, comorbidities, allergies, therapeutic duplication, food or supplements. Similar names and pharmacological groups are not interchangeable chemical identities.
- **Sources and dates:** local datasets can be incomplete, stale, transformed or wrongly labelled. Import time is not publication/revision time. Polish ICD prerelease labels must not be presented as proof of the current official classification or reimbursement rules. Verify the exact edition and translation.
- **PDF/RAG limits:** no built-in OCR; extraction, section detection and retrieval can fail. Models can omit conditions or produce unsupported statements. Numbered references, literal quotes, embeddings and `reviewed`/`verified` application statuses are technical metadata, not clinical validation. Working `needs_review` sources remain unreviewed even if admitted to generation. DDInter results are displayed separately.
- **Privacy:** do not submit identifiable patient information. Optional remote model endpoints and document links may transmit data; local profiles, history, PDFs, logs, backups and vector caches may retain information. Offline availability is not a privacy or security certification.
- **Licences and affiliation:** source data, code, dependencies and model weights have separate terms. The combined database is not cleared for unrestricted redistribution or commercial use. Public availability is not a licence. No WHO, EMA, CeZ, URPL or DDInter endorsement is claimed; do not use their logos to imply one.

The software and reviewed datasets carry no project promise of accuracy, completeness, fitness for clinical use or uninterrupted availability. This statement does not waive rights or liabilities that cannot lawfully be excluded, and does not create a code/data licence or provide legal advice. See [data provenance and rights review](DrugCompare/documentation/DATA_PROVENANCE.md) and [security policy](SECURITY.md).

## Polski

MedCompare (branding ClinicDaddy, projekt techniczny DrugCompare) to **prototyp edukacyjny**, nie zwalidowany system kliniczny ani certyfikowany wyrób medyczny. Nie służy do diagnozy, przepisywania leków, zmiany leczenia, oceny nagłych stanów ani rozstrzygania, czy wolno łączyć leki. Nie rozpoczynaj, nie przerywaj i nie zmieniaj terapii na podstawie wyniku aplikacji; korzystaj z pomocy uprawnionych specjalistów i aktualnej dokumentacji produktu.

- Brak rekordu, nierozpoznana nazwa, niejednoznaczność, pusta lista źródeł i błąd modelu **nie oznaczają bezpieczeństwa**. Severity DDInter nie jest automatycznym przeciwwskazaniem ani oceną konkretnego pacjenta.
- Nie ma pełnej oceny dawki, drogi/czasu podania, wieku, ciąży/karmienia, nerek/wątroby, chorób współistniejących, alergii, dublowania terapii ani interakcji z żywnością i suplementami. Podobieństwo nazwy/grupy nie dowodzi tożsamości substancji.
- Dane mogą być niepełne, nieaktualne lub błędnie przetworzone. Data importu nie jest datą publikacji. Etykieta ICD-11 PL prerelease nie dowodzi aktualnego oficjalnego wdrożenia ani zasad rozliczeń.
- Brak OCR; parser PDF, podział na sekcje, retrieval i model mogą się mylić. Cytat i odnośnik [1] nie gwarantują poprawności interpretacji. Status aplikacji nie jest certyfikacją, a `needs_review` pozostaje źródłem niezweryfikowanym także w trybie roboczym. DDInter jest osobno.
- Nie wpisuj danych pozwalających zidentyfikować pacjenta. Zdalny endpoint i linki mogą przesyłać informacje; lokalna historia, dokumenty, logi, kopie i indeks mogą je zachować. Offline nie oznacza certyfikowanej prywatności.
- Licencje danych, kodu, zależności i modeli są odrębne. Nie zatwierdzono swobodnej dystrybucji ani komercyjnego użycia połączonej bazy. Nie deklarujemy poparcia WHO, EMA, CeZ, URPL ani DDInter.

Projekt nie gwarantuje kompletności, poprawności klinicznej ani dostępności. Dokument nie wyłącza praw i odpowiedzialności, których nie można wyłączyć zgodnie z prawem; nie jest licencją ani poradą prawną. [Pochodzenie danych](DrugCompare/documentation/DATA_PROVENANCE.md) · [Bezpieczeństwo](SECURITY.md).
