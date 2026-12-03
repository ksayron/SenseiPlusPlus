using System.Reflection;
using System.Text.Json;
using OpenIddict.Client;
using Sensei.Mobile.Core;

namespace Sensei.Mobile.Services;

public static class ClientSettings
{
    public const string ClientId = "sensei-mobile-android";
    public const string Callback = "com.senseiplusplus.mobile:/oauth/callback";
    public static Uri Origin { get; } = Validate(typeof(ClientSettings).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(x => x.Key == "SenseiServerOrigin").Value!);
    private static Uri Validate(string value)
    {
        var uri = new Uri(value, UriKind.Absolute);
        if (uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0 || uri.AbsolutePath != "/") throw new InvalidOperationException("Configure an origin without a path, credentials, query, or fragment.");
#if DEBUG
        if (uri.Scheme != "https" && !(uri.IsLoopback && uri.Scheme == "http")) throw new InvalidOperationException("Development HTTP is restricted to loopback.");
#else
        if (uri.Scheme != "https") throw new InvalidOperationException("HTTPS is required.");
#endif
        return uri;
    }
}

public sealed class ProtectedCredentialStore : ICredentialStore
{
    private static string Key => "sensei.credentials." + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(ClientSettings.Origin.AbsoluteUri)));
    public async Task<Credentials?> Read()
    {
        try
        {
            var text = await SecureStorage.Default.GetAsync(Key);
            return text is null ? null : JsonSerializer.Deserialize<Credentials>(text, MobileJson.Options);
        }
        catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or JsonException)
        { Clear(); return null; }
    }
    public Task Write(Credentials value) => SecureStorage.Default.SetAsync(Key, JsonSerializer.Serialize(value, MobileJson.Options));
    public void Clear() => SecureStorage.Default.Remove(Key);
}

public sealed class BrowserAuthentication(OpenIddictClientService client, HttpClient http) : IBrowserAuthentication
{
    public async Task<Credentials> SignIn(CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct); timeout.CancelAfter(TimeSpan.FromMinutes(5));
        try
        {
            var challenge = await client.ChallengeInteractivelyAsync(new() { RegistrationId = "sensei", CancellationToken = timeout.Token });
            var result = await client.AuthenticateInteractivelyAsync(new() { Nonce = challenge.Nonce, CancellationToken = timeout.Token });
            return new(result.BackchannelAccessToken ?? throw new AuthenticationRejectedException(), result.RefreshToken ?? throw new AuthenticationRejectedException(), DateTimeOffset.UtcNow.AddMinutes(4), Guid.Empty);
        }
        catch (OpenIddict.Abstractions.OpenIddictExceptions.ProtocolException)
        { throw new InvalidOperationException("Browser sign-in could not complete. Check your connection and start sign-in again."); }
    }
    public async Task<Credentials> Refresh(Credentials credentials, CancellationToken ct)
    {
        try
        {
            var result = await client.AuthenticateWithRefreshTokenAsync(new() { RegistrationId = "sensei", RefreshToken = credentials.RefreshToken, CancellationToken = ct });
            return credentials with { AccessToken = result.AccessToken!, RefreshToken = result.RefreshToken ?? credentials.RefreshToken, ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(4) };
        }
        catch (OpenIddict.Abstractions.OpenIddictExceptions.ProtocolException e) when (e.Error is "invalid_grant" or "invalid_token")
        { throw new AuthenticationRejectedException(); }
    }
    public async Task Revoke(Credentials credentials, CancellationToken ct)
    {
        using var body = new FormUrlEncodedContent(new Dictionary<string, string> { ["client_id"] = ClientSettings.ClientId, ["token"] = credentials.RefreshToken, ["token_type_hint"] = "refresh_token" });
        using var response = await http.PostAsync("connect/revoke", body, ct); response.EnsureSuccessStatusCode();
    }
}
