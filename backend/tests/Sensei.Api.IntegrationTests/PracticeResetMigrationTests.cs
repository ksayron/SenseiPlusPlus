using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Host.AccountLinks;
using Sensei.Host.Integrations;
using Sensei.Modules.Evidence.Domain;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Learning.Domain;
using Testcontainers.PostgreSql;

namespace Sensei.Api.IntegrationTests;

public sealed class PracticeResetMigrationTests
{
    [Fact]
    public async Task Reset_removes_test_scores_and_queues_but_preserves_account_and_material_identity()
    {
        await using var postgres=new PostgreSqlBuilder("postgres:18-alpine").WithDatabase("practice_reset").WithUsername("sensei").WithPassword("reset_fixture").Build();
        await postgres.StartAsync();await using var factory=new SenseiWebApplicationFactory(postgres.GetConnectionString());
        await using var scope=factory.Services.CreateAsyncScope();var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        var migrator=db.GetService<IMigrator>();await migrator.MigrateAsync("20261205164035_CompanyModelConnection");
        var now=DateTimeOffset.UtcNow;var user=UserAccount.Create("reset@example.test","Retained","ru","en","UTC",now);
        var concept=Concept.Create("reset-test","Retained concept","Retained description","en",ConceptDifficulty.Beginner,now);
        var material=new LearningMaterial{Key="reset-test-material"};var article=new MaterialLocalization{MaterialId=material.Id,ConceptId=concept.Id,Locale="ru",BlocksJson=ContentJson.Write(new[]{new ContentBlock("paragraph","Retained text")})};
        // Seed the account using only columns present before the assessment reset.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO identity.users (id,email,display_name,ui_locale,answer_language,time_zone,created_at,version,account_type)
            VALUES ({user.Id},{user.Email},{user.DisplayName},{user.UiLocale},{user.AnswerLanguage},{user.TimeZone},{now},{user.Version},'Personal')
            """);
        db.AddRange(concept,material,article,new LearningSession{OwnerId=user.Id,CreatedAt=now,UpdatedAt=now},
            new CodeQuizAssessment{Id=Guid.NewGuid(),OwnerId=user.Id,Title="Invalid test data",Model="fixture",PayloadJson="{}",Digest=new string('a',64),StageFingerprint=new string('b',64),ReceivedAt=now},
            new RetainedWorkKnowledge{PersonalId=user.Id,ConceptId=concept.Id,Value=.7,Version=2},
            new OfflinePackGrant{OwnerId=user.Id,Digest=new string('c',64),ContentJson="{}",IssuedAt=now});
        await db.SaveChangesAsync();db.ChangeTracker.Clear();await migrator.MigrateAsync();db.ChangeTracker.Clear();
        Assert.Equal("Retained",(await db.Set<UserAccount>().SingleAsync(x=>x.Id==user.Id)).DisplayName);
        Assert.Equal(material.Id,(await db.Set<MaterialLocalization>().SingleAsync(x=>x.Id==article.Id)).MaterialId);
        Assert.Equal("Retained text",ContentJson.Read<ContentBlock[]>((await db.Set<MaterialLocalization>().SingleAsync(x=>x.Id==article.Id)).BlocksJson)[0].Text);
        Assert.Empty(await db.Set<LearningSession>().ToArrayAsync());Assert.Empty(await db.Set<CodeQuizAssessment>().ToArrayAsync());
        Assert.Empty(await db.Set<RetainedWorkKnowledge>().ToArrayAsync());Assert.Empty(await db.Set<OfflinePackGrant>().ToArrayAsync());
        Assert.NotEqual(Guid.Empty,(await db.Set<AssessmentEpoch>().SingleAsync()).Token);Assert.False(db.Database.HasPendingModelChanges());
    }
}
