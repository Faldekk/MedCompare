using MedCompare.Infrastructure.SQLite;
using Microsoft.Extensions.Configuration;
if(args.Length==5 && args[0]=="run-rag-pair")
{
    var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{["Rag:Ollama:Enabled"]="true",["Rag:AllowNeedsReview"]="true",["Rag:Ollama:Endpoint"]="http://127.0.0.1:11434/",["Rag:Ollama:Model"]="qwen3:8b"}).Build();
    var retriever=new MedCompare.Infrastructure.SQLite.Rag.SqliteFtsRagRetriever(SqliteConnectionFactory.ForReadOnlySnapshot(args[1]));
    var sources=new List<MedCompare.Application.Models.Rag.KnowledgeChunkResult>();
    foreach(var name in new[]{args[2],args[3]})
        foreach(var source in await retriever.RetrieveAsync(name,new MedCompare.Application.Models.Rag.RagRetrievalOptions{IncludeNeedsReview=true,SectionNumber="4.5",Limit=2}))
        {source.RequiredInteractionSubstances=[args[2],args[3]];sources.Add(source);}
    using var client=new HttpClient();
    var service=new MedCompare.Application.Services.Implementations.Rag.OllamaRagAnswerService(client,config,new MedCompare.Application.Services.Implementations.Rag.RagAnswerValidator(config));
    var answer=await service.GenerateAsync(args[4],sources);
    Console.WriteLine($"ModelWasCalled={answer.ModelWasCalled}; sources={sources.Count}; insufficientEvidence={answer.InsufficientEvidence}");
    Console.WriteLine(answer.Summary);return;
}
if(args.Length==4 && args[0]=="diagnose-rag-pair")
{
    var retriever=new MedCompare.Infrastructure.SQLite.Rag.SqliteFtsRagRetriever(SqliteConnectionFactory.ForReadOnlySnapshot(args[1]));
    foreach(var name in new[]{args[2],args[3]})
    {
        foreach(var requirePair in new[]{false,true})
        {
            var results=await retriever.RetrieveAsync(name,new MedCompare.Application.Models.Rag.RagRetrievalOptions{IncludeNeedsReview=true,SectionNumber="4.5",Limit=5,RequiredInteractionSubstances=requirePair?[args[2],args[3]]:[]});
            Console.WriteLine($"{name}; require-pair={requirePair}; results={results.Count}; statuses={string.Join(',',results.Select(row=>row.ReviewStatus))}");
        }
    }
    return;
}
if(args.Length==6 && args[0]=="import-icd11-languages")
{
    await Icd11ReleaseImport.RunAsync(args[1],args[2],args[3],args[4],args[5]);
    Console.WriteLine("PL prerelease + official EN ICD imported to a NEW copy; legacy table and source backup preserved.");return;
}
if (args.Length == 7 && args[0] == "stage-rpl-gsrs-forms")
{
    await GsrsChemicalFormEvidence.StageAsync(args[1], args[2], args[3], args[4], args[5], args[6]);
    Console.WriteLine("Chemical forms staged on NEW copy; no aliases or interaction transfer approvals added."); return;
}
if (args.Length == 7 && args[0] == "map-rpl-pubchem")
{
    await PubChemRegistryMapping.RunAsync(args[1], args[2], args[3], args[4], args[5], args[6]);
    Console.WriteLine("Exact PubChem/FDA identities applied to NEW snapshot; backup unchanged."); return;
}
if (args.Length == 6 && args[0] == "plan-rpl-pubchem")
{
    await PubChemRegistryMapping.RunAsync(args[1], null, args[2], args[3], args[4], args[5]);
    Console.WriteLine("PubChem/FDA exact identity plan exported; no database written."); return;
}
if(args.Length==5 && args[0]=="plan-rpl-urpl-unii")
{
    await UrplUnIIRegistryMapping.RunAsync(args[1],null,args[2],args[3],args[4]);
    Console.WriteLine("Remaining names classified; URPL/UNII exact plan exported; no database written."); return;
}
if(args.Length==6 && args[0]=="map-rpl-urpl-unii")
{
    await UrplUnIIRegistryMapping.RunAsync(args[1],args[2],args[3],args[4],args[5]);
    Console.WriteLine("URPL/UNII exact mappings applied to a NEW copy; original backup unchanged."); return;
}
if (args.Length == 4 && args[0] == "plan-rpl-chebi")
{
    await ChebiRegistryMapping.RunAsync(args[1], null, args[2], args[3]);
    Console.WriteLine("Exact checked-ChEBI plan exported; no database written.");
    return;
}
if (args.Length == 5 && args[0] == "map-rpl-chebi")
{
    await ChebiRegistryMapping.RunAsync(args[1], args[2], args[3], args[4]);
    Console.WriteLine("ChEBI aliases applied to a NEW snapshot only; original backup SHA-256 unchanged.");
    return;
}
if (args.Length == 3 && args[0] == "audit-rpl-mapping")
{
    await RegistryMappingAudit.ExportAsync(args[1], args[2]);
    Console.WriteLine("Full RPL catalog audited; advisory mapping queue exported; snapshot SHA-256 unchanged. No aliases imported.");
    return;
}
if (args.Length == 4 && args[0] == "resolve-rpl")
{
    var factory = SqliteConnectionFactory.ForReadOnlySnapshot(args[1]);
    static string HashSnapshot(string path)
    {
        using var input = File.OpenRead(path);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(input));
    }
    var before = HashSnapshot(factory.DatabasePath);
    var result = await new SqliteRegistryMedicationResolver(factory).ResolveAsync(long.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture));
    var after = HashSnapshot(factory.DatabasePath);
    if (before != after) throw new InvalidOperationException("Snapshot changed during verification.");
    var options = new System.Text.Json.JsonSerializerOptions { WriteIndented = true };
    options.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
    await using var output = new FileStream(args[3], FileMode.CreateNew, FileAccess.Write);
    await System.Text.Json.JsonSerializer.SerializeAsync(output, new { SnapshotSha256 = before, Unchanged = true, Result = result }, options);
    Console.WriteLine($"{result.Product?.ProductName}: {result.Status}; components={result.Components.Count}; canTransfer={result.CanTransfer}");
    return;
}
if (args.Length == 4 && args[0] == "status")
{
    await DatabaseStatusSnapshotCheck.ExportAsync(args[1], args[2], args[3]);
    Console.WriteLine("Database/index status read offline; input SHA-256 unchanged.");
    return;
}
if (args.Length == 3 && args[0] == "verify-interaction-names")
{
    await InteractionNameVerification.ExportAsync(args[1], args[2]);
    Console.WriteLine("Read-only interaction-name verification passed; snapshot SHA-256 unchanged.");
    return;
}
if (args.Length == 2 && args[0] == "schema")
{
    await SqliteSchemaBootstrap.CreateNewAsync(args[1]);
    Console.WriteLine("New empty application schema created. No clinical datasets imported; normal desktop startup is unchanged.");
    return;
}
if (args.Length == 3 && args[0] == "audit")
{
    await SnapshotDatasetAudit.ExportAsync(args[1], args[2]);
    Console.WriteLine("Read-only dataset audit and provenance manifest created. Snapshot SHA-256 unchanged.");
    return;
}
if (args.Length != 2) throw new ArgumentException("Usage: snapshot <absolute-source> <new-absolute-destination> OR snapshot audit <absolute-copy> <new-manifest.json> OR snapshot schema <new-absolute-database>");
SnapshotExport.Create(args[0], args[1]);
Console.WriteLine("Snapshot created and integrity verified. Source opened read-only.");
