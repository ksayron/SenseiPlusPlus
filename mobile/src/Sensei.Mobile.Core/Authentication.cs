using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Sensei.Mobile.Core.Contracts;

namespace Sensei.Mobile.Core;

public static class MobileJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        TypeInfoResolver = MobileJsonContext.Default,
        Converters = { new JsonStringEnumConverter() }
    };
}

public sealed record Credentials(string AccessToken, string RefreshToken, DateTimeOffset ExpiresAt, Guid OwnerId);
public interface ICredentialStore
{
    Task<Credentials?> Read();
    Task Write(Credentials value);
    void Clear();
}
public interface IBrowserAuthentication
{
    Task<Credentials> SignIn(CancellationToken ct);
    Task<Credentials> Refresh(Credentials credentials, CancellationToken ct);
    Task Revoke(Credentials credentials, CancellationToken ct);
}

public sealed class SessionManager(ICredentialStore store, IBrowserAuthentication authentication, HttpClient http)
{
    private readonly SemaphoreSlim gate = new(1);
    public Credentials? Current { get; private set; }
    public AccountSession? Account { get; private set; }
    public bool NeedsSignIn { get; private set; }
    public event Action? Changed;

    public async Task Restore(CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);
        try { Current = await store.Read(); }
        finally { gate.Release(); }
        if (Current is not null) await LoadAccount(ct);
    }

    public async Task SignIn(CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            var candidate = await authentication.SignIn(ct);
            var profile = await ReadProfile(candidate.AccessToken, null, ct);
            candidate = candidate with { OwnerId = profile.Id };
            await store.Write(candidate);
            Current = candidate; Account = profile; NeedsSignIn = false;
        }
        finally { gate.Release(); }
        Changed?.Invoke();
    }

    public async Task<string> AccessToken(Guid expectedOwner, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            var current = Current ?? throw new SignInRequiredException();
            if (current.OwnerId != expectedOwner) throw new AccountChangedException();
            if (NeedsSignIn) throw new SignInRequiredException();
            if (current.ExpiresAt <= DateTimeOffset.UtcNow.AddSeconds(30))
            {
                Credentials refreshed;
                try { refreshed = await authentication.Refresh(current, ct); }
                catch (AuthenticationRejectedException) { NeedsSignIn = true; Changed?.Invoke(); throw new SignInRequiredException(); }
                var profile = await ReadProfile(refreshed.AccessToken, expectedOwner, ct);
                if (profile.Id != expectedOwner) throw new AccountChangedException();
                refreshed = refreshed with { OwnerId = expectedOwner };
                // Publish the rotating refresh token only after its protected write succeeds.
                await store.Write(refreshed);
                Current = refreshed; Account = profile;
            }
            return Current.AccessToken;
        }
        finally { gate.Release(); }
    }

    public async Task LoadAccount(CancellationToken ct)
    {
        var owner = Current?.OwnerId ?? throw new SignInRequiredException();
        var token = await AccessToken(owner, ct);
        Account = await ReadProfile(token, owner, ct);
        Changed?.Invoke();
    }

    private async Task<AccountSession> ReadProfile(string accessToken, Guid? owner, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/v1/auth/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        if (owner is not null) request.Headers.Add("X-Expected-Owner", owner.ToString());
        using var response = await http.SendAsync(request, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized) { NeedsSignIn = true; throw new AuthenticationRejectedException(); }
        response.EnsureSuccessStatusCode();
        var account = await response.Content.ReadFromJsonAsync<AccountSession>(MobileJson.Options, ct) ?? throw new InvalidDataException("Missing account profile.");
        if (owner is not null && account.Id != owner) throw new AccountChangedException();
        return account;
    }

    public void Expired() { NeedsSignIn = true; Changed?.Invoke(); }

    public async Task SignOut(bool revoke, CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);
        try
        {
            if (revoke && Current is { } current) await authentication.Revoke(current, ct);
            store.Clear(); Current = null; Account = null; NeedsSignIn = false;
        }
        finally { gate.Release(); }
        Changed?.Invoke();
    }
}

public sealed class SignInRequiredException() : Exception("Sign in to reconnect. Your local drafts are retained.");
public sealed class AuthenticationRejectedException() : Exception("This connection has expired or was revoked.");
public sealed class AccountChangedException() : Exception("This work belongs to a different account. Sign in with its original account.");
