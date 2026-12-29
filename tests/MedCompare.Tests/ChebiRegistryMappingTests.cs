using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using MedCompare.Infrastructure.SQLite;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MedCompare.Tests;

[TestClass]
public sealed class ChebiRegistryMappingTests
{
    [TestMethod]
    public async Task MapsWholeFixtureOnNewCopy_PreservesSaltsAmbiguityAndUncheckedNames_AndIsIdempotent()
    {
        await Fixture(async (directory, source, vocabulary) =>
        {
            var before = Hash(source);
            var mapped = Path.Combine(directory,"mapped.db"); var report = Path.Combine(directory,"report.json");
            await ChebiRegistryMapping.RunAsync(source,mapped,vocabulary,report);
            Assert.AreEqual(before,Hash(source));
            using var json = JsonDocument.Parse(await File.ReadAllTextAsync(report));
            Assert.AreEqual(2,json.RootElement.GetProperty("AliasesPlanned").GetInt32());
            Assert.AreEqual(3,json.RootElement.GetProperty("AliasRowsInserted").GetInt32());
            Assert.AreEqual(1,json.RootElement.GetProperty("ResolvedBefore").GetInt32());
            Assert.AreEqual(3,json.RootElement.GetProperty("ResolvedAfter").GetInt32());
            var decisions = json.RootElement.GetProperty("Decisions").EnumerateArray().ToArray();
            Assert.AreEqual("ChebiEntityNotInLocalDictionary",decisions.Single(row=>row.GetProperty("Alias").GetString()=="Alpha salcatum").GetProperty("Reason").GetString());
            Assert.AreEqual("AmbiguousChebiName",decisions.Single(row=>row.GetProperty("Alias").GetString()=="Ambiguum").GetProperty("Reason").GetString());
            Assert.AreEqual("UnreviewedChebiEntityOrSynonym",decisions.Single(row=>row.GetProperty("Alias").GetString()=="Unreviewed").GetProperty("Reason").GetString());
            var resolver = new SqliteRegistryMedicationResolver(SqliteConnectionFactory.ForReadOnlySnapshot(mapped));
            Assert.IsTrue((await resolver.ResolveAsync(10)).CanTransfer);
            Assert.IsFalse((await resolver.ResolveAsync(11)).CanTransfer,"Never collapse salt to parent.");
            Assert.IsFalse((await resolver.ResolveAsync(12)).CanTransfer,"Never choose first ambiguous identity.");
            var second = Path.Combine(directory,"second.json");
            await ChebiRegistryMapping.RunAsync(mapped,Path.Combine(directory,"second.db"),vocabulary,second);
            using var repeated = JsonDocument.Parse(await File.ReadAllTextAsync(second));
            Assert.AreEqual(0,repeated.RootElement.GetProperty("AliasRowsInserted").GetInt32());
            Assert.AreEqual(3,repeated.RootElement.GetProperty("ResolvedAfter").GetInt32());
        });
    }

    [TestMethod]
    public async Task DryRunAndPathGuardsNeverWriteTheSourceOrOverwriteFiles()
    {
        await Fixture(async (directory,source,vocabulary) =>
        {
            var hash=Hash(source); var report=Path.Combine(directory,"dry.json");
            await ChebiRegistryMapping.RunAsync(source,null,vocabulary,report);
            Assert.AreEqual(hash,Hash(source));
            using var json=JsonDocument.Parse(await File.ReadAllTextAsync(report));
            Assert.IsFalse(json.RootElement.GetProperty("Applied").GetBoolean());
            await Assert.ThrowsExceptionAsync<ArgumentException>(()=>ChebiRegistryMapping.RunAsync(source,source,vocabulary,Path.Combine(directory,"other.json")));
            await Assert.ThrowsExceptionAsync<ArgumentException>(()=>ChebiRegistryMapping.RunAsync(source,null,vocabulary,report));
            var active=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ClinicDaddy","data","medcompare.db");
            await Assert.ThrowsExceptionAsync<ArgumentException>(()=>ChebiRegistryMapping.RunAsync(source,active,vocabulary,Path.Combine(directory,"active.json")));
            await Assert.ThrowsExceptionAsync<ArgumentException>(()=>ChebiRegistryMapping.RunAsync(active,null,vocabulary,Path.Combine(directory,"active-source.json")));
            Assert.AreEqual(hash,Hash(source));
        });
    }

    [TestMethod]
    public async Task ConflictingLocalIdsAndUncheckedShadowEntityAreNotApproved()
    {
        await Fixture(async (directory,source,vocabulary) =>
        {
            await Execute(source,"UPDATE active_substances SET ddinter_id='DDInter99' WHERE id=2");
            // Even an unchecked competing ChEBI entity must make a name ambiguous, not disappear from uniqueness checks.
            WriteGzip(Path.Combine(vocabulary,"compounds.tsv.gz"),Compounds+"104\tShadow\t3\tShadow\t2\n");
            WriteGzip(Path.Combine(vocabulary,"names.tsv.gz"),Names+"99\t104\tBeta latinum\tSYNONYM\t3\tBeta latinum\n");
            var report=Path.Combine(directory,"conflicts.json");
            await ChebiRegistryMapping.RunAsync(source,null,vocabulary,report);
            using var json=JsonDocument.Parse(await File.ReadAllTextAsync(report));
            Assert.AreEqual(0,json.RootElement.GetProperty("AliasesPlanned").GetInt32());
            var decisions=json.RootElement.GetProperty("Decisions").EnumerateArray().ToArray();
            Assert.AreEqual("ConflictingLocalIdentities",decisions.Single(row=>row.GetProperty("Alias").GetString()=="Alpha latinum").GetProperty("Reason").GetString());
            Assert.AreEqual("AmbiguousChebiName",decisions.Single(row=>row.GetProperty("Alias").GetString()=="Beta latinum").GetProperty("Reason").GetString());
        });
    }

    [TestMethod]
    public async Task InsertFailureRollsBackEveryAliasAndKeepsOriginalBackup()
    {
        await Fixture(async (directory,source,vocabulary) =>
        {
            await Execute(source,"CREATE TRIGGER reject_test_alias BEFORE INSERT ON active_substance_synonyms WHEN NEW.active_substance_id=3 BEGIN SELECT RAISE(ABORT,'fixture failure'); END");
            var hash=Hash(source); var destination=Path.Combine(directory,"failed.db"); var report=Path.Combine(directory,"failed.json");
            await Assert.ThrowsExceptionAsync<SqliteException>(()=>ChebiRegistryMapping.RunAsync(source,destination,vocabulary,report));
            Assert.AreEqual(hash,Hash(source)); Assert.IsFalse(File.Exists(report));
            await using var connection=new SqliteConnection($"Data Source={destination};Mode=ReadOnly;Pooling=False");
            await connection.OpenAsync(); await using var command=connection.CreateCommand(); command.CommandText="SELECT COUNT(*) FROM active_substance_synonyms";
            Assert.AreEqual(0L,(long)(await command.ExecuteScalarAsync())!);
        });
    }

    private const string Compounds="id\tname\tstatus_id\tascii_name\tstars\n100\tEnglishAlpha\t1\tEnglishAlpha\t3\n101\tEnglishBeta\t1\tEnglishBeta\t3\n102\tAlpha salt\t1\tAlpha salt\t3\n";
    private const string Names="id\tcompound_id\tname\ttype\tstatus_id\tascii_name\n1\t100\tAlpha latinum\tSYNONYM\t1\tAlpha latinum\n2\t101\tBeta latinum\tSYNONYM\t1\tBeta latinum\n3\t102\tAlpha salcatum\tSYNONYM\t1\tAlpha salcatum\n4\t100\tAmbiguum\tSYNONYM\t1\tAmbiguum\n5\t101\tAmbiguum\tSYNONYM\t1\tAmbiguum\n6\t100\tUnreviewed\tSYNONYM\t3\tUnreviewed\n";
    private static async Task Fixture(Func<string,string,string,Task> test)
    {
        var directory=Path.Combine(Path.GetTempPath(),"chebi-mapping-"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        var source=Path.Combine(directory,"source.db"); var vocabulary=Path.Combine(directory,"vocabulary"); Directory.CreateDirectory(vocabulary);
        try
        {
            await SqliteSchemaBootstrap.CreateNewAsync(source);
            await Execute(source,"""
                INSERT INTO active_substances(id,name,normalized_name,ddinter_id) VALUES(1,'EnglishAlpha','englishalpha','DDInter1'),(2,'EnglishAlpha','englishalpha','DDInter1'),(3,'EnglishBeta','englishbeta','DDInter2');
                INSERT INTO polish_drug_registry_items(id,product_name,active_substance_text) VALUES
                (10,'Mixed','Alpha latinum; Beta latinum'),(11,'Salt','Alpha salcatum'),(12,'Ambiguous','Ambiguum'),(13,'Unchecked','Unreviewed'),
                (14,'Unknown','Not in dictionary'),(15,'Direct','EnglishAlpha'),(16,'Missing',NULL),(17,'Single','Alpha latinum');
                """);
            File.WriteAllText(Path.Combine(vocabulary,"README"),"ChEBI Release: 999\nFixture only");
            File.WriteAllText(Path.Combine(vocabulary,"LICENSE"),"Attribution 4.0 — fixture, not an external data grant");
            WriteGzip(Path.Combine(vocabulary,"compounds.tsv.gz"),Compounds); WriteGzip(Path.Combine(vocabulary,"names.tsv.gz"),Names);
            WriteGzip(Path.Combine(vocabulary,"status.tsv.gz"),"id\tname\n1\tCHECKED\n3\tOK\n7\tDEPRECATED\n");
            await test(directory,source,vocabulary);
        }
        finally { SqliteConnection.ClearAllPools(); Directory.Delete(directory,true); }
    }
    private static void WriteGzip(string path,string content)
    { using var file=File.Create(path); using var gzip=new GZipStream(file,CompressionMode.Compress); using var writer=new StreamWriter(gzip); writer.Write(content); }
    private static async Task Execute(string path,string sql)
    { await using var connection=new SqliteConnection($"Data Source={path};Pooling=False"); await connection.OpenAsync(); await using var command=connection.CreateCommand(); command.CommandText=sql; await command.ExecuteNonQueryAsync(); }
    private static string Hash(string path) { using var file=File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(file)); }
}
