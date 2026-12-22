using DrugCompare.Infrastructure.SQLite;
if (args.Length != 2) throw new ArgumentException("Usage: snapshot <absolute-source> <new-absolute-destination>");
SnapshotExport.Create(args[0], args[1]);
Console.WriteLine("Snapshot created and integrity verified. Source opened read-only.");
