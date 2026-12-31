using System.Net.Http;
using System.IO;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MedCompare.Application.Models.Rag;
using MedCompare.Application.Services.Contracts.Rag;
using MedCompare.Application.Services.Implementations.Rag;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;

namespace MedCompare.Infrastructure.SQLite.Rag;

// The clinical database remains authoritative. The separate index stores only reusable vectors.
public sealed partial class OllamaHybridRagRetriever : IRagRetriever, IEmbeddingIndexService, IDisposable
{
    public sealed record Coverage(string Model, int SourceCount, int UniqueTexts, int IndexedSources, int IndexedUniqueTexts, IReadOnlyDictionary<string, int> MissingBySection);

    public async Task<Coverage> GetCoverageAsync(CancellationToken cancellationToken = default)
    {
        var modelKey = await ModelKeyAsync(cancellationToken);
        var sources = await ReadSourcesAsync(new RagRetrievalOptions { IncludeNeedsReview = true }, cancellationToken);
        var existing = File.Exists(_indexPath) ? await ReadHashesAsync(modelKey, cancellationToken) : [];
        var hashed = sources.Select(s => (Source: s, Hash: Hash(s))).ToList();
        return new(_model, sources.Count, hashed.Select(s => s.Hash).Distinct().Count(),
            hashed.Count(s => existing.Contains(s.Hash)), hashed.Where(s => existing.Contains(s.Hash)).Select(s => s.Hash).Distinct().Count(),
            hashed.Where(s => !existing.Contains(s.Hash)).GroupBy(s => s.Source.SectionNumber ?? "unknown").ToDictionary(g => g.Key, g => g.Count()));
    }
    private readonly SqliteConnectionFactory _factory;
    private readonly IRagRetriever _fts;
    private readonly HttpClient _client;
    private readonly string _model;
    private readonly Uri _endpoint;
    private readonly string _indexPath;
    private readonly bool _enabled;
    private readonly SemaphoreSlim _buildGate = new(1, 1);
    public string SearchStatus { get; private set; } = MedCompare.Localization.DiagnosticText.Get("FTS; indeks embeddingów nie został jeszcze sprawdzony.");

    public async Task<string> DiagnoseAsync(CancellationToken cancellationToken = default)
    {
        return await DiagnoseOfflineAsync(cancellationToken);
    }

    public OllamaHybridRagRetriever(SqliteConnectionFactory factory, IConfiguration configuration, HttpClient? client = null)
    {
        _factory = factory;
        _fts = new SqliteFtsRagRetriever(factory);
        _client = client ?? new HttpClient { Timeout = TimeSpan.FromSeconds(120) };
        _model = configuration["Rag:Embeddings:Model"] ?? "embeddinggemma";
        _enabled = !bool.TryParse(configuration["Rag:Embeddings:Enabled"], out var enabled) || enabled;
        _endpoint = new Uri(configuration["Rag:Embeddings:Endpoint"] ?? "http://127.0.0.1:11434/");
        if (_endpoint.Scheme is not ("http" or "https")) throw new ArgumentException(MedCompare.Localization.DiagnosticText.Get("Invalid embedding endpoint."));
        _indexPath = configuration["Rag:Embeddings:IndexPath"] ?? Path.Combine(
            MedCompare.Application.Models.LocalDataPaths.Root, "search", "embeddings.db");
        if (Path.GetFullPath(_indexPath).Equals(Path.GetFullPath(factory.DatabasePath), StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException(MedCompare.Localization.DiagnosticText.Get("Embedding index must be separate from the clinical database."));
    }

    public async Task<IReadOnlyList<KnowledgeChunkResult>> RetrieveAsync(string query, RagRetrievalOptions options, CancellationToken cancellationToken = default)
    {
        var lexical = FilterEvidence(await _fts.RetrieveAsync(query, options, cancellationToken), options.RequiredInteractionSubstances);
        if (!_enabled || !File.Exists(_indexPath) || string.IsNullOrWhiteSpace(query))
        {
            SearchStatus = MedCompare.Localization.DiagnosticText.Get("FTS: brak indeksu embeddingów lub tryb wektorowy wyłączony.");
            return lexical;
        }
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(25));
            var token = timeout.Token;
            var modelKey = await ModelKeyAsync(token);
            var semanticOptions = new RagRetrievalOptions
            {
                ProductName = options.ProductName,
                SectionNumber = options.SectionNumber ?? QueryIntentClassifier.PreferredSections(QueryIntentClassifier.Classify(query)).FirstOrDefault(),
                IncludeNeedsReview = options.IncludeNeedsReview, IncludeReviewed = options.IncludeReviewed, IncludeVerified = options.IncludeVerified
            };
            var candidates = await Task.Run(async () => FilterEvidence(await ReadSourcesAsync(semanticOptions, token), options.RequiredInteractionSubstances), token);
            var hashes = candidates.Select(Hash).Distinct().ToArray();
            var vectors = await Task.Run(() => ReadVectorsAsync(modelKey, token, hashes), token);
            if (vectors.Count == 0) { SearchStatus = MedCompare.Localization.DiagnosticText.Get("FTS: brak wektorów dla aktualnego modelu i filtrów. Zbuduj lub uaktualnij indeks."); return lexical; }
            var queryVector = (await EmbedAsync(["task: search result | query: " + query], token))[0];
            var semantic = await Task.Run(() =>
            {
                return candidates.Select(source => (source, vector: vectors.GetValueOrDefault(Hash(source))))
                    .Where(item => item.vector is not null)
                    .Select(item => (item.source, score: Cosine(queryVector, item.vector!)))
                    .Where(item => item.score >= 0.25)
                    .OrderByDescending(item => item.score).ThenBy(item => item.source.Id)
                    .Take(Math.Clamp(options.Limit * 3, 10, 50)).Select(item => item.source).ToList();
            }, token);
            SearchStatus = MedCompare.Localization.DiagnosticText.Get("Hybrydowe FTS + {0}: FTS {1}, wektorowe {2}; aktualne filtry i statusy zachowane.", _model, lexical.Count, semantic.Count);
            return Fuse(lexical, semantic, options.Limit);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or SqliteException or IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            SearchStatus = MedCompare.Localization.DiagnosticText.Get("FTS awaryjne: embeddingi niedostępne ({0}). Sprawdź model {1} i indeks.", ex.GetType().Name, _model);
            return lexical;
        }
    }

    public async Task BuildAsync(string? section, IProgress<EmbeddingIndexProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        await _buildGate.WaitAsync(cancellationToken);
        try
        {
            var modelKey = await ModelKeyAsync(cancellationToken);
            var sources = await ReadSourcesAsync(new RagRetrievalOptions { SectionNumber = section, IncludeNeedsReview = true }, cancellationToken);
            var distinct = sources.DistinctBy(Hash).ToList();
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_indexPath))!);
            await using var index = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = _indexPath, Pooling = false }.ToString());
            await index.OpenAsync(cancellationToken);
            await using (var setup = index.CreateCommand())
            {
                setup.CommandText = "CREATE TABLE IF NOT EXISTS vectors(corpus TEXT NOT NULL, model TEXT NOT NULL, hash TEXT NOT NULL, vector TEXT NOT NULL, PRIMARY KEY(corpus,model,hash));";
                await setup.ExecuteNonQueryAsync(cancellationToken);
            }
            var existing = await ReadHashesAsync(modelKey, cancellationToken);
            var pending = distinct.Where(s => !existing.Contains(Hash(s))).ToList();
            var completed = distinct.Count - pending.Count;
            progress?.Report(new(completed, distinct.Count, MedCompare.Localization.DiagnosticText.Get("Indeks: {0}/{1} unikalnych fragmentów (źródeł: {2}).", completed, distinct.Count, sources.Count)));
            foreach (var batch in pending.Chunk(32))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var embeddings = await EmbedAsync(batch.Select(Text).ToArray(), cancellationToken);
                using var transaction = index.BeginTransaction();
                for (var i = 0; i < batch.Length; i++)
                {
                    await using var insert = index.CreateCommand();
                    insert.Transaction = transaction;
                    insert.CommandText = "INSERT OR REPLACE INTO vectors(corpus,model,hash,vector) VALUES($corpus,$model,$hash,$vector)";
                    insert.Parameters.AddWithValue("$corpus", Corpus);
                    insert.Parameters.AddWithValue("$model", modelKey);
                    insert.Parameters.AddWithValue("$hash", Hash(batch[i]));
                    insert.Parameters.AddWithValue("$vector", JsonSerializer.Serialize(embeddings[i]));
                    await insert.ExecuteNonQueryAsync(cancellationToken);
                }
                transaction.Commit();
                completed += batch.Length;
                progress?.Report(new(completed, distinct.Count, MedCompare.Localization.DiagnosticText.Get("Indeks: {0}/{1} unikalnych fragmentów.", completed, distinct.Count)));
            }
            SearchStatus = MedCompare.Localization.DiagnosticText.Get("Indeks {0} gotowy: {1} unikalnych fragmentów, {2} źródeł; sekcja {3}.", _model, distinct.Count, sources.Count, section ?? MedCompare.Localization.DiagnosticText.Get("wszystkie"));
            progress?.Report(new(completed, distinct.Count, SearchStatus));
        }
        finally { _buildGate.Release(); }
    }

    private static IReadOnlyList<KnowledgeChunkResult> FilterEvidence(IReadOnlyList<KnowledgeChunkResult> sources, IReadOnlyList<string> substances)
    {
        if (substances.Count == 0) return sources;
        foreach (var source in sources) source.RequiredInteractionSubstances = substances;
        var eligible = RagEvidenceCatalog.Build(sources).Select(e => e.SourceId).ToHashSet();
        return sources.Where(s => eligible.Contains(s.Id)).ToList();
    }

    private string Corpus => Path.GetFullPath(_factory.DatabasePath).ToUpperInvariant();
    private static string Content(KnowledgeChunkResult s) => $"title: {s.ProductName} | substance: {s.ActiveSubstance} | section: {s.SectionNumber} | text: {s.ChunkText}";
    private static string Text(KnowledgeChunkResult s) { var text = Content(s); return text.Length <= 2800 ? text : text[..2800]; }
    private static string Hash(KnowledgeChunkResult s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("v1|" + Content(s))));

    private async Task<string> ModelKeyAsync(CancellationToken token)
    {
        var tags = await _client.GetFromJsonAsync<Tags>(new Uri(_endpoint, "api/tags"), token);
        var model = tags?.Models?.FirstOrDefault(m => m.Name == _model || m.Name == _model + ":latest");
        if (model is null || string.IsNullOrEmpty(model.Digest)) throw new InvalidDataException(MedCompare.Localization.DiagnosticText.Get("Missing embedding model {0}; run ollama pull {1}.", _model, _model));
        return _endpoint + "|" + model.Digest + "|v1";
    }

    private async Task<float[][]> EmbedAsync(string[] input, CancellationToken token)
    {
        using var response = await _client.PostAsJsonAsync(new Uri(_endpoint, "api/embed"), new { model = _model, input, truncate = false, keep_alive = "5m" }, token);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<EmbeddingResponse>(cancellationToken: token);
        if (result?.Embeddings is not { Length: > 0 } vectors || vectors.Length != input.Length
            || vectors.Any(v => v.Length == 0 || v.Length != vectors[0].Length || v.Any(x => !float.IsFinite(x)) || v.All(x => x == 0)))
            throw new InvalidDataException(MedCompare.Localization.DiagnosticText.Get("Invalid embedding dimensions/values."));
        return vectors;
    }

    private async Task<HashSet<string>> ReadHashesAsync(string modelKey, CancellationToken token)
    {
        var result = new HashSet<string>();
        await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = _indexPath, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        await connection.OpenAsync(token);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT hash FROM vectors WHERE corpus=$corpus AND model=$model";
        command.Parameters.AddWithValue("$corpus", Corpus); command.Parameters.AddWithValue("$model", modelKey);
        await using var reader = await command.ExecuteReaderAsync(token);
        while (await reader.ReadAsync(token)) result.Add(reader.GetString(0));
        return result;
    }

    private async Task<Dictionary<string, float[]>> ReadVectorsAsync(string modelKey, CancellationToken token, IReadOnlyList<string> hashes)
    {
        var result = new Dictionary<string, float[]>();
        if (!File.Exists(_indexPath)) return result;
        await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = _indexPath, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        await connection.OpenAsync(token);
        foreach (var batch in hashes.Chunk(400))
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT hash, vector FROM vectors WHERE corpus=$corpus AND model=$model AND hash IN ("
                + string.Join(",", batch.Select((_, i) => "$h" + i)) + ")";
            command.Parameters.AddWithValue("$corpus", Corpus); command.Parameters.AddWithValue("$model", modelKey);
            for (var i = 0; i < batch.Length; i++) command.Parameters.AddWithValue("$h" + i, batch[i]);
            await using var reader = await command.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token)) result[reader.GetString(0)] = JsonSerializer.Deserialize<float[]>(reader.GetString(1)) ?? [];
        }
        return result;
    }

    private async Task<List<KnowledgeChunkResult>> ReadSourcesAsync(RagRetrievalOptions options, CancellationToken token)
    {
        await using var connection = _factory.CreateConnection();
        await connection.OpenAsync(token);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT k.* FROM knowledge_chunks k WHERE " +
            "((k.review_status='reviewed' AND $reviewed=1) OR (k.review_status='verified' AND $verified=1) OR (k.review_status='needs_review' AND $needs=1)) " +
            "AND ($section='' OR k.section_number=$section) AND ($product='' OR INSTR(LOWER(k.product_name),LOWER($product))>0) ORDER BY k.id";
        command.Parameters.AddWithValue("$reviewed", options.IncludeReviewed); command.Parameters.AddWithValue("$verified", options.IncludeVerified);
        command.Parameters.AddWithValue("$needs", options.IncludeNeedsReview); command.Parameters.AddWithValue("$section", options.SectionNumber?.Trim() ?? "");
        command.Parameters.AddWithValue("$product", options.ProductName?.Trim() ?? "");
        var result = new List<KnowledgeChunkResult>();
        await using var reader = await command.ExecuteReaderAsync(token);
        while (await reader.ReadAsync(token)) result.Add(SqliteFtsRagRetriever.Map(reader));
        return result;
    }

    public static double Cosine(float[] a, float[] b)
    {
        if (a.Length == 0 || a.Length != b.Length) return -1;
        double dot = 0, aa = 0, bb = 0;
        for (var i = 0; i < a.Length; i++) { if (!float.IsFinite(a[i]) || !float.IsFinite(b[i])) return -1; dot += (double)a[i] * b[i]; aa += (double)a[i] * a[i]; bb += (double)b[i] * b[i]; }
        return aa == 0 || bb == 0 ? -1 : dot / Math.Sqrt(aa * bb);
    }

    public static IReadOnlyList<KnowledgeChunkResult> Fuse(IReadOnlyList<KnowledgeChunkResult> lexical, IReadOnlyList<KnowledgeChunkResult> semantic, int limit)
    {
        var ranks = new Dictionary<long, (KnowledgeChunkResult Source, double Score)>();
        foreach (var list in new[] { lexical, semantic })
            foreach (var (source, rank) in list.DistinctBy(s => s.Id).Select((s, i) => (s, i)))
            { var previous = ranks.GetValueOrDefault(source.Id); ranks[source.Id] = (source, previous.Score + 1.0 / (60 + rank + 1)); }
        return ranks.Values.OrderByDescending(r => r.Score).ThenBy(r => r.Source.Id).Take(Math.Clamp(limit, 1, 50)).Select(r => r.Source).ToArray();
    }

    public void Dispose() { _client.Dispose(); _buildGate.Dispose(); }
    private sealed class Tags { public List<Model>? Models { get; set; } }
    private sealed class Model { public string Name { get; set; } = ""; public string Digest { get; set; } = ""; }
    private sealed class EmbeddingResponse { public float[][]? Embeddings { get; set; } }
}
