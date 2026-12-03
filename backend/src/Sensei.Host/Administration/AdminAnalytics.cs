using Microsoft.EntityFrameworkCore;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Identity.Infrastructure;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Host.Administration;

public sealed class AdminAnalytics(SenseiDbContext db, TimeProvider clock)
{
    public async Task<object> Dashboard(DateOnly? from, DateOnly? to, Guid? topic, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var first = from ?? today.AddDays(-29); var last = to ?? today;
        if (last < first || last == DateOnly.MaxValue || last.DayNumber - first.DayNumber > 365) throw new ArgumentException("Choose a reporting period of at most 366 days.");
        var start = new DateTimeOffset(first.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        var end = new DateTimeOffset(last.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        var now = clock.GetUtcNow();
        if (topic is { } id && !await db.Set<Concept>().AnyAsync(x => x.Id == id, ct)) throw new ArgumentException("Unknown topic.");
        var exercises = db.Set<ExerciseVersion>().AsNoTracking().Where(x => topic == null || x.PrimaryConceptId == topic);
        var exerciseIds = exercises.Select(x => x.Id);
        var materialIds = db.Set<MaterialLocalization>().Where(x => topic == null || x.ConceptId == topic).Select(x => x.Id);
        var topicSessions = db.Set<SessionItem>().Where(x => exerciseIds.Contains(x.ExerciseVersionId)).Select(x => x.SessionId).Distinct();
        var sessions = db.Set<LearningSession>().AsNoTracking().Where(x => topic == null || topicSessions.Contains(x.Id));
        var starts = sessions.Where(x => x.CreatedAt >= start && x.CreatedAt < end);
        var completions = sessions.Where(x => x.CompletedAt >= start && x.CompletedAt < end);
        var events = db.Set<LearningEvent>().AsNoTracking().Where(x => x.ReceivedAt >= start && x.ReceivedAt < end &&
            (topic == null || x.ExerciseVersionId != null && exerciseIds.Contains(x.ExerciseVersionId.Value) ||
             x.ExerciseVersionId == null && x.MaterialVersionId != null && materialIds.Contains(x.MaterialVersionId.Value) ||
             x.ExerciseVersionId == null && x.MaterialVersionId == null && x.SessionId != null && topicSessions.Contains(x.SessionId.Value)));
        var attempts = from a in db.Set<LearningAttempt>().AsNoTracking()
            join r in db.Set<ExerciseResult>().AsNoTracking() on a.Id equals r.AttemptId
            where a.ReceivedAt >= start && a.ReceivedAt < end && (topic == null || exerciseIds.Contains(a.ExerciseVersionId))
            select new { a.Assisted, a.AnswerAware, r.Score, r.SelfReview };
        var objective = await attempts.CountAsync(x => x.Score != null, ct);
        var correct = await attempts.CountAsync(x => x.Score == 1, ct);
        var unassisted = await attempts.CountAsync(x => x.Score != null && !x.Assisted && !x.AnswerAware, ct);
        var unassistedCorrect = await attempts.CountAsync(x => x.Score == 1 && !x.Assisted && !x.AnswerAware, ct);
        var profiles = db.Set<UserAccount>().Where(x => db.Set<LoginAccount>().Any(a => a.Id == x.Id));
        var startedDates = await starts.Select(x => x.CreatedAt).ToArrayAsync(ct);
        var completedDates = await completions.Select(x => x.CompletedAt!.Value).ToArrayAsync(ct);
        var activityDates = await events.Select(x => new { x.OwnerId, x.ReceivedAt }).ToArrayAsync(ct);
        var series = Enumerable.Range(0, last.DayNumber - first.DayNumber + 1).Select(offset =>
        {
            var date = first.AddDays(offset);
            return new { Date = date.ToString("yyyy-MM-dd"), Started = startedDates.Count(x => DateOnly.FromDateTime(x.UtcDateTime) == date),
                Completed = completedDates.Count(x => DateOnly.FromDateTime(x.UtcDateTime) == date),
                ActiveLearners = activityDates.Where(x => DateOnly.FromDateTime(x.ReceivedAt.UtcDateTime) == date).Select(x => x.OwnerId).Distinct().Count() };
        }).ToArray();
        var popular = await (from item in db.Set<SessionItem>() join e in db.Set<ExerciseVersion>() on item.ExerciseVersionId equals e.Id
            where starts.Select(x => x.Id).Contains(item.SessionId) && (topic == null || e.PrimaryConceptId == topic)
            group item by e.PrimaryConceptId into g
            select new { Id = g.Key, Sessions = g.Select(x => x.SessionId).Distinct().Count(), Items = g.Count() })
            .OrderByDescending(x => x.Sessions).Take(12).ToArrayAsync(ct);
        var names = await db.Set<Concept>().Select(x => new { x.Id, x.Name }).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        var materialViews = await events.Where(x => x.MaterialVersionId != null).GroupBy(x => x.MaterialVersionId!.Value)
            .Select(g => new { Id = g.Key, Views = g.Count() }).OrderByDescending(x => x.Views).Take(12).ToArrayAsync(ct);
        var viewedIds = materialViews.Select(x => x.Id).ToArray();
        var materials = await db.Set<MaterialLocalization>().Where(x => viewedIds.Contains(x.Id)).Select(x => new { x.Id, x.ConceptId, x.PackVersionId }).ToArrayAsync(ct);
        var packIds = materials.Where(x => x.PackVersionId != null).Select(x => x.PackVersionId!.Value).ToArray();
        var titles = await db.Set<LearningPackVersion>().Where(x => packIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Title, ct);
        var packs = db.Set<LearningPackVersion>().Where(x => topic == null || x.ConceptId == topic);
        var topicKey = topic is null ? null : await db.Set<Concept>().Where(x => x.Id == topic).Select(x => x.Key).SingleAsync(ct);
        var coverage = await db.Set<AdminAuditEntry>().Select(x => (DateTimeOffset?)x.RecordedAt).MinAsync(ct);
        return new
        {
            Period = new { From = first.ToString("yyyy-MM-dd"), To = last.ToString("yyyy-MM-dd"), TimeZone = "UTC", ActivityTime = "Server receipt time; offline work is counted when synchronized.", TopicId = topic },
            Users = new { Scope = "Platform", Registered = await profiles.CountAsync(ct), New = await profiles.CountAsync(x => x.CreatedAt >= start && x.CreatedAt < end, ct),
                CurrentlyBanned = await db.Set<AccountAccess>().CountAsync(x => x.Banned && (x.BanUntil == null || x.BanUntil > now), ct),
                Suspended = await db.Set<AccountAccess>().CountAsync(x => x.Suspended, ct) },
            Learning = new { ActiveLearners = activityDates.Select(x => x.OwnerId).Distinct().Count(), Started = startedDates.Length, Completed = completedDates.Length,
                EndedEarly = await starts.CountAsync(x => x.State == SessionState.EndedEarly, ct), MaterialViews = await events.CountAsync(x => x.Kind == "MaterialViewed", ct),
                ObjectiveAttempts = objective, CorrectObjective = correct, ObjectiveAccuracy = objective == 0 ? (double?)null : correct / (double)objective,
                UnassistedAttempts = unassisted, UnassistedCorrect = unassistedCorrect, UnassistedAccuracy = unassisted == 0 ? (double?)null : unassistedCorrect / (double)unassisted,
                AssistedAttempts = await attempts.CountAsync(x => x.Assisted, ct), AnswerAwareRetries = await attempts.CountAsync(x => x.AnswerAware, ct),
                SelfReviews = await attempts.CountAsync(x => x.Score == null && x.SelfReview != null, ct), HintUses = await events.CountAsync(x => x.Kind == "Hint", ct) },
            Content = new { ActiveTopics = await db.Set<Concept>().CountAsync(x => x.IsActive && (topic == null || x.Id == topic), ct),
                ArchivedTopics = await db.Set<Concept>().CountAsync(x => !x.IsActive && (topic == null || x.Id == topic), ct),
                Drafts = await db.Set<AuthoringDraft>().CountAsync(x => x.PublishedPackId == null && (topicKey == null || x.ConceptKey == topicKey), ct),
                PublishedRevisions = await packs.CountAsync(x => x.State == PublicationState.Published && x.WithdrawnAt == null, ct),
                WithdrawnRevisions = await packs.CountAsync(x => x.WithdrawnAt != null, ct) },
            Coverage = new { AdminHistoryFrom = coverage, UndatedHistoricalCompletions = await sessions.CountAsync(x => x.State == SessionState.Completed && x.CompletedAt == null, ct),
                Note = "Historical completion dates are not inferred from mutable update times. Ban actions and staff audit history begin with rollout." },
            Series = series,
            Topics = popular.Select(x => new { x.Id, Name = names.GetValueOrDefault(x.Id, "Topic"), x.Sessions, x.Items }),
            Materials = materialViews.Select(x => { var m = materials.Single(y => y.Id == x.Id); return new { x.Id, Title = m.PackVersionId is { } p ? titles.GetValueOrDefault(p, "Material") : names.GetValueOrDefault(m.ConceptId, "Material"), x.Views }; })
        };
    }
}
