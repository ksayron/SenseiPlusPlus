using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Identity.Infrastructure;
using Sensei.Modules.Organizations.Domain;

namespace Sensei.Api.IntegrationTests;

[Collection(PostgreSqlCollection.Name)]
public sealed class WorkAuthenticatorIntegrationTests(PostgreSqlFixture fixture)
{
    private const string Root = "/api/v1/auth/step-up";
    private const string Password = "Test-only-Authenticator-86!";

    private static async Task<string> Seed(SenseiWebApplicationFactory factory, bool work = true)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        var now = DateTimeOffset.UtcNow;
        var email = $"authenticator-{Guid.NewGuid():N}@example.test";
        var company = Organization.Create("Synthetic TOTP fixture", now);
        var profile = work ? UserAccount.CreateWork(company.Id,email,"Test user","en","en","UTC",now)
                           : UserAccount.Create(email,"Test user","en","en","UTC",now);
        if (work) db.Add(company);
        db.Add(profile);
        await db.SaveChangesAsync();
        var identity = scope.ServiceProvider.GetRequiredService<UserManager<LoginAccount>>();
        Assert.True((await identity.CreateAsync(new LoginAccount {Id=profile.Id, Email=email, UserName=email, EmailConfirmed=true},Password)).Succeeded);
        return email;
    }

    private static async Task Csrf(HttpClient client)
    {
        var token = await client.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf");
        client.DefaultRequestHeaders.Remove("X-CSRF-Token");
        client.DefaultRequestHeaders.Add("X-CSRF-Token",token.GetProperty("token").GetString());
    }

    private static async Task<HttpClient> Login(SenseiWebApplicationFactory factory,string email)
    {
        var c = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new("https://localhost"), AllowAutoRedirect=false });
        await Csrf(c);
        (await c.PostAsJsonAsync("/api/v1/auth/login",new {email,password=Password})).EnsureSuccessStatusCode();
        await Csrf(c);
        return c;
    }

    // Independent authenticator: decode the same Base32 setup key a mobile app receives.
    private static string Totp(string key, long counter)
    {
        var bytes = new List<byte>();
        int buffer=0,bits=0;
        foreach (var ch in key)
        {
            var value = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567".IndexOf(ch);
            Assert.InRange(value,0,31);
            buffer = (buffer<<5)|value; bits+=5;
            if (bits>=8){bits-=8;bytes.Add((byte)(buffer>>bits));}
        }
        var msg=new byte[8];
        BinaryPrimitives.WriteInt64BigEndian(msg,counter);
        var mac=HMACSHA1.HashData(bytes.ToArray(),msg);
        var n=BinaryPrimitives.ReadUInt32BigEndian(mac.AsSpan(mac[^1]&15,4))&0x7fffffffu;
        return (n%1000000).ToString("D6",CultureInfo.InvariantCulture);
    }

    [Fact]
    public async Task Enrollment_and_proofs_are_bound_to_the_session_and_used_once()
    {
        await using var factory=new SenseiWebApplicationFactory(fixture.ConnectionString,false);
        var email=await Seed(factory);
        using var first=await Login(factory,email);
        using var second=await Login(factory,email);
        Assert.False((await first.GetFromJsonAsync<JsonElement>(Root)).GetProperty("enabled").GetBoolean());
        Assert.Equal(HttpStatusCode.BadRequest,(await first.PostAsJsonAsync(Root+"/enroll",new {password="not-the-test-password"})).StatusCode);
        var start=await first.PostAsJsonAsync(Root+"/enroll",new {password=Password});
        start.EnsureSuccessStatusCode();
        Assert.True(start.Headers.CacheControl?.NoStore);
        var setup=await start.Content.ReadFromJsonAsync<JsonElement>();
        var secret=setup.GetProperty("secret").GetString()!;
        var step=DateTimeOffset.UtcNow.ToUnixTimeSeconds()/30;
        var confirmation=new {setupToken=setup.GetProperty("setupToken").GetString(),code=Totp(secret,step)};
        Assert.Equal(HttpStatusCode.BadRequest,(await second.PostAsJsonAsync(Root+"/enroll/confirm",confirmation)).StatusCode);
        var confirmed=await first.PostAsJsonAsync(Root+"/enroll/confirm",confirmation);
        confirmed.EnsureSuccessStatusCode();
        Assert.True(confirmed.Headers.CacheControl?.NoStore);
        var codes=(await confirmed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("recoveryCodes");
        Assert.True(codes.GetArrayLength()>1);
        Assert.True((await first.GetFromJsonAsync<JsonElement>(Root)).GetProperty("fresh").GetBoolean());
        (await second.PostAsJsonAsync("/api/v1/auth/reauthenticate",new {password=Password})).EnsureSuccessStatusCode();
        await Csrf(second);
        Assert.False((await second.GetFromJsonAsync<JsonElement>(Root)).GetProperty("fresh").GetBoolean());
        var denied=await second.GetAsync("/api/v1/auth/reauthentication");
        Assert.Equal(HttpStatusCode.Forbidden,denied.StatusCode);
        Assert.Contains("work_step_up_required",await denied.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest,(await second.PostAsJsonAsync(Root+"/verify",new {method="totp",confirmation.code})).StatusCode);
        var recovery=new {method="recovery",code=codes[0].GetString()};
        Assert.Equal(HttpStatusCode.NoContent,(await second.PostAsJsonAsync(Root+"/verify",recovery)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await second.GetAsync("/api/v1/auth/reauthentication")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await first.PostAsJsonAsync(Root+"/verify",recovery)).StatusCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Password_only_flow_remains_available_without_enrollment(bool work)
    {
        await using var factory=new SenseiWebApplicationFactory(fixture.ConnectionString,false);
        using var client=await Login(factory,await Seed(factory,work));
        Assert.Equal(HttpStatusCode.NoContent,(await client.GetAsync("/api/v1/auth/reauthentication")).StatusCode);
        Assert.Equal(work?HttpStatusCode.OK:HttpStatusCode.Forbidden,(await client.GetAsync(Root)).StatusCode);
    }
}
