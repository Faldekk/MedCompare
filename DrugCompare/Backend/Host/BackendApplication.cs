using DrugCompare.Infrastructure.SQLite;
using DrugCompare.Infrastructure.SQLite.Rag;

namespace ClinicDaddy.Backend.Host;

public static class BackendApplication
{
    public static WebApplication Create(string[] args, Action<WebApplicationBuilder>? configure = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        configure?.Invoke(builder);
        var path = builder.Configuration["Snapshot:Path"];
        var factory = string.IsNullOrWhiteSpace(path) ? null : SqliteConnectionFactory.ForReadOnlySnapshot(path, builder.Configuration["Snapshot:ActiveDatabasePath"]);
        var app = builder.Build();
        app.UseExceptionHandler(handler => handler.Run(async context => { context.Response.StatusCode = 503; await context.Response.WriteAsJsonAsync(new { error = "Snapshot data unavailable." }); }));
        app.MapGet("/healthz", () => Results.Ok(new { status = "ok", databaseAccess = factory is null ? "disabled" : "snapshot-read-only" }));
        app.MapGet("/readyz", async () =>
        {
            if (factory is null) return Results.StatusCode(503);
            await using var connection = factory.CreateConnection(); await connection.OpenAsync();
            await using var command = connection.CreateCommand(); command.CommandText = "SELECT COUNT(*) FROM polish_drug_registry_items";
            await command.ExecuteScalarAsync();
            return Results.Ok(new { snapshot = "read-only-ready" });
        });
        app.MapGet("/api/capabilities", () => Results.Ok(new
        {
            databaseAccess = factory is not null, clinicalApiEnabled = false,
            message = "Read-only registry and medication suggestions. Desktop retains active database write ownership."
        }));
        app.MapGet("/api/registry", async (string? q, int? limit) =>
        {
            if (factory is null) return Results.StatusCode(503);
            if (string.IsNullOrWhiteSpace(q) || q.Length is < 2 or > 120 || limit is < 1 or > 100) return Results.BadRequest();
            return Results.Ok(await new SqlitePolishDrugRegistryRepository(factory).SearchAsync(q, limit ?? 20));
        });
        app.MapGet("/api/medications/suggestions", async (string? q, CancellationToken token) =>
        {
            if (factory is null) return Results.StatusCode(503);
            if (string.IsNullOrWhiteSpace(q) || q.Length is < 2 or > 120) return Results.BadRequest();
            return Results.Ok(await new SqliteMedicationSuggestionService(factory).SearchAsync(q, token));
        });
        return app;
    }
}
