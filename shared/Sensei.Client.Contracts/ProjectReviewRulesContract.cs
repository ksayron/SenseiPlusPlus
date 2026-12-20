namespace Sensei.Client.Contracts;

public sealed record ReviewWikiReference(string Title, string Url);

public sealed record ReviewRulesSettings(string Instruction, string Guidelines, bool UseCodeStyleFile,
    bool AllowRepositoryContext, ReviewWikiReference[] WikiLinks,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    VerificationPolicy? Verification = null)
{
    public static ReviewRulesSettings Empty => new("", "", false, false, []);

    public void Validate()
    {
        Verification?.Validate();
        Text(Instruction, 16000); Text(Guidelines, 32000);
        if (WikiLinks is null || WikiLinks.Length > 20) throw new ArgumentException("At most 20 wiki references are allowed.");
        var urls = new HashSet<string>(StringComparer.Ordinal);
        foreach (var link in WikiLinks)
        {
            if (link is null) throw new ArgumentException("Invalid wiki reference.");
            Text(link.Title, 200);
            if (string.IsNullOrWhiteSpace(link.Title) || link.Url is null || link.Url.Length > 2048 || link.Url.Any(char.IsControl)
                || !Uri.TryCreate(link.Url, UriKind.Absolute, out var uri) || uri.Scheme != "https"
                || uri.Host.Length == 0 || uri.UserInfo.Length != 0 || !urls.Add(uri.AbsoluteUri))
                throw new ArgumentException("Wiki references require distinct HTTPS URLs without credentials and a title.");
        }
    }

    private static void Text(string value, int limit)
    {
        if (value is null || value.Length > limit || value.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t')))
            throw new ArgumentException("Invalid review rules text.");
    }
}

// This describes authored rules, never an authorization grant or a model destination.
public sealed record ProjectReviewRules(int SchemaVersion, Guid OrganizationId, Guid ProjectId, int Revision,
    ReviewRulesSettings Settings, Guid? CreatedBy, DateTimeOffset? CreatedAt)
{
    public void Validate()
    {
        if (SchemaVersion != 1 || OrganizationId == Guid.Empty || ProjectId == Guid.Empty || Revision < 0 || Settings is null)
            throw new ArgumentException("Invalid project review rules contract.");
        Settings.Validate();
    }
}
