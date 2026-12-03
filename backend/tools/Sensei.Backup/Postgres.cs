using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Npgsql;
using Sensei.Host.Persistence;

namespace Sensei.Backup;

public sealed class Postgres(BackupSettings settings)
{
    public string ConnectionString { get; } = Connection(settings);
    public string Container { get; private set; } = "";

    private static string Connection(BackupSettings settings)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        if (File.Exists(settings.EnvFile))
        {
            var number = 0;
            foreach (var line in File.ReadLines(settings.EnvFile))
            {
                number++;
                var text = line.Trim();
                if (text.Length == 0 || text.StartsWith('#')) continue;
                var match = System.Text.RegularExpressions.Regex.Match(text, "^([A-Za-z_][A-Za-z0-9_]*)\\s*=(.*)$");
                if (!match.Success) throw new BackupException("env_invalid");
                var value = match.Groups[2].Value.Trim();
                if (value.Length >= 2 && ((value[0] == '\'' && value[^1] == '\'') || (value[0] == '"' && value[^1] == '"'))) value = value[1..^1];
                values[match.Groups[1].Value] = value;
            }
        }
        string Get(string key, string fallback) => Environment.GetEnvironmentVariable(key) ?? values.GetValueOrDefault(key) ?? fallback;
        var explicitConnection = Get(settings.ConnectionEnvironment, "");
        if (explicitConnection.Length > 0) return new NpgsqlConnectionStringBuilder(explicitConnection) { Pooling = false, IncludeErrorDetail = false }.ConnectionString;
        return new NpgsqlConnectionStringBuilder { Host = "localhost", Port = int.Parse(Get("SENSEI_POSTGRES_PORT", "5432"), CultureInfo.InvariantCulture),
            Database = Get("SENSEI_POSTGRES_DB", "sensei"), Username = Get("SENSEI_POSTGRES_USER", "sensei"),
            Password = Get("SENSEI_POSTGRES_PASSWORD", "sensei_local_dev"), Pooling = false, IncludeErrorDetail = false }.ConnectionString;
    }

    public async Task Check(CancellationToken ct)
    {
        await Processes.Run(new("docker", ["info", "--format", "{{.ServerVersion}}"], "docker_unavailable"), null, ct);
        Container = settings.Container ?? Encoding.UTF8.GetString(await Processes.Run(new("docker",
            ["compose", "--project-directory", settings.RepositoryRoot, "--env-file", settings.EnvFile, "-f", Path.Combine(settings.RepositoryRoot, "compose.yaml"), "ps", "-q", "postgres"], "postgres_unavailable"), null, ct)).Trim();
        if (!System.Text.RegularExpressions.Regex.IsMatch(Container, "^[a-zA-Z0-9][a-zA-Z0-9_.-]{0,127}$")) throw new BackupException("postgres_unavailable");
        // PostgreSQL handles --version only as the first argument, before connection options.
        var version = Encoding.UTF8.GetString(await Processes.Run(new("docker", ["exec", Container, "pg_dump", "--version"], "postgres_tools_unavailable"), null, ct));
        if (!System.Text.RegularExpressions.Regex.IsMatch(version, @"\b18\.")) throw new BackupException("postgres_version_unsupported");
        await using var connection = await Open(null, ct);
        if (connection.PostgreSqlVersion.Major != 18) throw new BackupException("postgres_version_unsupported");
        // Ensure the network connection and Docker CLI address the very same cluster.
        var localId = Convert.ToString(await new NpgsqlCommand("SELECT system_identifier::text FROM pg_control_system()", connection).ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
        var dockerId = Encoding.UTF8.GetString(await Processes.Run(Command("psql", "postgres_unavailable", "--dbname", new NpgsqlConnectionStringBuilder(ConnectionString).Database!, "-X", "-A", "-t", "-c", "SELECT system_identifier::text FROM pg_control_system()"), null, ct)).Trim();
        if (localId != dockerId) throw new BackupException("postgres_cluster_mismatch");
    }

    public ProcessSpec Command(string executable, string code, params string[] arguments)
    {
        var source = new NpgsqlConnectionStringBuilder(ConnectionString);
        return new("docker", ["exec", "--interactive", "--env", "PGPASSWORD", Container, executable,
            "--host", "127.0.0.1", "--port", "5432", "--username", source.Username!, .. arguments], code,
            new Dictionary<string, string> { ["PGPASSWORD"] = source.Password ?? "" });
    }

    public ProcessSpec Dump(string snapshot) => Command("pg_dump", "dump_failed", "--dbname", new NpgsqlConnectionStringBuilder(ConnectionString).Database!,
        "--format=custom", "--no-owner", "--no-privileges", "--snapshot=" + snapshot, "--lock-wait-timeout=30s");
    public ProcessSpec Restore(string database) => Command("pg_restore", "restore_failed", "--dbname", database,
        "--no-owner", "--no-privileges", "--exit-on-error", "--single-transaction");
    public string ForDatabase(string database) => new NpgsqlConnectionStringBuilder(ConnectionString) { Database = database }.ConnectionString;
    public async Task<NpgsqlConnection> Open(string? database, CancellationToken ct)
    {
        var connection = new NpgsqlConnection(database is null ? ConnectionString : ForDatabase(database));
        try
        {
            await connection.OpenAsync(ct);
            await new NpgsqlCommand("SET TIME ZONE 'UTC'; SET DateStyle = 'ISO, YMD'; SET IntervalStyle = 'postgres'; SET extra_float_digits = 3", connection).ExecuteNonQueryAsync(ct);
            return connection;
        }
        catch { await connection.DisposeAsync(); throw; }
    }
    public static string Quote(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";

    public static async Task<string[]> Migrations(NpgsqlConnection connection, NpgsqlTransaction? tx, CancellationToken ct)
    {
        var names = new List<string>();
        // The application uses the conventional public EF migration history table.
        await using var command = new NpgsqlCommand("SELECT \"MigrationId\" FROM public.\"__EFMigrationsHistory\" ORDER BY \"MigrationId\"", connection, tx);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) names.Add(reader.GetString(0));
        return names.ToArray();
    }

    public static async Task<TableFingerprint[]> Fingerprints(NpgsqlConnection connection, NpgsqlTransaction? tx, CancellationToken ct)
    {
        var tables = new List<(string Schema, string Name)>();
        await using (var command = new NpgsqlCommand("SELECT n.nspname,c.relname FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace WHERE c.relkind IN ('r','p') AND n.nspname <> 'information_schema' AND left(n.nspname,3) <> 'pg_' AND NOT c.relispartition ORDER BY n.nspname COLLATE \"C\", c.relname COLLATE \"C\"", connection, tx))
        await using (var reader = await command.ExecuteReaderAsync(ct))
            while (await reader.ReadAsync(ct)) tables.Add((reader.GetString(0), reader.GetString(1)));
        var result = new List<TableFingerprint>();
        foreach (var table in tables)
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long count = 0;
            var sql = $"SELECT to_jsonb(t)::text FROM {Quote(table.Schema)}.{Quote(table.Name)} t ORDER BY to_jsonb(t)::text COLLATE \"C\"";
            await using var command = new NpgsqlCommand(sql, connection, tx) { CommandTimeout = 0 };
            await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess, ct);
            while (await reader.ReadAsync(ct))
            {
                hash.AppendData(Encoding.UTF8.GetBytes(reader.GetString(0)));
                hash.AppendData([10]); count++;
            }
            result.Add(new(table.Schema, table.Name, count, Convert.ToHexString(hash.GetHashAndReset())));
        }
        return result.ToArray();
    }

    public async Task CreateDatabase(string database, CancellationToken ct)
    {
        await using var admin = await Open("postgres", ct);
        await using var command = new NpgsqlCommand($"CREATE DATABASE {Quote(database)} TEMPLATE template0", admin);
        try { await command.ExecuteNonQueryAsync(ct); }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.DuplicateDatabase) { throw new BackupException("target_exists"); }
    }
    public async Task DropDatabase(string database, CancellationToken ct)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(database, "^sensei_(restore|verify)_[a-f0-9]{32}$")) throw new BackupException("recovery_target_invalid");
        await using var admin = await Open("postgres", ct);
        await new NpgsqlCommand($"DROP DATABASE {Quote(database)}", admin).ExecuteNonQueryAsync(ct);
    }
}
