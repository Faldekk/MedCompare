import unittest
from extract_urpl_titles import parse_table


class TitleTableTests(unittest.TestCase):
    HEADER = ["Nazwa łacińska", "Nazwa angielska, francuska", "Nazwa polska"]

    def test_explicit_bilingual_rows_and_native_line_wrap(self):
        rows = parse_table([self.HEADER, ["Alpha\nlatinum", "English alpha;\nFrench alpha", "Polski"]], 7)
        self.assertEqual("Alpha latinum", rows[0]["LatinName"])
        self.assertEqual("English alpha", rows[0]["EnglishName"])
        self.assertEqual(7, rows[0]["Page"])
        self.assertEqual("ExactBilingualRow", rows[0]["Status"])

    def test_shared_english_french_marker(self):
        rows = parse_table([self.HEADER, ["Beta", "English beta*", "Polski"]], 3)
        self.assertEqual("English beta", rows[0]["EnglishName"])
        self.assertEqual("ExactBilingualRow", rows[0]["Status"])

    def test_complex_cells_missing_language_boundary_and_page_fragments_are_not_accepted(self):
        rows = parse_table([self.HEADER, ["Alpha (Salt)", "Alpha salt; French", "P"],
                            ["Beta", "No boundary", "P"], [None, "Continuation; French", "P"]], 9)
        self.assertEqual(2, len(rows))
        self.assertTrue(all(row["Status"] == "ReviewRequired" for row in rows))

    def test_non_substance_tables_are_ignored(self):
        self.assertEqual([], parse_table([["Nr", "Nazwa angielska", "Nazwa polska"], ["2.1", "Apparatus", "Aparat"]], 1))


if __name__ == "__main__":
    unittest.main()
