using DrugCompare.Infrastructure.SQLite;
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
