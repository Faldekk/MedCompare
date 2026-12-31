using MedCompare.Application.Models.Rag;
using MedCompare.Application.Services.Implementations.Rag;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MedCompare.Tests;

[TestClass]
[TestCategory("Deterministic")]
public sealed class QueryIntentLanguageTests
{
    [TestMethod]
    [DataRow("Jakie interakcje ma lek?", "What interactions does this medicine have?", QueryIntent.Interaction)]
    [DataRow("Czy można łączyć dwa leki?", "Can the two medicines be taken with each other?", QueryIntent.Interaction)]
    [DataRow("Jakie są przeciwwskazania?", "What are the contraindications?", QueryIntent.Contraindication)]
    [DataRow("Stosowanie w ciąży", "Use during pregnancy", QueryIntent.PregnancyLactation)]
    [DataRow("Karmienie piersią", "Breastfeeding", QueryIntent.PregnancyLactation)]
    [DataRow("Działania niepożądane", "Adverse reactions", QueryIntent.AdverseReaction)]
    [DataRow("Skutki uboczne", "Side effects", QueryIntent.AdverseReaction)]
    [DataRow("Dawkowanie leku", "Medicine dosage", QueryIntent.Posology)]
    [DataRow("Przedawkowanie leku", "Medicine overdose", QueryIntent.Overdose)]
    [DataRow("Niewydolność nerek", "Kidney impairment", QueryIntent.RenalImpairment)]
    [DataRow("Niewydolność wątroby", "Liver impairment", QueryIntent.HepaticImpairment)]
    [DataRow("Farmakokinetyka", "Pharmacokinetics", QueryIntent.Pharmacokinetics)]
    [DataRow("Substancje pomocnicze", "Excipients", QueryIntent.Excipient)]
    [DataRow("Ostrzeżenia", "Warnings", QueryIntent.Warning)]
    public void EquivalentLanguageQuestions_HaveTheSameIntentAndPreferredSections(string polish, string english, QueryIntent expected)
    {
        Assert.AreEqual(expected, QueryIntentClassifier.Classify(polish));
        Assert.AreEqual(expected, QueryIntentClassifier.Classify(english));
        CollectionAssert.AreEqual(QueryIntentClassifier.PreferredSections(expected).ToArray(),
            QueryIntentClassifier.PreferredSections(QueryIntentClassifier.Classify(english)).ToArray());
    }

    [TestMethod]
    [DataRow("PRZEDAWKOWANIE", QueryIntent.Overdose)]
    [DataRow("OVERDOSE", QueryIntent.Overdose)]
    [DataRow("DOSAGE", QueryIntent.Posology)]
    [DataRow("DAWKOWANIE", QueryIntent.Posology)]
    public void SpecificOverdoseStem_IsNotSwallowedByGeneralDoseMatching(string query, QueryIntent expected)
        => Assert.AreEqual(expected, QueryIntentClassifier.Classify(query));

    [TestMethod]
    [DataRow("Warnings while taking a medicine", QueryIntent.Warning)]
    [DataRow("Show this medicine profile", QueryIntent.Unknown)]
    [DataRow("Ile tego leku?", QueryIntent.Posology)]
    public void PolishQuantityWord_DoesNotMatchPartsOfEnglishWords(string query, QueryIntent expected)
        => Assert.AreEqual(expected, QueryIntentClassifier.Classify(query));
}
