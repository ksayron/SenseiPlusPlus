using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Sensei.BuildingBlocks.Application;
using Sensei.Client.Contracts;
using Sensei.Modules.Organizations.Application;
using Sensei.Modules.Organizations.Domain;

namespace Sensei.Modules.Organizations.Infrastructure;

internal sealed partial class OrganizationService
{
    private static ProjectReviewRules Rules(ProductProject p, ProjectReviewRulesRevision? revision) => new(1,
        p.OrganizationId, p.Id, revision?.Revision ?? 0,
        revision is null ? ReviewRulesSettings.Empty : JsonSerializer.Deserialize<ReviewRulesSettings>(revision.SettingsJson)!,
        revision?.CreatedBy, revision?.CreatedAt);

    public Task<ReviewRulesView> ReviewRules(Guid actor, Guid organization, Guid project, CancellationToken ct) => tx.RunConsistentAsync(async () =>
    {
        var p = await Accessible(actor, organization, project, false, ct);
        var revision = await db.Set<ProjectReviewRulesRevision>().AsNoTracking().Where(x => x.ProjectId == project && x.OrganizationId == organization)
            .OrderByDescending(x => x.Revision).FirstOrDefaultAsync(ct);
        return new ReviewRulesView(Rules(p, revision), p.Version);
    }, ct);

    public Task<IReadOnlyCollection<ProjectReviewRules>> ReviewRulesHistory(Guid actor, Guid organization, Guid project, CancellationToken ct) => tx.RunConsistentAsync<IReadOnlyCollection<ProjectReviewRules>>(async () =>
    {
        var p = await Accessible(actor, organization, project, true, ct);
        var rows = await db.Set<ProjectReviewRulesRevision>().AsNoTracking().Where(x => x.ProjectId == project && x.OrganizationId == organization)
            .OrderBy(x => x.Revision).ToArrayAsync(ct);
        return rows.Select(x => Rules(p, x)).ToArray();
    }, ct);

    public Task<ReviewRulesView> SaveReviewRules(Guid actor, Guid organization, Guid project, ReviewRulesSettings settings, int version, CancellationToken ct) => tx.RunAsync(async () =>
    {
        await Lock(organization, ct);
        var p = await Accessible(actor, organization, project, true, ct);
        VersionPrecondition.RequireCurrent(p.Version, version);
        if (settings is null) throw new ArgumentException("Review rules are required.");
        settings.Validate();
        var last = await db.Set<ProjectReviewRulesRevision>().Where(x => x.ProjectId == project && x.OrganizationId == organization)
            .Select(x => (int?)x.Revision).MaxAsync(ct) ?? 0;
        var revision = ProjectReviewRulesRevision.Create(organization, project, checked(last + 1), JsonSerializer.Serialize(settings), actor, clock.GetUtcNow());
        db.Add(revision); p.Touch();
        return new ReviewRulesView(Rules(p, revision), p.Version);
    }, ct);
}
