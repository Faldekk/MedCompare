import unittest
from validate_pubchem_names import simple


class PubChemPreparationTests(unittest.TestCase):
    def test_exact_unqualified_names_only(self):
        self.assertTrue(simple("Rivaroxabanum"))
        for value in ("Alpha hydricum", "Alphahydricum", "Alpha-natrium", "Alpha;Beta", "A1pha", "Beta hydrochloridum"):
            self.assertFalse(simple(value), value)


if __name__ == "__main__":
    unittest.main()
