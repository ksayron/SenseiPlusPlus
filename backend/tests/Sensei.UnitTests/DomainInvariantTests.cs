using Sensei.Modules.Evidence.Domain;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Learning.Domain;

namespace Sensei.UnitTests;

public sealed class DomainInvariantTests
{
    [Fact]
    public void Validation_rejects_incomplete_aggregates()
    {
        Assert.Throws<ArgumentException>(() => UserAccount.Create("invalid", "Name", "en", "en", "UTC", DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentException>(() => Concept.Create(" ", "Name", "Description", "en", ConceptDifficulty.Beginner, DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Mutations_increment_versions_and_reject_stale_versions()
    {
        var concept = Concept.Create("dotnet", ".NET", "Runtime", "en", ConceptDifficulty.Intermediate, DateTimeOffset.UtcNow);

        concept.Update("Modern .NET", "Runtime and SDK", "en", ConceptDifficulty.Advanced, 1);

        Assert.Equal(2, concept.Version);
        Assert.Throws<InvalidOperationException>(() => concept.Deactivate(1));
    }

    [Fact]
    public void Terminal_evidence_cannot_transition_again()
    {
        var evidence = EvidenceObservation.Create(
            Guid.NewGuid(), Guid.NewGuid(), "recall", EvidenceSignalKind.Recall,
            EvidenceSourceKind.Attempt, Guid.NewGuid(), AssistanceLevel.None, "closed book", DateTimeOffset.UtcNow);

        evidence.ChangeStatus(EvidenceStatus.Withdrawn, 1);

        Assert.Equal(2, evidence.Version);
        Assert.Throws<InvalidOperationException>(() => evidence.ChangeStatus(EvidenceStatus.Active, 2));
    }
}
