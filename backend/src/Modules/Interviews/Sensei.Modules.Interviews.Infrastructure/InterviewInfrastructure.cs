using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Modules.Interviews.Application;
using Sensei.Modules.Interviews.Domain;

namespace Sensei.Modules.Interviews.Infrastructure;

public static class InterviewInfrastructure
{
    public static IServiceCollection AddInterviewsModule(this IServiceCollection services) => services
        .AddScoped<IInterviewStore, InterviewStore>()
        .AddScoped<InterviewService>().AddScoped<InterviewProcessor>()
        .AddSingleton<InterviewWorkControl>().AddSingleton<LocalInterviewRuntime>()
        .AddSingleton<IInterviewIntelligence>(p => p.GetRequiredService<LocalInterviewRuntime>())
        .AddSingleton<ISpeechTranscriber>(p => p.GetRequiredService<LocalInterviewRuntime>())
        .AddSingleton<ISpeechSynthesizer>(p => p.GetRequiredService<LocalInterviewRuntime>())
        .AddSingleton<IInterviewRuntimeHealth>(p => p.GetRequiredService<LocalInterviewRuntime>())
        .AddHostedService<InterviewWorker>();
}

internal sealed class InterviewStore(SenseiDbContext db) : IInterviewStore
{
    private IQueryable<InterviewSession> Sessions => db.Set<InterviewSession>().Include(s => s.Questions).Include(s => s.Turns).Include(s => s.Feedback).Include(s => s.Guests).Include(s => s.Receipts).AsSplitQuery();
    public Task<InterviewSession?> GetAsync(Guid id, CancellationToken ct) => Sessions.SingleOrDefaultAsync(s => s.Id == id, ct);
    public async Task<IReadOnlyList<InterviewSummary>> ListAsync(Guid owner, CancellationToken ct) => await db.Set<InterviewSession>().AsNoTracking().Where(s => s.OwnerId == owner).OrderByDescending(s => s.CreatedAt).Take(100).Select(s => new InterviewSummary(s.Id, s.Mode, s.Target, s.Language, s.Status, s.CreatedAt, s.Version)).ToArrayAsync(ct);
    public async Task AddAsync(InterviewSession session, CancellationToken ct) => await db.Set<InterviewSession>().AddAsync(session, ct);
    public Task DeleteAsync(InterviewSession session, CancellationToken ct) { db.Remove(session); return Task.CompletedTask; }
    public Task<InterviewSession?> NextWorkAsync(CancellationToken ct) => Sessions.Where(s => s.Mode != InterviewMode.Text).OrderBy(s => s.CreatedAt).FirstOrDefaultAsync(s => s.Status == InterviewStatus.ReviewPending || s.Status == InterviewStatus.Active && s.Questions.Any(q => q.Id == s.ActiveQuestionId && q.AssessmentPending), ct);
    public Task<bool> IsCurrentAsync(Guid id, int version, CancellationToken ct) => db.Set<InterviewSession>().AsNoTracking().AnyAsync(s => s.Id == id && s.Version == version, ct);
    public Task CommitAsync(CancellationToken ct) => db.CommitAsync(ct);
}

internal sealed class InterviewWorker(IServiceScopeFactory scopes, ILogger<InterviewWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(500));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await using var scope = scopes.CreateAsyncScope();
                try { await scope.ServiceProvider.GetRequiredService<InterviewProcessor>().ProcessOneAsync(stoppingToken); }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                catch (Exception error) { logger.LogWarning("Interview worker will retry after {ErrorType}.", error.GetType().Name); }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }
}

internal static class InterviewMapping
{
    internal static void Base<T>(EntityTypeBuilder<T> b, string table) where T : class
    {
        b.ToTable(table, "interviews"); b.HasKey("Id").HasName("pk_interview_" + table); b.Property<Guid>("Id").ValueGeneratedNever();
        foreach (var property in b.Metadata.GetProperties()) property.SetColumnName(System.Text.RegularExpressions.Regex.Replace(property.Name, "(?<!^)([A-Z])", "_$1").ToLowerInvariant());
    }
}
internal sealed class SessionMapping : IEntityTypeConfiguration<InterviewSession>
{
    public void Configure(EntityTypeBuilder<InterviewSession> b)
    {
        b.Property(s => s.OwnerId); b.Property(s => s.OwnerIsInterviewer).HasDefaultValue(false); b.Property(s => s.Target); b.Property(s => s.Level); b.Property(s => s.Language); b.Property(s => s.PlanVersion); b.Property(s => s.CreatedAt); b.Property(s => s.CompletedAt); b.Property(s => s.Version).IsConcurrencyToken(); b.Property(s => s.FollowupRound); b.Property(s => s.AllowFollowups); b.Property(s => s.ActiveQuestionId); b.Property(s => s.Failure);
        b.Property(s => s.Mode).HasConversion<string>(); b.Property(s => s.TargetKind).HasConversion<string>(); b.Property(s => s.Status).HasConversion<string>();
        b.Ignore(s => s.GuestAccessAllowed); b.HasIndex(s => new { s.OwnerId, s.CreatedAt }); b.HasIndex(s => s.Status);
        b.HasMany(s => s.Questions).WithOne().HasForeignKey(q => q.SessionId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(s => s.Turns).WithOne().HasForeignKey(q => q.SessionId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(s => s.Feedback).WithOne().HasForeignKey(q => q.SessionId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(s => s.Guests).WithOne().HasForeignKey(q => q.SessionId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(s => s.Receipts).WithOne().HasForeignKey(q => q.SessionId).OnDelete(DeleteBehavior.Cascade);
        InterviewMapping.Base(b, "sessions");
    }
}
internal sealed class QuestionMapping : IEntityTypeConfiguration<InterviewQuestion>
{
    public void Configure(EntityTypeBuilder<InterviewQuestion> b) { b.Property(q => q.ParentId); b.Property(q => q.Position); b.Property(q => q.Topic); b.Property(q => q.Prompt); b.Property(q => q.Rubric); b.Property(q => q.Explanation); b.Property(q => q.Answer); b.Property(q => q.Assisted); b.Property(q => q.AssessmentPending); b.HasIndex(q => new { q.SessionId, q.Position }); InterviewMapping.Base(b, "questions"); }
}
internal sealed class TurnMapping : IEntityTypeConfiguration<InterviewTurn>
{
    public void Configure(EntityTypeBuilder<InterviewTurn> b) { b.Property(q => q.QuestionId); b.Property(q => q.OperationId); b.Property(q => q.Text); b.Property(q => q.CreatedAt); b.Property(q => q.Speaker).HasConversion<string>(); b.HasIndex(q => new { q.SessionId, q.OperationId }).IsUnique(); InterviewMapping.Base(b, "turns"); }
}
internal sealed class FeedbackMapping : IEntityTypeConfiguration<InterviewFeedback>
{
    public void Configure(EntityTypeBuilder<InterviewFeedback> b) { b.Property(q => q.QuestionId); b.Property(q => q.Score); b.Property(q => q.Summary); b.Property(q => q.Evidence); b.Property(q => q.NextStep); b.Property(q => q.Followup); b.Property(q => q.Model); b.HasIndex(q => new { q.SessionId, q.QuestionId }).IsUnique(); InterviewMapping.Base(b, "feedback"); }
}
internal sealed class GuestMapping : IEntityTypeConfiguration<InterviewGuestGrant>
{
    public void Configure(EntityTypeBuilder<InterviewGuestGrant> b) { b.Property(q => q.InvitationHash).HasMaxLength(64); b.Property(q => q.SessionHash).HasMaxLength(64); b.Property(q => q.InvitationExpiresAt); b.Property(q => q.ExpiresAt); b.Property(q => q.Revoked); b.HasIndex(q => q.InvitationHash).IsUnique(); InterviewMapping.Base(b, "guest_grants"); }
}
internal sealed class ReceiptMapping : IEntityTypeConfiguration<InterviewCommandReceipt>
{
    public void Configure(EntityTypeBuilder<InterviewCommandReceipt> b) { b.Property(q => q.OperationId); b.Property(q => q.Fingerprint).HasMaxLength(64); b.Property(q => q.AudioDigest).HasMaxLength(64); b.Property(q => q.QuestionId); b.Property(q => q.Guest); b.Property(q => q.Action).HasMaxLength(24); b.HasIndex(q => new { q.SessionId, q.OperationId }).IsUnique(); InterviewMapping.Base(b, "command_receipts"); }
}
