using System.Text.Json;
using Microsoft.Data.Sqlite;
using Sensei.Mobile.Core.Contracts;

namespace Sensei.Mobile.Core;

public sealed record LocalDraft(Guid Owner, Guid Session, Guid Item, Answer? Answer, string Note, bool ServerSaved);
public sealed record PendingRequest(Guid Id, Guid Owner, Guid Session, string Path, string Method, string Json, string? Version, string State = "pending", string? DraftJson = null);

/// <summary>Device recovery journal, not an offline learning engine. Never stores credentials.</summary>
public sealed class LocalWorkStore
{
    private readonly string connectionString;
    public LocalWorkStore(string path)
    {
        connectionString = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString();
        using var db = Open();
        using var version = db.CreateCommand(); version.CommandText = "PRAGMA user_version";
        if (Convert.ToInt32(version.ExecuteScalar()) > 1) throw new InvalidDataException("This device database requires a newer version of Sensei++.");
        using var command = db.CreateCommand();
        command.CommandText = """
            PRAGMA journal_mode=WAL;
            CREATE TABLE IF NOT EXISTS drafts(owner TEXT NOT NULL, session TEXT NOT NULL, item TEXT NOT NULL, json TEXT NOT NULL,
                PRIMARY KEY(owner, session, item));
            CREATE TABLE IF NOT EXISTS requests(id TEXT NOT NULL, owner TEXT NOT NULL, session TEXT NOT NULL, json TEXT NOT NULL,
                PRIMARY KEY(owner, id), UNIQUE(owner, session));
            PRAGMA user_version=1;
            """;
        command.ExecuteNonQuery();
    }
    private SqliteConnection Open() { var db = new SqliteConnection(connectionString); db.Open(); return db; }
    private static string Json<T>(T value) => JsonSerializer.Serialize(value, MobileJson.Options);
    private static void Draft(SqliteConnection db, SqliteTransaction? tx, LocalDraft draft)
    {
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = "INSERT INTO drafts VALUES($o,$s,$i,$j) ON CONFLICT(owner,session,item) DO UPDATE SET json=$j";
        command.Parameters.AddWithValue("$o", draft.Owner.ToString()); command.Parameters.AddWithValue("$s", draft.Session.ToString());
        command.Parameters.AddWithValue("$i", draft.Item.ToString()); command.Parameters.AddWithValue("$j", Json(draft)); command.ExecuteNonQuery();
    }
    public void Save(LocalDraft draft) { using var db = Open(); Draft(db, null, draft); }
    public LocalDraft? Read(Guid owner, Guid session, Guid item)
    {
        using var db = Open(); using var c = db.CreateCommand();
        c.CommandText = "SELECT json FROM drafts WHERE owner=$o AND session=$s AND item=$i";
        c.Parameters.AddWithValue("$o", owner.ToString()); c.Parameters.AddWithValue("$s", session.ToString()); c.Parameters.AddWithValue("$i", item.ToString());
        return c.ExecuteScalar() is string json ? JsonSerializer.Deserialize<LocalDraft>(json, MobileJson.Options) : null;
    }
    public PendingRequest[] Pending(Guid owner)
    {
        using var db = Open(); using var c = db.CreateCommand();
        c.CommandText = "SELECT json FROM requests WHERE owner=$o ORDER BY rowid"; c.Parameters.AddWithValue("$o", owner.ToString());
        using var reader = c.ExecuteReader(); var result = new List<PendingRequest>();
        while (reader.Read()) result.Add(JsonSerializer.Deserialize<PendingRequest>(reader.GetString(0), MobileJson.Options)!);
        return result.ToArray();
    }
    public int Unsaved(Guid owner)
    {
        using var db = Open(); using var c = db.CreateCommand(); c.CommandText = "SELECT json FROM drafts WHERE owner=$o"; c.Parameters.AddWithValue("$o", owner.ToString());
        using var reader = c.ExecuteReader(); var count = 0;
        while (reader.Read()) if (!JsonSerializer.Deserialize<LocalDraft>(reader.GetString(0), MobileJson.Options)!.ServerSaved) count++;
        return count;
    }
    public PendingRequest Begin(PendingRequest request, LocalDraft? draft = null)
    {
        using var db = Open(); using var tx = db.BeginTransaction();
        var durable = request with { DraftJson = draft is null ? null : Json(draft) };
        using var c = db.CreateCommand(); c.Transaction = tx;
        c.CommandText = "INSERT INTO requests VALUES($id,$o,$s,$j)";
        c.Parameters.AddWithValue("$id", durable.Id.ToString()); c.Parameters.AddWithValue("$o", durable.Owner.ToString());
        c.Parameters.AddWithValue("$s", durable.Session.ToString()); c.Parameters.AddWithValue("$j", Json(durable));
        try { c.ExecuteNonQuery(); }
        catch (SqliteException e) when (e.SqliteErrorCode == 19) { throw new InvalidOperationException("Resolve or retry the pending request for this session first."); }
        if (draft is not null) Draft(db, tx, draft);
        tx.Commit(); return durable;
    }
    public void Conflict(PendingRequest request)
    {
        using var db = Open(); using var c = db.CreateCommand();
        c.CommandText = "UPDATE requests SET json=$j WHERE owner=$o AND id=$id";
        c.Parameters.AddWithValue("$j", Json(request with { State = "conflict" })); c.Parameters.AddWithValue("$o", request.Owner.ToString());
        c.Parameters.AddWithValue("$id", request.Id.ToString()); c.ExecuteNonQuery();
    }
    public void Complete(PendingRequest request)
    {
        using var db = Open(); using var tx = db.BeginTransaction();
        if (request.DraftJson is not null)
        {
            var draft = JsonSerializer.Deserialize<LocalDraft>(request.DraftJson, MobileJson.Options)!;
            using var update = db.CreateCommand(); update.Transaction = tx;
            // A user edit made during a request stays unsaved; an old response cannot acknowledge it.
            update.CommandText = "UPDATE drafts SET json=$saved WHERE owner=$o AND session=$s AND item=$i AND json=$original";
            update.Parameters.AddWithValue("$saved", Json(draft with { ServerSaved = true }));
            update.Parameters.AddWithValue("$original", request.DraftJson); update.Parameters.AddWithValue("$o", request.Owner.ToString());
            update.Parameters.AddWithValue("$s", request.Session.ToString()); update.Parameters.AddWithValue("$i", draft.Item.ToString()); update.ExecuteNonQuery();
        }
        using var c = db.CreateCommand(); c.Transaction = tx;
        c.CommandText = "DELETE FROM requests WHERE owner=$o AND id=$id";
        c.Parameters.AddWithValue("$o", request.Owner.ToString()); c.Parameters.AddWithValue("$id", request.Id.ToString()); c.ExecuteNonQuery(); tx.Commit();
    }
    public void ResolveConflict(PendingRequest request)
    {
        if (request.State != "conflict") throw new InvalidOperationException("An uncertain request must be retried with its original operation ID.");
        Complete(request with { DraftJson = null });
    }
}

public sealed class DurableLearning(LearningApi api, LocalWorkStore store)
{
    public async Task<MutationResource> Execute(Guid session, string suffix, string? version, object command, LocalDraft? draft = null, string method = "POST", CancellationToken ct = default)
    {
        var json = JsonSerializer.SerializeToElement(command, MobileJson.Options);
        var id = json.GetProperty("operationId").GetGuid();
        var request = store.Begin(new(id, api.Owner, session, "learning/sessions" + suffix, method, json.GetRawText(), version), draft);
        return await Retry(request, ct);
    }
    public async Task RecordMaterialView(Guid material, CancellationToken ct = default)
    {
        var pending = store.Pending(api.Owner).FirstOrDefault(x => x.Session == material && x.Path == "learning/material-views");
        if (pending is null)
        {
            var id = Guid.NewGuid();
            var json = JsonSerializer.Serialize(new MaterialViewRequest { OperationId = id, MaterialVersionId = material }, MobileJson.Options);
            pending = store.Begin(new(id, api.Owner, material, "learning/material-views", "POST", json, null));
        }
        await RetryMaterialView(pending, ct);
    }
    public async Task RetryMaterialView(PendingRequest request, CancellationToken ct = default)
    {
        if (api.Owner != request.Owner) throw new AccountChangedException();
        await api.Send<ActivityReceipt>(request.Owner, request.Path, HttpMethod.Post, request.Json, ct: ct);
        store.Complete(request);
    }
    public async Task<MutationResource> Retry(PendingRequest request, CancellationToken ct = default)
    {
        if (api.Owner != request.Owner) throw new AccountChangedException();
        if (request.State == "conflict") throw new InvalidOperationException("Reload the server version and review your preserved local draft before continuing.");
        try
        {
            var result = await api.Send<MutationResource>(request.Owner, request.Path, new HttpMethod(request.Method), request.Json, request.Version, ct);
            store.Complete(request); return result;
        }
        catch (ApiException e) when (e.IsConflict)
        { store.Conflict(request); throw; }
        catch (ApiException e) when ((int)e.Status is >= 400 and < 500 && (int)e.Status is not (408 or 429))
        { store.Conflict(request); throw; }
    }
}
