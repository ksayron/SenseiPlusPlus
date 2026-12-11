namespace Sensei.Modules.Identity.Domain;

public enum AccountType { Personal, Work }

public sealed class UserAccount
{
    private UserAccount() { }

    public Guid Id { get; private set; }
    public AccountType AccountType { get; private set; } = AccountType.Personal;
    public Guid? OrganizationId { get; private set; }
    public string Email { get; private set; } = string.Empty;
    public string DisplayName { get; private set; } = string.Empty;
    public string? WorkAvatar { get; private set; }
    public string UiLocale { get; private set; } = string.Empty;
    public string AnswerLanguage { get; private set; } = string.Empty;
    public string TimeZone { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
    public int Version { get; private set; }

    public static UserAccount Create(
        string email,
        string displayName,
        string uiLocale,
        string answerLanguage,
        string timeZone,
        DateTimeOffset now)
    {
        Validate(email, displayName, uiLocale, answerLanguage, timeZone);

        return new UserAccount
        {
            Id = Guid.NewGuid(),
            Email = email.Trim().ToLowerInvariant(),
            DisplayName = displayName.Trim(),
            UiLocale = uiLocale.Trim(),
            AnswerLanguage = answerLanguage.Trim(),
            TimeZone = timeZone.Trim(),
            CreatedAt = now,
            Version = 1
        };
    }

    // Only the trusted onboarding service may relocate a private workspace's login.
    // Its stable ID preserves all private records and offline ownership.
    public void RelocateEmailForOnboarding(string email)
    {
        Validate(email, DisplayName, UiLocale, AnswerLanguage, TimeZone);
        Email = email.Trim().ToLowerInvariant();
        Version++;
    }

    // Trusted provisioning only; profile editing cannot change account type/company.
    public static UserAccount CreateWork(Guid organizationId, string email, string displayName,
        string uiLocale, string answerLanguage, string timeZone, DateTimeOffset now)
    {
        if (organizationId == Guid.Empty) throw new ArgumentException("An organization is required.");
        var user = Create(email, displayName, uiLocale, answerLanguage, timeZone, now);
        user.AccountType = AccountType.Work;
        user.OrganizationId = organizationId;
        return user;
    }

    public void Update(
        string displayName,
        string uiLocale,
        string answerLanguage,
        string timeZone,
        int expectedVersion)
    {
        EnsureVersion(expectedVersion);
        Validate(Email, displayName, uiLocale, answerLanguage, timeZone);

        DisplayName = displayName.Trim();
        UiLocale = uiLocale.Trim();
        AnswerLanguage = answerLanguage.Trim();
        TimeZone = timeZone.Trim();
        Version++;
    }

    public void UpdateWorkProfile(string? displayName, string? avatar, int expectedVersion)
    {
        if (AccountType != AccountType.Work || OrganizationId is null)
            throw new InvalidOperationException("A Work account is required.");
        EnsureVersion(expectedVersion);
        var name = displayName?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 200 || name.Any(char.IsControl))
            throw new ArgumentException("Use a display name from 1 to 200 characters.");
        if (avatar is not (null or "robot" or "mentor"))
            throw new ArgumentException("Select a supported Work avatar.");
        DisplayName = name;
        WorkAvatar = avatar;
        Version++;
    }

    private void EnsureVersion(int expectedVersion)
    {
        if (Version != expectedVersion)
        {
            throw new InvalidOperationException($"Expected user version {expectedVersion}, but current version is {Version}.");
        }
    }

    private static void Validate(
        string email,
        string displayName,
        string uiLocale,
        string answerLanguage,
        string timeZone)
    {
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@', StringComparison.Ordinal))
        {
            throw new ArgumentException("A valid email is required.");
        }

        if (string.IsNullOrWhiteSpace(displayName))
        {
            throw new ArgumentException("Display name is required.");
        }

        if (string.IsNullOrWhiteSpace(uiLocale) || string.IsNullOrWhiteSpace(answerLanguage))
        {
            throw new ArgumentException("UI locale and answer language are required.");
        }

        if (string.IsNullOrWhiteSpace(timeZone))
        {
            throw new ArgumentException("Time zone is required.");
        }
    }
}
