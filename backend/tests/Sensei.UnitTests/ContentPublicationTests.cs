using Sensei.Modules.Learning.Domain;

namespace Sensei.UnitTests;

public sealed class ContentPublicationTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 5, 0, 0, 0, TimeSpan.Zero);
    private static LearningPackVersion Draft() => new() { Id = Guid.NewGuid(), ContentDigest = new string('A', 64), CreatedAt = Now };

    [Fact]
    public void Publishing_requires_an_identified_review_of_the_exact_digest()
    {
        var pack = Draft();
        Assert.Throws<InvalidOperationException>(() => pack.Publish(pack.ContentDigest, Now));
        Assert.Throws<InvalidOperationException>(() => pack.Review(new string('B', 64), "Test reviewer", "Checked fixture criteria.", Now));
        Assert.Throws<ArgumentException>(() => pack.Review(pack.ContentDigest, " ", "Checked fixture criteria.", Now));
        pack.Review(pack.ContentDigest, "Test reviewer", "Checked fixture criteria and accepted alternatives.", Now);
        Assert.Equal(PublicationState.Reviewed, pack.State);
        Assert.Throws<InvalidOperationException>(() => pack.Publish(new string('B', 64), Now));
        pack.Publish(pack.ContentDigest, Now);
        Assert.Equal(PublicationState.Published, pack.State);
        Assert.Equal(3, pack.Version);
        Assert.Throws<InvalidOperationException>(() => pack.Review(pack.ContentDigest, "Another reviewer", "Cannot replace a historical review.", Now));
    }

    [Fact]
    public void Publication_and_review_timestamps_cannot_predate_their_inputs()
    {
        var pack = Draft();
        Assert.Throws<InvalidOperationException>(() => pack.Review(pack.ContentDigest, "Test reviewer", "Checked fixture.", Now.AddSeconds(-1)));
        pack.Review(pack.ContentDigest, "Test reviewer", "Checked fixture.", Now.AddMinutes(1));
        Assert.Throws<InvalidOperationException>(() => pack.Publish(pack.ContentDigest, Now));
    }
}
