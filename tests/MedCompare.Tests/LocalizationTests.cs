using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MedCompare.Application.Models.Rag;
using MedCompare.Application.Services.Implementations.Rag;
using MedCompare.Localization;
using MedCompare.Presentation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MedCompare.Tests;

[TestClass]
[TestCategory("Deterministic")]
[DoNotParallelize]
public sealed class LocalizationTests
{
    private string _previousLanguage = "pl";

    [TestInitialize]
    public void IsolateDiagnosticLanguage()
    {
        _previousLanguage = DiagnosticText.Language;
        DiagnosticText.Language = "pl";
    }

    [TestCleanup]
    public void RestoreDiagnosticLanguage() => DiagnosticText.Language = _previousLanguage;

    [TestMethod]
    public void EveryDiagnosticTemplateHasMatchingParametersAndRoundTripsInBothLanguages()
    {
        var catalog = DiagnosticCatalog();
        Assert.IsTrue(catalog.Count > 0, "The diagnostic catalog must not silently disappear.");
        foreach (var (key, message) in catalog)
        {
            var polish = CompositeFormat.Parse(message.Pl);
            var english = CompositeFormat.Parse(message.En);
            CollectionAssert.AreEquivalent(SlotIndices(message.Pl), SlotIndices(message.En), key);
            Assert.AreEqual(polish.MinimumArgumentCount, english.MinimumArgumentCount, key);
            var arguments = Enumerable.Range(0, polish.MinimumArgumentCount)
                .Select(index => (object?)$"⟦argument-{index}: {{literal}} [source] zażółć⟧").ToArray();

            DiagnosticText.Language = "pl";
            var renderedPolish = DiagnosticText.Get(key, arguments);
            DiagnosticText.Language = "en";
            var renderedEnglish = DiagnosticText.Get(key, arguments);
            Assert.AreEqual(renderedEnglish, DiagnosticText.TranslateExisting(renderedPolish), $"PL → EN: {key}");
            DiagnosticText.Language = "pl";
            Assert.AreEqual(renderedPolish, DiagnosticText.TranslateExisting(renderedEnglish), $"EN → PL: {key}");
        }
    }

    [DataTestMethod]
    [DataRow("pl", "pl-PL")]
    [DataRow("en", "en-US")]
    public void DiagnosticFormattingUsesSelectedLanguageRatherThanAmbientCulture(string language, string culture)
    {
        var previousCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ja-JP");
            var numericTemplates = DiagnosticCatalog().Where(entry => entry.Value.Pl.Contains(":N0}", StringComparison.Ordinal)
                && entry.Value.En.Contains(":N0}", StringComparison.Ordinal)).ToArray();
            Assert.IsTrue(numericTemplates.Length > 0);
            DiagnosticText.Language = language;
            foreach (var (key, message) in numericTemplates)
            {
                var template = language == "en" ? message.En : message.Pl;
                var arguments = Enumerable.Range(0, CompositeFormat.Parse(template).MinimumArgumentCount)
                    .Select(index => (object?)(12345 + index)).ToArray();
                Assert.AreEqual(string.Format(CultureInfo.GetCultureInfo(culture), template, arguments),
                    DiagnosticText.Get(key, arguments), key);
            }
        }
        finally { CultureInfo.CurrentCulture = previousCulture; }
    }

    [DataTestMethod]
    [DataRow("")]
    [DataRow("de")]
    [DataRow("EN")]
    public void UnsupportedDiagnosticLanguageFallsBackToPolish(string language)
    {
        DiagnosticText.Language = "en";
        DiagnosticText.Language = language;
        Assert.AreEqual("pl", DiagnosticText.Language);
    }

    [TestMethod]
    public void UnknownContentIsNotSubstringTranslated()
    {
        var message = DiagnosticCatalog().Values.First(value => value.Pl != value.En
            && CompositeFormat.Parse(value.Pl).MinimumArgumentCount == 0 && !value.Pl.Contains('\n'));
        var content = $"ORIGINAL_RECORD_BEGIN {{{{0}}}} «{message.Pl}» ORIGINAL_RECORD_END";
        DiagnosticText.Language = "en";
        Assert.AreEqual(content, DiagnosticText.TranslateExisting(content));
        Assert.AreEqual(content, DiagnosticText.Get(content));
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void ExistingRagAnswerCanBeReformattedWithoutChangingQuotationsOrSourceData(int findingCount)
    {
        var sources = Enumerable.Range(0, findingCount).Select(index => new KnowledgeChunkResult
        {
            Id = 1000 + index * 41,
            ProductName = $"FIXTURE_PRODUCT_{index}_ąęść",
            SectionNumber = "4.5",
            ReviewStatus = index % 2 == 0 ? "needs_review" : "reviewed",
            SourceUrl = $"https://example.invalid/source-{index}.pdf"
        }).ToArray();
        var answer = new RagAnswer
        {
            ModelWasCalled = true,
            Findings = sources.Select((source, index) => new RagFinding
            {
                SourceIds = [source.Id],
                EvidenceQuote = $"ORIGINAL_QUOTATION_{index}: literal {{0}}, [reference] and zażółć remain unchanged."
            }).ToList()
        };
        var originalAnswer = JsonSerializer.Serialize(answer);
        var originalSources = JsonSerializer.Serialize(sources);

        DiagnosticText.Language = "pl";
        var polish = RagAnswerFormatter.Format(answer, sources);
        DiagnosticText.Language = "en";
        var english = RagAnswerFormatter.Format(answer, sources);
        Assert.AreNotEqual(polish, english, "Application headings must follow the selected language.");
        foreach (var finding in answer.Findings)
        {
            StringAssert.Contains(polish, finding.EvidenceQuote);
            StringAssert.Contains(english, finding.EvidenceQuote);
        }
        foreach (var source in sources)
        {
            StringAssert.Contains(polish, source.ProductName!);
            StringAssert.Contains(english, source.ProductName!);
            StringAssert.Contains(english, source.ReviewStatus);
            StringAssert.Contains(english, source.SourceUrl!);
        }
        DiagnosticText.Language = "pl";
        Assert.AreEqual(polish, RagAnswerFormatter.Format(answer, sources));
        Assert.AreEqual(originalAnswer, JsonSerializer.Serialize(answer));
        Assert.AreEqual(originalSources, JsonSerializer.Serialize(sources));
    }

    [TestMethod]
    public void ContextualModelProseIsVerbatimEvenWhenItLooksLikeAnApplicationMessage()
    {
        var registeredMessage = DiagnosticCatalog().Values.First(value => value.Pl != value.En
            && CompositeFormat.Parse(value.Pl).MinimumArgumentCount == 0);
        var source = new KnowledgeChunkResult
        {
            Id = 71, ProductName = "FIXTURE_CONTEXT_PRODUCT", SectionNumber = "4.5", ReviewStatus = "needs_review"
        };
        var answer = new RagAnswer
        {
            InsufficientEvidence = true, ModelWasCalled = true,
            ModelLimitationSummary = registeredMessage.Pl, ContextSources = [source]
        };
        DiagnosticText.Language = "pl";
        var polish = RagAnswerFormatter.Format(answer, []);
        DiagnosticText.Language = "en";
        var english = RagAnswerFormatter.Format(answer, []);
        Assert.AreNotEqual(polish, english);
        StringAssert.Contains(polish, registeredMessage.Pl);
        StringAssert.Contains(english, registeredMessage.Pl);
        StringAssert.Contains(english, source.ProductName!);
        Assert.AreEqual(registeredMessage.Pl, answer.ModelLimitationSummary);
        Assert.AreEqual("needs_review", source.ReviewStatus);
    }

    [TestMethod]
    public void PlainModelSummaryIsNotTreatedAsDiagnosticText()
    {
        var message = DiagnosticCatalog().Values.First(value => value.Pl != value.En
            && CompositeFormat.Parse(value.Pl).MinimumArgumentCount == 0);
        var answer = new RagAnswer { InsufficientEvidence = true, ModelWasCalled = true, Summary = message.Pl };
        DiagnosticText.Language = "en";
        Assert.AreEqual(message.Pl, RagAnswerFormatter.Format(answer, []));
    }

    [TestMethod]
    public void FreshUiLanguageDefaultsToPolishAndIgnoresUnsupportedSelections()
    {
        var ui = new UiLanguage();
        Assert.AreEqual("pl", ui.Language);
        ui.Language = "en";
        ui.Language = "unsupported";
        Assert.AreEqual("en", ui.Language);
        Assert.AreEqual("en", DiagnosticText.Language);
    }

    [DataTestMethod]
    [DataRow("")]
    [DataRow("{")]
    [DataRow("null")]
    [DataRow("[]")]
    [DataRow("{}")]
    [DataRow("{\"Language\":true}")]
    [DataRow("{\"Language\":23}")]
    [DataRow("{\"Language\":[]}")]
    [DataRow("{\"Language\":\"unsupported\"}")]
    public void InvalidPreferenceDoesNotBreakFreshUiOrModifyTheFile(string content)
    {
        WithTemporaryPreference(path =>
        {
            File.WriteAllText(path, content);
            var ui = new UiLanguage();
            ui.Initialize(path);
            Assert.AreEqual("pl", ui.Language);
            Assert.AreEqual(content, File.ReadAllText(path), "Reading preferences must not rewrite them.");
        });
    }

    [TestMethod]
    public void PreferencePersistsAndReloadsOnlyInsideTheExplicitTemporaryProfile()
    {
        WithTemporaryPreference(path =>
        {
            var ui = new UiLanguage();
            ui.Initialize(path);
            ui.Language = "en";
            using (var json = JsonDocument.Parse(File.ReadAllText(path)))
                Assert.AreEqual("en", json.RootElement.GetProperty("Language").GetString());
            Assert.AreEqual(string.Empty, ui.PersistenceNotice);
            CollectionAssert.AreEquivalent(new[] { Path.GetFileName(path) },
                Directory.GetFiles(Path.GetDirectoryName(path)!).Select(Path.GetFileName).ToArray());
            var restored = new UiLanguage();
            restored.Initialize(path);
            Assert.AreEqual("en", restored.Language);
        });
    }

    private static IReadOnlyDictionary<string, (string Pl, string En)> DiagnosticCatalog()
    {
        var field = typeof(DiagnosticText).GetField("Messages", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.IsNotNull(field, "Locate the full resource catalog instead of testing a hard-coded message subset.");
        var catalog = field!.GetValue(null) as IReadOnlyDictionary<string, (string Pl, string En)>;
        Assert.IsNotNull(catalog);
        return catalog!;
    }

    private static int[] SlotIndices(string template) => Regex.Matches(template, @"(?<!\{)\{(\d+)(?:,[^:}]+)?(?::[^}]+)?\}(?!\})")
        .Cast<Match>().Select(match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)).Distinct().ToArray();

    private static void WithTemporaryPreference(Action<string> test)
    {
        var directory = Path.Combine(Path.GetTempPath(), "MedCompare-localization-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try { test(Path.Combine(directory, "ui-language.json")); }
        finally { Directory.Delete(directory, recursive: true); }
    }
}
