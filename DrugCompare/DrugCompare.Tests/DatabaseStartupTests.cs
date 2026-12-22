using DrugCompare.Infrastructure.SQLite;
using Microsoft.Extensions.Configuration;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DrugCompare.Tests;

[TestClass]
public class DatabaseStartupTests
{
    [TestMethod]
    public void MissingConfiguredDatabase_ExplainsRecovery_AndDoesNotCreateFile()
    {
        var path = Path.Combine(Path.GetTempPath(), $"clinicdaddy-missing-{Guid.NewGuid():N}.db");
        var exception = Assert.ThrowsException<FileNotFoundException>(() => new SqliteConnectionFactory(Config(path)));
        Assert.AreEqual(path, exception.FileName);
        StringAssert.Contains(exception.Message, path);
        StringAssert.Contains(exception.Message, "Przywróć bazę");
        Assert.IsFalse(File.Exists(path));
    }

    [TestMethod]
    public void EmptyDatabase_IsRejectedWithoutModification()
    {
        var path = Path.GetTempFileName();
        try
        {
            var exception = Assert.ThrowsException<InvalidOperationException>(() => new SqliteConnectionFactory(Config(path)));
            StringAssert.Contains(exception.Message, "pusta lub uszkodzona");
            Assert.AreEqual(0L, new FileInfo(path).Length);
        }
        finally { File.Delete(path); }
    }

    private static IConfiguration Config(string path) => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
                { DataSource = path, Pooling = false }.ToString()
        }).Build();
}
