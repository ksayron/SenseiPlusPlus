using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Host.Administration;
using Sensei.Host.Onboarding;
using Sensei.Modules.Identity.Domain;

namespace Sensei.Api.IntegrationTests;

[Collection(PostgreSqlCollection.Name)]
public sealed class CompanyOnboardingIntegrationTests(PostgreSqlFixture fixture)
{
    private const string Password = "Onboarding-Owner-Password1!";
    private static HttpClient Client(SenseiWebApplicationFactory f) => f.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new("https://localhost"), AllowAutoRedirect = false });
    private static async Task Csrf(HttpClient c)
    {
        var token = await c.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf");
        c.DefaultRequestHeaders.Remove("X-CSRF-Token"); c.DefaultRequestHeaders.Add("X-CSRF-Token", token.GetProperty("token").GetString());
    }
    private static async Task<JsonElement> Ok(HttpResponseMessage r)
    { Assert.True(r.IsSuccessStatusCode, $"{r.StatusCode}: {await r.Content.ReadAsStringAsync()}"); return await r.Content.ReadFromJsonAsync<JsonElement>(); }
    private static async Task<JsonElement> Register(HttpClient c, string email)
    {
        await Csrf(c); var session = await Ok(await c.PostAsJsonAsync("/api/v1/auth/register", new { email, password = Password, displayName = "Private owner" })); await Csrf(c); return session;
    }
    private static async Task Admin(SenseiWebApplicationFactory f, Guid owner)
    {
        await using var scope = f.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        db.Add(new AccountAccess { OwnerId = owner, Role = StaffRole.Admin }); await db.SaveChangesAsync();
    }
    private static string Token(JsonElement delivery) => Uri.UnescapeDataString(new Uri(delivery.GetProperty("localActivationUrl").GetString()!).Fragment[7..]);
    private static async Task<JsonElement> Company(HttpClient admin)
        => await Ok(await admin.PostAsJsonAsync("/api/v1/admin/companies", new { name = "Company " + Guid.NewGuid(), managerEmail = $"manager-{Guid.NewGuid():N}@company.test", managerName = "Manager" }));
    private static async Task<HttpClient> Manager(SenseiWebApplicationFactory f, JsonElement company)
    {
        var c = Client(f); await Csrf(c); var invite = company.GetProperty("invitation");
        await Ok(await c.PostAsJsonAsync($"/api/v1/auth/company/invitations/{invite.GetProperty("id").GetGuid()}/accept", new { token = Token(invite), password = Password })); await Csrf(c); return c;
    }
    private static async Task<JsonElement> Invite(HttpClient manager, Guid company, string email)
        => await Ok(await manager.PostAsJsonAsync($"/api/v1/organizations/{company}/invitations", new { email, displayName = "Employee" }));

    [Fact]
    public async Task Requests_require_admin_review_and_activation_is_single_use_and_reissue_invalidates_old_links()
    {
        using var f = new SenseiWebApplicationFactory(fixture.ConnectionString, testOwners: false);
        using var publicClient = Client(f); await Csrf(publicClient);
        var request = await Ok(await publicClient.PostAsJsonAsync("/api/v1/auth/company/requests", new { company = "Requested " + Guid.NewGuid(), email = $"contact-{Guid.NewGuid():N}@company.test", contact = "Contact", details = "Company request" }));
        Assert.Equal("Pending", request.GetProperty("state").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await publicClient.GetAsync("/api/v1/admin/companies/requests")).StatusCode);
        using var admin = Client(f); var staff = await Register(admin, $"staff-{Guid.NewGuid():N}@example.test"); await Admin(f, staff.GetProperty("id").GetGuid());
        var company = await Company(admin); var invite = company.GetProperty("invitation"); var companyId = company.GetProperty("id").GetGuid(); var inviteId = invite.GetProperty("id").GetGuid();
        admin.DefaultRequestHeaders.TryAddWithoutValidation("If-Match", $"\"{invite.GetProperty("versionToken").GetString()}\"");
        var reissued = await Ok(await admin.PostAsJsonAsync($"/api/v1/admin/companies/{companyId}/invitations/{inviteId}/reissue", new { })); admin.DefaultRequestHeaders.Remove("If-Match");
        Assert.Equal(HttpStatusCode.BadRequest, (await publicClient.PostAsJsonAsync($"/api/v1/auth/company/invitations/{inviteId}/accept", new { token = Token(invite), password = Password })).StatusCode);
        await Ok(await publicClient.PostAsJsonAsync($"/api/v1/auth/company/invitations/{inviteId}/accept", new { token = Token(reissued), password = Password })); await Csrf(publicClient);
        var me = await publicClient.GetFromJsonAsync<JsonElement>("/api/v1/auth/me"); Assert.Equal("Work", me.GetProperty("accountType").GetString()); Assert.Equal(companyId, me.GetProperty("organizationId").GetGuid());
        Assert.Equal(HttpStatusCode.BadRequest, (await publicClient.PostAsJsonAsync($"/api/v1/auth/company/invitations/{inviteId}/accept", new { token = Token(reissued), password = Password })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await publicClient.GetAsync("/api/v1/admin/companies")).StatusCode);
        using var login = Client(f); await Csrf(login); await Ok(await login.PostAsJsonAsync("/api/v1/auth/login", new { email = invite.GetProperty("email").GetString(), password = Password }));
        var expired = await Invite(publicClient, companyId, $"expired-{Guid.NewGuid():N}@company.test");
        await using (var scope = f.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            var row = await db.Set<WorkInvitation>().SingleAsync(x => x.Id == expired.GetProperty("id").GetGuid());
            row.ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1); await db.SaveChangesAsync();
            Assert.False(await db.Set<AdminAuditEntry>().AnyAsync(x => x.TargetType == "Organization" && x.Scope == "Content"));
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await login.PostAsJsonAsync($"/api/v1/auth/company/invitations/{expired.GetProperty("id").GetGuid()}/accept", new { token = Token(expired), password = Password })).StatusCode);
    }

    [Fact]
    public async Task Personal_invitation_requires_owner_and_keeps_private_workspace_id_through_verified_recovery()
    {
        using var f = new SenseiWebApplicationFactory(fixture.ConnectionString, testOwners: false);
        using var admin = Client(f); var staff = await Register(admin, $"staff-{Guid.NewGuid():N}@example.test"); await Admin(f, staff.GetProperty("id").GetGuid());
        var company = await Company(admin); using var manager = await Manager(f, company); var cid = company.GetProperty("id").GetGuid();
        using var personal = Client(f); var email = $"person-{Guid.NewGuid():N}@example.test"; var before = await Register(personal, email); var privateId = before.GetProperty("id").GetGuid();
        var invitation = await Invite(manager, cid, email);
        Assert.Equal(JsonValueKind.Null, invitation.GetProperty("localActivationUrl").ValueKind); // Manager cannot obtain the Personal invitation secret.
        Assert.Equal("Personal", (await personal.GetFromJsonAsync<JsonElement>("/api/v1/auth/me")).GetProperty("accountType").GetString());
        var own = (await personal.GetFromJsonAsync<JsonElement[]>("/api/v1/auth/company/invitations"))!.Single(); var iid = own.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsJsonAsync($"/api/v1/auth/company/invitations/{iid}/accept", new { token = Token(own) })).StatusCode);
        await Ok(await personal.PostAsJsonAsync($"/api/v1/auth/company/invitations/{iid}/accept", new { token = Token(own) })); await Csrf(personal);
        var work = await personal.GetFromJsonAsync<JsonElement>("/api/v1/auth/me"); Assert.Equal("Work", work.GetProperty("accountType").GetString()); Assert.NotEqual(privateId, work.GetProperty("id").GetGuid());
        var newEmail = $"private-{Guid.NewGuid():N}@example.test";
        var recovery = await Ok(await personal.PostAsJsonAsync("/api/v1/auth/company/recovery", new { email = newEmail }));
        await Ok(await personal.PostAsJsonAsync("/api/v1/auth/company/recovery/complete", new { token = Token(recovery), password = Password }));
        using var restored = Client(f); await Csrf(restored); var session = await Ok(await restored.PostAsJsonAsync("/api/v1/auth/login", new { email = newEmail, password = Password }));
        Assert.Equal(privateId, session.GetProperty("id").GetGuid()); Assert.Equal("Personal", session.GetProperty("accountType").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await personal.GetAsync($"/api/v1/identity/users/{privateId}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await personal.PostAsJsonAsync("/api/v1/auth/company/recovery/complete", new { token = Token(recovery), password = Password })).StatusCode);
    }

    [Fact]
    public async Task Domain_claims_need_admin_evidence_and_mailbox_proof_and_never_grant_project_access()
    {
        using var f = new SenseiWebApplicationFactory(fixture.ConnectionString, testOwners: false);
        using var admin = Client(f); var staff = await Register(admin, $"staff-{Guid.NewGuid():N}@example.test"); await Admin(f, staff.GetProperty("id").GetGuid());
        var company = await Company(admin); using var manager = await Manager(f, company); var cid = company.GetProperty("id").GetGuid();
        var domain = $"corp-{Guid.NewGuid():N}.test";
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsJsonAsync($"/api/v1/admin/companies/{cid}/domains", new { domain, evidence = "Unauthorized" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/v1/admin/companies/{cid}/domains", new { domain = "gmail.com", evidence = "Cannot claim a public mail provider" })).StatusCode);
        await Ok(await admin.PostAsJsonAsync($"/api/v1/admin/companies/{cid}/domains", new { domain, evidence = "Synthetic test evidence; no real-world domain ownership claim." }));
        using var employee = Client(f); await Register(employee, "employee@" + domain);
        Assert.Equal("Personal", (await employee.GetFromJsonAsync<JsonElement>("/api/v1/auth/me")).GetProperty("accountType").GetString());
        var verification = await Ok(await employee.PostAsJsonAsync("/api/v1/auth/company/email", new { }));
        await Ok(await employee.PostAsJsonAsync("/api/v1/auth/company/email/confirm", new { token = Token(verification) })); await Csrf(employee);
        Assert.Equal("Work", (await employee.GetFromJsonAsync<JsonElement>("/api/v1/auth/me")).GetProperty("accountType").GetString());
        var projects = await employee.GetFromJsonAsync<JsonElement>($"/api/v1/organizations/{cid}/projects"); Assert.Empty(projects.GetProperty("items").EnumerateArray());
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.PostAsJsonAsync($"/api/v1/organizations/{cid}/projects", new { name = "Forbidden", summary = "" })).StatusCode);
        var other = await Company(admin);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/v1/admin/companies/{other.GetProperty("id").GetGuid()}/domains", new { domain, evidence = "Conflicting claim" })).StatusCode);
    }
}
