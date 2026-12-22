using DrugCompare.Application.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DrugCompare.Tests.Contracts;

[TestClass]
[TestCategory("Deterministic")]
public class LocalDataPathsTests
{
    [TestMethod]
    public void DefaultLocation_RemainsUnchanged()
        => Assert.AreEqual(Path.Combine(Path.GetTempPath(), "ClinicDaddy"), LocalDataPaths.ResolveRoot(null, Path.GetTempPath()));

    [TestMethod]
    public void IsolatedRoot_IsExplicitAndAbsolute()
    {
        var root = Path.Combine(Path.GetTempPath(), "portable-fixture");
        Assert.AreEqual(Path.GetFullPath(root), LocalDataPaths.ResolveRoot(root, "unused"));
        Assert.ThrowsException<ArgumentException>(() => LocalDataPaths.ResolveRoot("relative/profile", Path.GetTempPath()));
    }
}
