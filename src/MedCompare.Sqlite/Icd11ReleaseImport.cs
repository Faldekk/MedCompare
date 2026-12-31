using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.Sqlite;
using Microsoft.VisualBasic.FileIO;

namespace MedCompare.Infrastructure.SQLite;

/// <summary>Versioned, language-separated import. Original ICD codes and legacy table are never overwritten.</summary>
public static class Icd11ReleaseImport
{
    private sealed record Term(string Entity,string? Code,string Title,string? Definition,string Kind,string[] Parents,string Raw,bool Prerelease,string Language,string? Chapter=null);
    public static async Task RunAsync(string source,string destination,string polishZip,string englishZip,string report,CancellationToken token=default)
    {
        foreach(var path in new[]{source,destination,polishZip,englishZip,report})MappingSnapshotSafety.RequireIsolatedPath(path);
        if(File.Exists(destination)||File.Exists(report)||Directory.Exists(destination)||Directory.Exists(report)||destination.Equals(report,StringComparison.OrdinalIgnoreCase))throw new ArgumentException("New distinct copy and report required.");
        var sourceHash=MappingSnapshotSafety.Hash(source);var plHash=MappingSnapshotSafety.Hash(polishZip);var enHash=MappingSnapshotSafety.Hash(englishZip);
        var terms=new List<Term>();string? release=null;string? available=null;var languages=new HashSet<string>();
        using(var archive=ZipFile.OpenRead(polishZip))
        {
            var entries=archive.Entries.Where(row=>row.FullName.EndsWith(".xml",StringComparison.OrdinalIgnoreCase)).ToArray();
            if(entries.Length!=1||entries[0].Length>250_000_000)throw new InvalidDataException("One bounded ICD XML required.");
            using var reader=XmlReader.Create(entries[0].Open(),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=250_000_000});
            while(!reader.EOF)
            {
                token.ThrowIfCancellationRequested();
                if(reader.NodeType==XmlNodeType.Element&&reader.Depth==1&&reader.LocalName=="releaseId"){release=reader.ReadElementContentAsString();continue;}
                if(reader.NodeType==XmlNodeType.Element&&reader.Depth==2&&reader.LocalName=="availableLanguages"){available=reader.ReadElementContentAsString();continue;}
                if(reader.NodeType==XmlNodeType.Element&&reader.Depth==3&&reader.LocalName=="element")
                {
                    var element=(XElement)XNode.ReadFrom(reader);
                    foreach(var language in element.Descendants("language"))languages.Add(language.Value);
                    var title=element.Element("title");if(title is null)continue;
                    if(title.Element("language")?.Value!="pl")throw new InvalidDataException("Unexpected title language in PL source.");
                    var uri=element.Element("id")?.Value??throw new InvalidDataException("Missing entity URI.");
                    terms.Add(new(Entity(uri),element.Element("code")?.Value,title.Element("value")?.Value??"",element.Element("definition")?.Element("value")?.Value,
                        element.Element("classKind")?.Value??"",element.Elements("parent").Select(parent=>Entity(parent.Value)).ToArray(),element.ToString(SaveOptions.DisableFormatting),true,"pl"));
                    continue;
                }
                reader.Read();
            }
        }
        if(release!="2026-01"||available!="pl")throw new InvalidDataException("Expected the supplied 2026-01 Polish prerelease.");
        using(var archive=ZipFile.OpenRead(englishZip))
        {
            var entry=archive.GetEntry("SimpleTabulation-ICD-11-MMS-en.txt")??throw new InvalidDataException("WHO EN tabulation missing.");
            if(entry.Length>50_000_000)throw new InvalidDataException("Tabulation too large.");
            using var parser=new TextFieldParser(entry.Open()){TextFieldType=FieldType.Delimited,HasFieldsEnclosedInQuotes=true,TrimWhiteSpace=false};parser.SetDelimiters("\t");
            var headers=parser.ReadFields()??throw new InvalidDataException("Missing header.");
            if(!headers.Any(value=>value.StartsWith("Version:2026 Jan 17",StringComparison.Ordinal)))throw new InvalidDataException("Unexpected EN release version.");
            var columns=headers.Select((name,index)=>(name,index)).ToDictionary(row=>row.name,row=>row.index);
            while(!parser.EndOfData)
            {
                token.ThrowIfCancellationRequested();var cells=parser.ReadFields()!;
                string Value(string key)=>columns.TryGetValue(key,out var index)&&index<cells.Length?cells[index]:throw new InvalidDataException("Missing column "+key);
                var parents=Value("Parent");var rawTitle=Value("Title");
                var displayTitle=System.Text.RegularExpressions.Regex.Replace(rawTitle,@"^(?:- )+","");
                terms.Add(new(Entity(Value("Linearization URI")),Value("Code"),displayTitle,null,Value("ClassKind"),string.IsNullOrWhiteSpace(parents)?[]:[Entity(parents)],
                    JsonSerializer.Serialize(headers.Select((name,index)=>(name,index)).Where(row=>row.index<cells.Length).ToDictionary(row=>row.name,row=>cells[row.index])),false,"en",Value("ChapterNo")));
            }
        }
        if(terms.Any(row=>string.IsNullOrWhiteSpace(row.Title)))throw new InvalidDataException("Empty classification title.");
        if(terms.GroupBy(row=>(row.Language,row.Entity)).Any(group=>group.Count()>1))throw new InvalidDataException("Duplicate language/entity identity; not silently merged.");
        if(MappingSnapshotSafety.Hash(source)!=sourceHash||MappingSnapshotSafety.Hash(polishZip)!=plHash||MappingSnapshotSafety.Hash(englishZip)!=enHash)throw new IOException("Input changed.");
        SnapshotExport.Create(source,destination);
        await using var connection=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=destination,Mode=SqliteOpenMode.ReadWrite,Pooling=false,ForeignKeys=true}.ToString());await connection.OpenAsync(token);
        using var transaction=connection.BeginTransaction();
        await using var schema=connection.CreateCommand();schema.Transaction=transaction;schema.CommandText="""
            CREATE TABLE IF NOT EXISTS icd11_releases(release TEXT NOT NULL,language TEXT NOT NULL,prerelease INTEGER NOT NULL,source_sha256 TEXT NOT NULL,source_label TEXT NOT NULL,imported_at TEXT NOT NULL,PRIMARY KEY(release,language));
            CREATE TABLE IF NOT EXISTS icd11_terms(id INTEGER PRIMARY KEY,release TEXT NOT NULL,language TEXT NOT NULL,entity_id TEXT NOT NULL,code TEXT,title TEXT NOT NULL,definition TEXT,chapter TEXT,parent_code TEXT,parent_ids_json TEXT NOT NULL,class_kind TEXT NOT NULL,original_record TEXT NOT NULL,UNIQUE(release,language,entity_id),FOREIGN KEY(release,language) REFERENCES icd11_releases(release,language));
            CREATE INDEX IF NOT EXISTS idx_icd11_language_code ON icd11_terms(language,release,code);
            """;await schema.ExecuteNonQueryAsync(token);
        foreach(var lang in new[]{"pl","en"})
        {
            await using var command=connection.CreateCommand();command.Transaction=transaction;command.CommandText="INSERT INTO icd11_releases VALUES('2026-01',$language,$prerelease,$sha,$label,$time)";
            command.Parameters.AddWithValue("$language",lang);command.Parameters.AddWithValue("$prerelease",lang=="pl"?1:0);command.Parameters.AddWithValue("$sha",lang=="pl"?plHash:enHash);
            command.Parameters.AddWithValue("$label",lang=="pl"?"User-provided Polish XML prerelease; ICD-11 WHO":"WHO SimpleTabulation-ICD-11-MMS-en; https://icdcdn.who.int/static/releasefiles/2026-01/SimpleTabulation-ICD-11-MMS-en.zip");command.Parameters.AddWithValue("$time",DateTimeOffset.UtcNow.ToString("O"));await command.ExecuteNonQueryAsync(token);
            var index=terms.Where(row=>row.Language==lang).ToDictionary(row=>row.Entity);
            string Chapter(Term term)
            {
                var seen=new HashSet<string>();var current=term;
                while(seen.Add(current.Entity))
                {
                    if(current.Kind.Equals("chapter",StringComparison.OrdinalIgnoreCase))return (current.Code??current.Chapter??"")+" · "+current.Title;
                    var parent=current.Parents.FirstOrDefault();if(parent is null||!index.TryGetValue(parent,out current!))break;
                }
                return term.Chapter??"";
            }
            foreach(var term in index.Values)
            {
                await using var insert=connection.CreateCommand();insert.Transaction=transaction;insert.CommandText="INSERT INTO icd11_terms(release,language,entity_id,code,title,definition,chapter,parent_code,parent_ids_json,class_kind,original_record) VALUES('2026-01',$lang,$entity,$code,$title,$definition,$chapter,$parent,$parents,$kind,$raw)";
                var parent=term.Parents.FirstOrDefault();var parentCode=parent is not null&&index.TryGetValue(parent,out var parentTerm)?parentTerm.Code:null;
                foreach(var (name,value) in new (string,object?)[]{("lang",lang),("entity",term.Entity),("code",term.Code),("title",term.Title),("definition",term.Definition),("chapter",Chapter(term)),("parent",parentCode),("parents",JsonSerializer.Serialize(term.Parents)),("kind",term.Kind),("raw",term.Raw)})insert.Parameters.AddWithValue("$"+name,value??DBNull.Value);
                await insert.ExecuteNonQueryAsync(token);
            }
        }
        transaction.Commit();
        await using var check=connection.CreateCommand();check.CommandText="PRAGMA integrity_check";if(!Equals(await check.ExecuteScalarAsync(token),"ok"))throw new IOException("Integrity failed.");
        check.CommandText="PRAGMA foreign_key_check";await using(var violations=await check.ExecuteReaderAsync(token)){if(await violations.ReadAsync(token))throw new IOException("FK failed.");}
        if(MappingSnapshotSafety.Hash(source)!=sourceHash)throw new IOException("Source backup changed.");
        await using var output=new FileStream(report,FileMode.CreateNew,FileAccess.Write);await JsonSerializer.SerializeAsync(output,new{Schema="icd11-local-import-v1",Release=release,PolishPrerelease=true,DetectedXmlLanguages=languages,OriginalBackupUnchanged=true,OriginalBackupSha256=sourceHash,PolishZipSha256=plHash,EnglishZipSha256=enHash,Counts=terms.GroupBy(row=>row.Language).ToDictionary(group=>group.Key,group=>new{Entities=group.Count(),Coded=group.Count(row=>!string.IsNullOrWhiteSpace(row.Code)),DuplicateCodes=group.Where(row=>!string.IsNullOrWhiteSpace(row.Code)).GroupBy(row=>row.Code).Count(items=>items.Count()>1)}),LegacyIcdTableUnchanged=true},new JsonSerializerOptions{WriteIndented=true},token);
    }
    private static string Entity(string uri)
    {
        const string prefix="http://id.who.int/icd/";if(!uri.StartsWith(prefix,StringComparison.Ordinal))throw new InvalidDataException("Unexpected WHO entity URI.");
        if(uri.EndsWith("/mms",StringComparison.Ordinal))return "root";
        var marker=uri.IndexOf("/mms/",StringComparison.Ordinal);if(marker>=0)return uri[(marker+5)..];
        if(uri.StartsWith(prefix+"entity/",StringComparison.Ordinal))return uri[(prefix.Length+7)..];
        throw new InvalidDataException("Unsupported entity URI.");
    }
}
