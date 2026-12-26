using DrugCompare.Infrastructure.SQLite;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DrugCompare.Tests;

internal static class LiveTestDatabase
{
    public static string SnapshotPath()
    {
        var path = Environment.GetEnvironmentVariable("CLINICDADDY_TEST_DATABASE");
        if (string.IsNullOrWhiteSpace(path))
            Assert.Inconclusive("Set CLINICDADDY_TEST_DATABASE to an explicit snapshot; the active database is never a default.");
        return SqliteConnectionFactory.ForReadOnlySnapshot(path).DatabasePath;
    }
}
