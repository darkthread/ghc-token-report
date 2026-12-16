using Microsoft.Data.Sqlite;
using System.Text.Json;

internal static class UsageReport
{
    static UsageReport() => SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_winsqlite3());
    internal static readonly string Home = Environment.GetEnvironmentVariable("COPILOT_HOME") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".copilot");
    internal static readonly string Output = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CopilotTokenReport", "cache-data.json");
    static readonly TimeSpan CacheLifetime = TimeSpan.FromMinutes(30);
    static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    sealed record CachedReport
    {
        public required DateTimeOffset GeneratedAt { get; init; }
        public required string Source { get; init; }
        public required List<Dictionary<string, object?>> Rows { get; init; }
    }
    const string Query = """
        SELECT s.id AS session_id, s.repository, s.cwd, s.summary AS task_summary,
               substr(u.created_at,1,10) AS date, coalesce(nullif(u.model,''),'(unknown)') AS model,
               coalesce(nullif(u.reasoning_effort,''),'n/a') AS reasoning_effort,
               count(*) AS calls, coalesce(sum(u.input_tokens),0) AS input_tokens,
               coalesce(sum(u.output_tokens),0) AS output_tokens, coalesce(sum(u.cache_read_tokens),0) AS cache_read_tokens,
               coalesce(sum(u.cache_write_tokens),0) AS cache_write_tokens, coalesce(sum(u.reasoning_tokens),0) AS reasoning_tokens,
               coalesce(sum(u.total_nano_aiu),0) AS total_nano_aiu, count(u.total_nano_aiu) AS cost_data_calls
        FROM assistant_usage_events u JOIN sessions s ON u.session_id=s.id
        GROUP BY s.id, substr(u.created_at,1,10), u.model, u.reasoning_effort ORDER BY date DESC
        """;

    internal static async Task<object> ScanAsync(CancellationToken token, bool forceRefresh = false)
    {
        var db = Path.GetFullPath(Path.Combine(Home, "session-store.db"));
        if (!File.Exists(db)) throw new FileNotFoundException($"No Copilot usage database at {db}. Use GitHub Copilot CLI once, then select Refresh.");
        if (!forceRefresh)
        {
            try
            {
                await using var stream = File.OpenRead(Output);
                var cached = await JsonSerializer.DeserializeAsync<CachedReport>(stream, JsonOptions, token);
                var now = DateTimeOffset.UtcNow;
                if (cached is not null && cached.Rows is not null && cached.Rows.All(row => row is not null)
                    && string.Equals(cached.Source, db, StringComparison.OrdinalIgnoreCase)
                    && cached.GeneratedAt <= now && now < cached.GeneratedAt + CacheLifetime)
                    return Result(cached);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (JsonException) { }
        }
        var rows = await Task.Run(() => Read(db, token), token);
        var report = new CachedReport { GeneratedAt = DateTimeOffset.UtcNow, Source = db, Rows = rows };
        Directory.CreateDirectory(Path.GetDirectoryName(Output)!);
        var temporary = Output + "." + Guid.NewGuid() + ".tmp";
        try
        {
            await using (var stream = File.Create(temporary))
                await JsonSerializer.SerializeAsync(stream, report, JsonOptions, token);
            File.Move(temporary, Output, true);
        }
        finally { File.Delete(temporary); }
        return Result(report);
    }

    static object Result(CachedReport report) => new
    {
        generatedAt = report.GeneratedAt,
        expiresAt = report.GeneratedAt + CacheLifetime,
        rows = report.Rows,
        output = Output
    };

    static List<Dictionary<string, object?>> Read(string path, CancellationToken token)
    {
        using var database = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        database.Open();
        using var transaction = database.BeginTransaction(deferred: true);
        using var command = database.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = Query;
        using var reader = command.ExecuteReader();
        var rows = new List<Dictionary<string, object?>>();
        while (reader.Read())
        {
            token.ThrowIfCancellationRequested();
            var row = Enumerable.Range(0, reader.FieldCount).ToDictionary(reader.GetName, ordinal => reader.IsDBNull(ordinal) ? null : reader.GetValue(ordinal));
            var repository = row["repository"] as string;
            var folder = Path.GetFileName((row["cwd"] as string)?.TrimEnd('/', '\\'));
            row["project"] = !string.IsNullOrEmpty(repository) ? repository : !string.IsNullOrEmpty(folder) ? folder : "(unknown)";
            row.Remove("repository"); row.Remove("cwd");
            row["user"] = Environment.UserName;
            row["total_tokens"] = checked((long)row["input_tokens"]! + (long)row["output_tokens"]!);
            var model = ((string)row["model"]!).Trim().ToLowerInvariant();
            row["provider"] = model.StartsWith("claude") ? "Anthropic" : model.StartsWith("gemini") ? "Google" : model.StartsWith("grok") ? "xAI" : new[] { "gpt", "o1", "o3", "o4" }.Any(prefix => model.StartsWith(prefix, StringComparison.Ordinal)) ? "OpenAI" : "Other / Unknown";
            rows.Add(row);
        }
        return rows;
    }
}