using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Identity.Infrastructure;
using Sensei.Modules.Learning.Domain;
using Sensei.Modules.Organizations.Application;
using Sensei.Modules.Organizations.Domain;

// Local acceptance only: real HTTP/cookies/OAuth/PostgreSQL; repository permission is a fixture.
// Never register this fixture in the production host or bind it to a non-loopback address.
internal static class AcceptanceHost
{
    public static async Task Main()
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__Sensei") ?? throw new InvalidOperationException("Connection required.");
        var parsed = new Npgsql.NpgsqlConnectionStringBuilder(connection);
        if (parsed.Database != "sensei69_acceptance" || parsed.Host is not ("127.0.0.1" or "localhost"))
            throw new InvalidOperationException("Use the disposable loopback sensei69_acceptance database.");
        var output = Path.GetFullPath(Environment.GetEnvironmentVariable("SENSEI_ACCEPTANCE_OUTPUT") ?? ".local/issue69-accounts.json");
        // OAuth options are captured during the host's initial service registration.
        Environment.SetEnvironmentVariable("AgentOAuth__Issuer", "http://localhost:5069/");
        Environment.SetEnvironmentVariable("AgentOAuth__WebOrigin", "http://localhost:5173/");
        Environment.SetEnvironmentVariable("AgentOAuth__AllowInsecureLoopback", "true");
        // Migration is a separate normal maintenance command, with no running cleanup worker.
        await using (var db = Sensei.Host.Persistence.BackupRecovery.Context(connection))
            if ((await db.Database.GetPendingMigrationsAsync()).Any()) throw new InvalidOperationException("Apply migrations before starting acceptance.");
        await using var factory = new AcceptanceFactory(connection);
        factory.UseKestrel(5069);
        var services = factory.Services;
        if (!File.Exists(output))
        {
            await using var scope = services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<LoginAccount>>();
            var now = DateTimeOffset.UtcNow; var company = Organization.Create("Report retention acceptance", now); db.Add(company);
            var project = ProductProject.Create(company.Id, "Retention project", "Local lifecycle acceptance", now); db.Add(project);
            var repo = RegisteredRepository.Register(company.Id, "Fixture repository", "https://gitlab.com/fixture/retention.git", now); db.Add(repo);
            db.Add(ProjectRepository.Link(company.Id, project.Id, repo.Id));
            var accounts = new Dictionary<string, object>();
            foreach (var role in new[] { "Manager", "Lead", "Observer", "Developer", "Personal" })
            {
                var email = $"issue69-{role.ToLowerInvariant()}-{Guid.NewGuid():N}@example.test";
                var account = role == "Personal" ? UserAccount.Create(email, "Acceptance Personal", "en", "en", "UTC", now)
                    : UserAccount.CreateWork(company.Id, email, "Acceptance " + role, "en", "en", "UTC", now);
                db.Add(account);
                var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)) + "aA1!";
                var result = await users.CreateAsync(new LoginAccount { Id = account.Id, UserName = email, Email = email }, password);
                if (!result.Succeeded) throw new InvalidOperationException("Could not provision disposable account.");
                if (role == "Manager") db.Add(OrganizationManager.Assign(company.Id, account.Id));
                if (role is "Lead" or "Observer" or "Developer")
                {
                    db.Add(ProjectMembership.Assign(company.Id, project.Id, account.Id, Enum.Parse<ProjectRole>(role)));
                    if (role != "Observer") db.Add(RepositoryAssignment.Assign(company.Id, project.Id, repo.Id, account.Id));
                }
                accounts[role] = new { account.Id, Email = email, Password = password };
            }
            var concept = Concept.Create("retention-fixture-" + Guid.NewGuid().ToString("N"), "Transaction ownership", "Identify the owner of the transaction.", "en", ConceptDifficulty.Beginner, now); db.Add(concept);
            await db.SaveChangesAsync();
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            await File.WriteAllTextAsync(output, JsonSerializer.Serialize(new { Company = company.Id, Project = project.Id, Repository = repo.Id, Concept = concept.Id, Accounts = accounts }, new JsonSerializerOptions { WriteIndented = true }));
        }
        Console.WriteLine($"Acceptance backend: http://localhost:5069; credentials: {output}; GitLab permission fixture, no live provider/VPN.");
        await Task.Delay(Timeout.Infinite);
    }

    private sealed class AcceptanceFactory(string connection) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseContentRoot(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../src/Sensei.Host")));
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?> {
                ["ConnectionStrings:Sensei"] = connection, ["Database:SeedDevelopmentOwner"] = "false", ["Authentication:EnableTestOwnerHeader"] = "false",
                ["AgentOAuth:Issuer"] = "http://localhost:5069/", ["AgentOAuth:WebOrigin"] = "http://localhost:5173/", ["AgentOAuth:AllowInsecureLoopback"] = "true",
                ["Authentication:External:PublicOrigin"] = "http://localhost:5173/", ["Authentication:External:Google:Enabled"] = "false", ["Authentication:External:GitHub:Enabled"] = "false"
            }));
            builder.ConfigureTestServices(s => { s.RemoveAll<IExternalRepositoryPermissions>(); s.AddSingleton<IExternalRepositoryPermissions, Permissions>(); });
        }
    }
    private sealed class Permissions : IExternalRepositoryPermissions
    {
        public Task<ExternalRepositoryDecision> ReadAsync(Guid o, Guid u, Guid r, CancellationToken ct) => Task.FromResult(ExternalRepositoryDecision.Allowed);
        public Task<ExternalRepositoryPermission> InspectAsync(Guid o, Guid u, Guid r, CancellationToken ct) => Task.FromResult(new ExternalRepositoryPermission(ExternalRepositoryDecision.Allowed, "Fixture", "Local acceptance", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMinutes(5)));
    }
}
