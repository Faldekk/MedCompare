using MedCompare.Application.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MedCompare.Tests.Contracts;

[TestClass]
[TestCategory("Deterministic")]
public sealed class MedicationSelectionTests
{
    [TestMethod]
    public void SelectionSnapshotsInputWithoutLosingProductOrUpstreamIdentity()
    {
        var components = new List<MedicationSubstanceSelection> { new(7, "Synthetic A", "DDInter7", SubstanceMatchStatus.Matched) };
        var selection = new MedicationSelection("catalog-v1", 12, "Synthetic product", components, "RPL-42");
        components[0] = new(99, "Changed", null, SubstanceMatchStatus.NotFound);
        components.Add(new(8, "Synthetic B", "DDInter8", SubstanceMatchStatus.Matched));
        Assert.AreEqual("catalog-v1", selection.DatasetId);
        Assert.AreEqual(12L, selection.ProductId);
        Assert.AreEqual("RPL-42", selection.RegistryId);
        Assert.AreEqual("Synthetic product", selection.ProductName);
        Assert.AreEqual(1, selection.Substances.Count);
        Assert.AreEqual(7L, selection.Substances[0].LocalSubstanceId);
        Assert.AreEqual("DDInter7", selection.Substances[0].UpstreamId);
        Assert.IsTrue(selection.HasOnlyResolvedSubstances);
        Assert.ThrowsExactly<NotSupportedException>(() => ((IList<MedicationSubstanceSelection>)selection.Substances).Clear());
    }

    [DataTestMethod]
    [DataRow(SubstanceMatchStatus.Unspecified)]
    [DataRow(SubstanceMatchStatus.NotFound)]
    [DataRow(SubstanceMatchStatus.AmbiguousName)]
    [DataRow(SubstanceMatchStatus.ConflictingUpstreamIds)]
    [DataRow(SubstanceMatchStatus.MissingUpstreamId)]
    [DataRow(SubstanceMatchStatus.InvalidUpstreamId)]
    public void PartialOrUncertainCompositionIsNotTreatedAsFullyResolved(SubstanceMatchStatus status)
    {
        var selection = new MedicationSelection("catalog-v1", 12, "Synthetic product",
            [new(7, "Synthetic A", "DDInter7", SubstanceMatchStatus.Matched), new(8, "Unresolved B", "DDInter8", status)]);
        Assert.AreEqual(2, selection.Substances.Count, "Do not silently drop unresolved components.");
        Assert.IsFalse(selection.HasOnlyResolvedSubstances);
    }

    [TestMethod]
    public void LocalIdAndDatasetIdentityAreRequiredNotInferredFromNames()
    {
        foreach (var id in new long?[] { null, 0, -1 })
        {
            var selection = new MedicationSelection("catalog-v1", 12, "Synthetic product",
                [new(id, "Exact synthetic name", "DDInter7", SubstanceMatchStatus.Matched)]);
            Assert.IsFalse(selection.HasOnlyResolvedSubstances);
        }
        var empty = new MedicationSelection("catalog-v1", 12, "Synthetic product", []);
        Assert.IsFalse(empty.HasOnlyResolvedSubstances);
        Assert.IsTrue(empty.BelongsToDataset("catalog-v1"));
        Assert.IsFalse(empty.BelongsToDataset("catalog-v2"));
        Assert.IsFalse(empty.BelongsToDataset("CATALOG-V1"));
        Assert.IsFalse(empty.BelongsToDataset(null));
    }

    [TestMethod]
    public void InvalidProductIdentityAndUnnamedComponentsAreRejected()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new MedicationSelection(" ", 12, "Synthetic product", []));
        Assert.ThrowsExactly<ArgumentException>(() => new MedicationSelection("catalog-v1", 12, " ", []));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MedicationSelection("catalog-v1", 0, "Synthetic product", []));
        Assert.ThrowsExactly<ArgumentException>(() => new MedicationSelection("catalog-v1", 12, "Synthetic product",
            [new(7, " ", "DDInter7", SubstanceMatchStatus.Matched)]));
    }
}
