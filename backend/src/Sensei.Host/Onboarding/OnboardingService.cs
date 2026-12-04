using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Sensei.BuildingBlocks.Api;
using Sensei.BuildingBlocks.Application;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Host.Administration;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Identity.Infrastructure;
using Sensei.Modules.Organizations.Domain;

namespace Sensei.Host.Onboarding;

public sealed record ProvisionInput(string Email, string DisplayName);
public sealed record CreateCompanyInput(string Name, string ManagerEmail, string ManagerName);
public sealed record CompanyRequestInput(string Company, string Email, string Contact, string Details);
public sealed record ReviewCompanyInput(bool Approve, string Notes);
public sealed record DomainInput(string Domain, string Evidence);
public sealed record TokenInput(string Token, string Password = "");
public sealed record RecoveryInput(string Email);
public sealed record InvitationView(Guid Id, Guid OrganizationId, string Company, string Email, string DisplayName,
    bool Manager, string State, DateTimeOffset ExpiresAt, string DeliveryState, string? LocalActivationUrl, string VersionToken, bool RequiresOwnerSignIn);

public sealed class OnboardingService(SenseiDbContext db, UserManager<LoginAccount> users, TransactionRunner transactions,
    IHostEnvironment env, IConfiguration config, IDataProtectionProvider protection, IStaffAudit audit)
{
    private readonly IDataProtector protector = protection.CreateProtector("Sensei.Onboarding.Delivery.v1");
    public bool LocalDelivery => env.IsDevelopment() || env.IsEnvironment("Testing");
    private static DateTimeOffset Now => DateTimeOffset.UtcNow;
    private static ApiContractException Error(string code, string detail, int status = 409) => new(code, status, "Company onboarding failed", detail);
    private static string Text(string value, int max)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > max || value.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t')))
            throw new ArgumentException("Enter a valid value within the field limit.");
        return value.Trim();
    }
    public static string Email(string value)
    {
        value = Text(value, 256).ToLowerInvariant();
        if (!MailAddress.TryCreate(value, out var address) || address.Address != value || value.EndsWith("@private.invalid"))
            throw new ArgumentException("Enter a valid email address.");
        return value;
    }
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static string Token() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private static void Check(string expected, string supplied, DateTimeOffset? expiry)
    {
        if (expiry is null || expiry <= Now || supplied is null || supplied.Length != 64 || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(Hash(supplied))))
            throw Error("activation_invalid", "This link is invalid, expired or already used. Request a new link.", 400);
    }
    private Task<T> Run<T>(Func<Task<T>> body, CancellationToken ct) => transactions.RunAsync(async () =>
    {
        // Global ordering covers domain claims, email uniqueness and one-time token consumption.
        await transactions.LockAsync("company-onboarding:v1", ct);
        return await body();
    }, ct);
    private async Task Manager(Guid actor, Guid company, CancellationToken ct)
    {
        if (!await db.Set<UserAccount>().AnyAsync(x => x.Id == actor && x.OrganizationId == company && x.AccountType == AccountType.Work, ct))
            throw new ResourceNotFoundException();
        if (!await db.Set<OrganizationManager>().AnyAsync(x => x.OrganizationId == company && x.OwnerId == actor, ct) || await StaffAccess.IsBlocked(db, actor, Now, ct))
            throw new AccessDeniedException();
    }
    private async Task Eligible(Guid owner, CancellationToken ct)
    {
        if (await db.Set<AccountAccess>().AnyAsync(x => x.OwnerId == owner && x.Role != StaffRole.Learner, ct) || await StaffAccess.IsBlocked(db, owner, Now, ct))
            throw Error("account_transition_forbidden", "This account cannot be enrolled by company provisioning.", 403);
    }
    private string PublicOrigin()
    {
        var value = config["Onboarding:PublicOrigin"];
        if (string.IsNullOrWhiteSpace(value)) value = config["Authentication:External:PublicOrigin"];
        if (string.IsNullOrWhiteSpace(value) && LocalDelivery) value = "https://localhost:5173";
        if (!Uri.TryCreate(value, UriKind.Absolute, out var origin) || origin.UserInfo.Length > 0 || origin.Query.Length > 0 || origin.Fragment.Length > 0 || origin.AbsolutePath != "/" ||
            (origin.Scheme != "https" && !(LocalDelivery && origin.IsLoopback && origin.Scheme == "http")))
            throw new ArgumentException("Configure the company onboarding public HTTPS origin.");
        return origin.GetLeftPart(UriPartial.Authority);
    }
    private string Link(string path, Guid id, string token) => $"{PublicOrigin()}/company/{path}/{id}#token={token}";
    private async Task<string> Deliver(string email, string subject, string link, CancellationToken ct)
    {
        // Development delivery is explicit and protected; never pretend an email was sent.
        if (LocalDelivery) return "LocalAvailable";
        var host = config["Onboarding:Mail:Host"];
        if (string.IsNullOrWhiteSpace(host)) return "NotConfigured";
        try
        {
            using var smtp = new SmtpClient(host, config.GetValue("Onboarding:Mail:Port", 587)) { EnableSsl = true };
            if (config["Onboarding:Mail:Username"] is { Length: > 0 } username)
                smtp.Credentials = new NetworkCredential(username, config["Onboarding:Mail:Password"]);
            using var message = new MailMessage(config["Onboarding:Mail:From"] ?? throw new InvalidOperationException("Configure the mail sender."), email, subject, link);
            await smtp.SendMailAsync(message, ct);
            return "Sent"; // SMTP acceptance, not proof of inbox receipt.
        }
        catch (Exception e) when (e is SmtpException or InvalidOperationException) { return "Failed"; }
    }
    public Task<CompanyRequest> Submit(CompanyRequestInput input, CancellationToken ct) => Run(async () =>
    {
        var email = Email(input.Email); var name = Text(input.Company, 200);
        var existing = await db.Set<CompanyRequest>().SingleOrDefaultAsync(x => x.Email == email && x.Company == name && x.State == "Pending", ct);
        if (existing is not null) return existing;
        var row = new CompanyRequest { Company = name, Email = email, Contact = Text(input.Contact, 200), Details = Text(input.Details, 2000) };
        db.Add(row); return row;
    }, ct);
    public Task<CompanyRequest[]> Requests(CancellationToken ct) => db.Set<CompanyRequest>().AsNoTracking().OrderByDescending(x => x.CreatedAt).Take(200).ToArrayAsync(ct);
    public Task<Organization[]> Companies(CancellationToken ct) => db.Set<Organization>().AsNoTracking().OrderBy(x => x.Name).ToArrayAsync(ct);
    public Task<object> CreateCompany(CreateCompanyInput input, CancellationToken ct) => Run(async () =>
    {
        var company = Organization.Create(Text(input.Name, 200), Now); db.Add(company); await db.CommitAsync(ct);
        var invitation = await Provision(company.Id, new(input.ManagerEmail, input.ManagerName), true, ct);
        await audit.Record("CompanyCreated", "Organization", company.Id, company.Name, "Initial manager provisioned.", ct);
        return (object)new { company.Id, company.Name, Invitation = await View(invitation, true, ct) };
    }, ct);
    public Task<object> Review(Guid id, ReviewCompanyInput input, int version, CancellationToken ct) => Run(async () =>
    {
        var row = await db.Set<CompanyRequest>().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new ResourceNotFoundException();
        VersionPrecondition.RequireCurrent(row.Version, version);
        if (row.State != "Pending") throw Error("request_reviewed", "This request has already been reviewed.");
        row.Review = Text(input.Notes, 2000); row.Version++;
        InvitationView? invitation = null;
        if (input.Approve)
        {
            var company = Organization.Create(row.Company, Now); db.Add(company); await db.CommitAsync(ct);
            row.OrganizationId = company.Id;
            invitation = await View(await Provision(company.Id, new(row.Email, row.Contact), true, ct), true, ct);
            row.State = "Approved";
        }
        else row.State = "Rejected";
        await audit.Record($"CompanyRequest{row.State}", "Organization", row.Id, row.Company, row.Review, ct);
        return (object)new { Request = row, Invitation = invitation };
    }, ct);
    private async Task<WorkInvitation> Provision(Guid company, ProvisionInput input, bool manager, CancellationToken ct)
    {
        var email = Email(input.Email); var name = Text(input.DisplayName, 200);
        if (await db.Set<WorkInvitation>().AnyAsync(x => x.OrganizationId == company && x.Email == email && x.State == "Pending", ct))
            throw Error("invitation_pending", "An invitation already exists. Reissue that invitation if necessary.");
        var profile = await db.Set<UserAccount>().SingleOrDefaultAsync(x => x.Email == email, ct);
        if (profile?.AccountType == AccountType.Work) throw Error("account_already_work", "This email already belongs to a Work account.");
        if (profile is not null) await Eligible(profile.Id, ct);
        if (profile is null)
        {
            profile = UserAccount.CreateWork(company, email, name, "en", "en", "UTC", Now); db.Add(profile);
            Ensure(await users.CreateAsync(new LoginAccount { Id = profile.Id, Email = email, UserName = email, LockoutEnabled = true }));
            if (manager) db.Add(OrganizationManager.Assign(company, profile.Id));
        }
        var invitation = new WorkInvitation { OrganizationId = company, Email = email, DisplayName = name, Manager = manager, OwnerId = profile.Id };
        db.Add(invitation); await Issue(invitation, ct);
        await audit.Record("WorkInvitationCreated", "Organization", company, email, manager ? "Manager invitation." : "Employee invitation.", ct);
        var login = await users.FindByIdAsync(profile.Id.ToString());
        if (profile.AccountType == AccountType.Personal && login?.EmailConfirmed == true && await Approved(email, company, ct))
        { await Transition(profile, invitation, ct); }
        return invitation;
    }
    private async Task Issue(WorkInvitation row, CancellationToken ct)
    {
        var token = Token(); row.TokenHash = Hash(token); row.ExpiresAt = Now.AddHours(48); row.Version++;
        var link = Link("activate", row.Id, token); row.ProtectedLink = protector.Protect(link);
        row.DeliveryState = await Deliver(row.Email, "Sensei++ company invitation / Приглашение в компанию", link, ct);
    }
    private async Task<InvitationView> View(WorkInvitation row, bool provisioner, CancellationToken ct)
    {
        var personal = row.OwnerId is { } owner && await db.Set<UserAccount>().AnyAsync(x => x.Id == owner && x.AccountType == AccountType.Personal, ct);
        var company = await db.Set<Organization>().Where(x => x.Id == row.OrganizationId).Select(x => x.Name).SingleAsync(ct);
        return new(row.Id, row.OrganizationId, company, row.Email, row.DisplayName, row.Manager,
            row.State == "Pending" && row.ExpiresAt <= Now ? "Expired" : row.State, row.ExpiresAt, row.DeliveryState,
            LocalDelivery && row.State == "Pending" && (!provisioner || !personal) ? protector.Unprotect(row.ProtectedLink) : null,
            HttpContract.VersionToken(row.Version), personal);
    }
    public Task<InvitationView> Invite(Guid actor, Guid company, ProvisionInput input, CancellationToken ct) => Run(async () =>
    { await Manager(actor, company, ct); return await View(await Provision(company, input, false, ct), true, ct); }, ct);
    public async Task<InvitationView[]> Invitations(Guid actor, Guid company, CancellationToken ct)
    {
        await Manager(actor, company, ct);
        var rows = await db.Set<WorkInvitation>().Where(x => x.OrganizationId == company).OrderBy(x => x.Email).ToArrayAsync(ct);
        var result = new List<InvitationView>(); foreach (var row in rows) result.Add(await View(row, true, ct)); return result.ToArray();
    }
    public Task<InvitationView> Reissue(Guid actor, Guid company, Guid id, int version, bool admin, CancellationToken ct) => Run(async () =>
    {
        if (!admin) await Manager(actor, company, ct);
        var row = await db.Set<WorkInvitation>().SingleOrDefaultAsync(x => x.Id == id && x.OrganizationId == company, ct) ?? throw new ResourceNotFoundException();
        VersionPrecondition.RequireCurrent(row.Version, version);
        if (row.State != "Pending") throw Error("invitation_finished", "This invitation has already been accepted or declined.");
        await Issue(row, ct); await audit.Record("WorkInvitationReissued", "Organization", company, row.Email, "Earlier link invalidated.", ct);
        return await View(row, true, ct);
    }, ct);
    public async Task<InvitationView[]> Mine(Guid owner, CancellationToken ct)
    {
        var email = await db.Set<UserAccount>().Where(x => x.Id == owner).Select(x => x.Email).SingleAsync(ct);
        var rows = await db.Set<WorkInvitation>().Where(x => x.Email == email && x.State == "Pending").ToArrayAsync(ct);
        var result = new List<InvitationView>(); foreach (var row in rows) result.Add(await View(row, false, ct)); return result.ToArray();
    }
    public async Task<InvitationView> Preview(Guid id, string token, CancellationToken ct)
    {
        var row = await db.Set<WorkInvitation>().SingleOrDefaultAsync(x => x.Id == id && x.State == "Pending", ct) ?? throw Error("activation_invalid", "This invitation is no longer available.", 400);
        Check(row.TokenHash, token, row.ExpiresAt); return (await View(row, true, ct)) with { LocalActivationUrl = null };
    }
    public Task<LoginAccount?> Activate(Guid id, TokenInput input, Guid? actor, bool decline, CancellationToken ct) => Run(async () =>
    {
        var row = await db.Set<WorkInvitation>().SingleOrDefaultAsync(x => x.Id == id && x.State == "Pending", ct) ?? throw Error("activation_invalid", "This invitation is no longer available.", 400);
        Check(row.TokenHash, input.Token, row.ExpiresAt);
        var profile = await db.Set<UserAccount>().SingleAsync(x => x.Id == row.OwnerId, ct); await Eligible(profile.Id, ct);
        var account = await users.FindByIdAsync(profile.Id.ToString()) ?? throw new ResourceNotFoundException();
        if (profile.AccountType == AccountType.Personal)
        {
            if (actor != profile.Id) throw Error("invitation_owner_required", "Sign in to the invited Personal account before accepting or declining.", 403);
            if (decline) { row.State = "Declined"; row.TokenHash = ""; row.Version++; return null; }
            account.EmailConfirmed = true; Ensure(await users.UpdateAsync(account));
            account = await Transition(profile, row, ct);
        }
        else
        {
            if (decline || await users.HasPasswordAsync(account)) throw Error("activation_invalid", "This account has already been activated.", 400);
            Ensure(await users.AddPasswordAsync(account, input.Password)); account.EmailConfirmed = true; Ensure(await users.UpdateAsync(account));
        }
        row.State = "Accepted"; row.TokenHash = ""; row.ProtectedLink = ""; row.Version++;
        await audit.Record("WorkAccountActivated", "Organization", row.OrganizationId, row.Email, "Invitation accepted.", ct);
        return account;
    }, ct);
    private static void Ensure(IdentityResult result)
    {
        if (result.Succeeded) return;
        var codes = result.Errors.Select(x => x.Code).ToArray();
        var detail = codes.Any(x => x.StartsWith("Password", StringComparison.Ordinal))
            ? "Use at least 12 password characters, including uppercase, lowercase, a number and a symbol."
            : codes.Any(x => x is "DuplicateEmail" or "DuplicateUserName") ? "This email address is already registered."
            : codes.Contains("InvalidEmail") ? "Enter a valid email address."
            : "Account details could not be accepted. Check the values and try again.";
        throw Error("onboarding_validation", detail, 400);
    }
    private async Task<bool> Approved(string email, Guid company, CancellationToken ct)
    { var domain = email.Split('@').Last(); return await db.Set<CompanyDomain>().AnyAsync(x => x.Domain == domain && x.OrganizationId == company && x.Active, ct); }

    private async Task<LoginAccount> Transition(UserAccount personal, WorkInvitation invitation, CancellationToken ct)
    {
        await Eligible(personal.Id, ct);
        if (personal.AccountType != AccountType.Personal || await db.Set<PersonalWorkspaceMove>().AnyAsync(x => x.PrivateOwnerId == personal.Id, ct))
            throw Error("account_transition_forbidden", "This account already has a company transition.");
        var old = await users.FindByIdAsync(personal.Id.ToString()) ?? throw new ResourceNotFoundException();
        var email = personal.Email; var passwordHash = old.PasswordHash;
        // Release the corporate login atomically; do not rewrite private data or owner FKs.
        personal.RelocateEmailForOnboarding($"{Guid.NewGuid():N}@private.invalid");
        old.Email = personal.Email; old.UserName = personal.Email; old.EmailConfirmed = false;
        old.LockoutEnabled = true; old.LockoutEnd = DateTimeOffset.MaxValue;
        Ensure(await users.UpdateAsync(old)); Ensure(await users.UpdateSecurityStampAsync(old)); await db.CommitAsync(ct);
        var work = UserAccount.CreateWork(invitation.OrganizationId, email, personal.DisplayName, personal.UiLocale, personal.AnswerLanguage, personal.TimeZone, Now); db.Add(work);
        var login = new LoginAccount { Id = work.Id, Email = email, UserName = email, PasswordHash = passwordHash, EmailConfirmed = true, LockoutEnabled = true };
        Ensure(await users.CreateAsync(login));
        // Existing corporate provider sign-in follows the corporate identity, never the private archive.
        foreach (var provider in await db.Set<IdentityUserLogin<Guid>>().Where(x => x.UserId == personal.Id).ToArrayAsync(ct))
            provider.UserId = work.Id;
        foreach (var provider in await db.Set<ConnectedProfile>().Where(x => x.OwnerId == personal.Id).ToArrayAsync(ct))
            provider.OwnerId = work.Id;
        if (invitation.Manager) db.Add(OrganizationManager.Assign(invitation.OrganizationId, work.Id));
        var companyName = await db.Set<Organization>().Where(x => x.Id == invitation.OrganizationId).Select(x => x.Name).SingleAsync(ct);
        var notice = $"Your corporate sign-in now opens Work for {companyName}. To restore private history, sign in and verify a personal email: {PublicOrigin()}/company/invitations\n\nВход с корпоративной почтой теперь открывает рабочую учётную запись компании {companyName}. Для восстановления личной истории войдите и подтвердите личную почту: {PublicOrigin()}/company/invitations";
        var notification = await Deliver(email, "Sensei++ Work account / Рабочая учётная запись", notice, ct);
        db.Add(new PersonalWorkspaceMove { WorkOwnerId = work.Id, PrivateOwnerId = personal.Id, DeliveryState = notification });
        invitation.DeliveryState = notification;
        invitation.OwnerId = work.Id; invitation.State = "Accepted"; invitation.TokenHash = ""; invitation.ProtectedLink = ""; invitation.Version++;
        await audit.Record("PersonalWorkspaceSeparated", "Organization", invitation.OrganizationId, email, "Private workspace retained for verified personal-email recovery.", ct);
        return login;
    }
    public Task<object> Recovery(Guid owner, CancellationToken ct) => RecoveryView(owner, ct);
    private async Task<object> RecoveryView(Guid owner, CancellationToken ct)
    {
        var move = await db.Set<PersonalWorkspaceMove>().SingleOrDefaultAsync(x => x.WorkOwnerId == owner, ct);
        return new { Required = move is { State: "Pending" }, Email = move?.PersonalEmail ?? "", DeliveryState = move?.DeliveryState,
            LocalActivationUrl = LocalDelivery && move is { State: "Pending", ProtectedLink.Length: > 0 } ? protector.Unprotect(move.ProtectedLink) : null };
    }
    public Task<object> StartRecovery(Guid owner, RecoveryInput input, CancellationToken ct) => Run(async () =>
    {
        var move = await db.Set<PersonalWorkspaceMove>().SingleOrDefaultAsync(x => x.WorkOwnerId == owner && x.State == "Pending", ct) ?? throw new ResourceNotFoundException();
        var email = Email(input.Email); var domain = email.Split('@').Last();
        if (await db.Set<UserAccount>().AnyAsync(x => x.Email == email, ct) || await db.Set<CompanyDomain>().AnyAsync(x => x.Domain == domain && x.Active, ct))
            throw Error("personal_email_unavailable", "Use an unused personal email outside approved company domains.");
        move.PersonalEmail = email; var token = Token(); move.TokenHash = Hash(token); move.ExpiresAt = Now.AddHours(24);
        var link = Link("recover", owner, token); move.ProtectedLink = protector.Protect(link);
        move.DeliveryState = await Deliver(email, "Sensei++ private history / Личная история", link, ct);
        return await RecoveryView(owner, ct);
    }, ct);
    public Task<Guid> FinishRecovery(Guid owner, TokenInput input, CancellationToken ct) => Run(async () =>
    {
        var move = await db.Set<PersonalWorkspaceMove>().SingleOrDefaultAsync(x => x.WorkOwnerId == owner && x.State == "Pending", ct) ?? throw Error("activation_invalid", "This transfer has already finished.", 400);
        Check(move.TokenHash, input.Token, move.ExpiresAt);
        if (await db.Set<UserAccount>().AnyAsync(x => x.Email == move.PersonalEmail, ct)) throw Error("personal_email_unavailable", "This personal email is already registered.");
        var profile = await db.Set<UserAccount>().SingleAsync(x => x.Id == move.PrivateOwnerId, ct);
        var login = await users.FindByIdAsync(profile.Id.ToString()) ?? throw new ResourceNotFoundException();
        profile.RelocateEmailForOnboarding(move.PersonalEmail); login.Email = profile.Email; login.UserName = profile.Email; login.EmailConfirmed = true;
        Ensure(await users.UpdateAsync(login));
        Ensure(await users.ResetPasswordAsync(login, await users.GeneratePasswordResetTokenAsync(login), input.Password));
        login.LockoutEnd = null; Ensure(await users.UpdateAsync(login));
        move.State = "Completed"; move.TokenHash = ""; move.ProtectedLink = "";
        return profile.Id;
    }, ct);
    private static readonly HashSet<string> PublicDomains = new(StringComparer.OrdinalIgnoreCase)
    { "gmail.com", "googlemail.com", "outlook.com", "hotmail.com", "live.com", "msn.com", "yahoo.com", "yahoo.co.uk", "icloud.com", "me.com", "aol.com", "mail.ru", "inbox.ru", "bk.ru", "list.ru", "yandex.ru", "yandex.by", "ya.ru", "proton.me", "protonmail.com", "tut.by", "mail.com", "gmx.com", "gmx.de", "fastmail.com", "zoho.com", "onmicrosoft.com" };
    private static string Domain(string value)
    {
        value = new System.Globalization.IdnMapping().GetAscii(Text(value, 253)).ToLowerInvariant();
        if (!value.Contains('.') || Uri.CheckHostName(value) != UriHostNameType.Dns || value.EndsWith('.') || PublicDomains.Any(x => value == x || value.EndsWith("." + x)))
            throw Error("domain_not_corporate", "Enter a company-controlled domain, not a public email service.", 400);
        return value;
    }
    public Task<CompanyDomain[]> Domains(CancellationToken ct) => db.Set<CompanyDomain>().AsNoTracking().OrderBy(x => x.Domain).ToArrayAsync(ct);
    public Task<CompanyDomain> ApproveDomain(Guid actor, Guid company, DomainInput input, CancellationToken ct) => Run(async () =>
    {
        if (!await db.Set<Organization>().AnyAsync(x => x.Id == company, ct)) throw new ResourceNotFoundException();
        var domain = Domain(input.Domain); var evidence = Text(input.Evidence, 2000);
        var row = await db.Set<CompanyDomain>().SingleOrDefaultAsync(x => x.Domain == domain, ct);
        if (row is not null && row.OrganizationId != company) throw Error("domain_already_claimed", "This domain belongs to another company.");
        if (row is null) { row = new CompanyDomain { Domain = domain, OrganizationId = company }; db.Add(row); }
        row.Evidence = evidence; row.ApprovedBy = actor; row.ApprovedAt = Now; row.Active = true; await db.CommitAsync(ct);
        var profiles = await db.Set<UserAccount>().Where(x => x.AccountType == AccountType.Personal && x.Email.EndsWith("@" + domain)).ToArrayAsync(ct);
        foreach (var p in profiles)
        {
            var credential = await users.FindByIdAsync(p.Id.ToString());
            if (credential?.EmailConfirmed != true || await db.Set<AccountAccess>().AnyAsync(x => x.OwnerId == p.Id && x.Role != StaffRole.Learner, ct) || await StaffAccess.IsBlocked(db, p.Id, Now, ct)) continue;
            await Enroll(p, company, ct);
        }
        await audit.Record("CompanyDomainApproved", "Organization", company, domain, evidence, ct); return row;
    }, ct);
    public Task<bool> RevokeDomain(Guid actor, string domain, CancellationToken ct) => Run(async () =>
    {
        var row = await db.Set<CompanyDomain>().SingleOrDefaultAsync(x => x.Domain == domain, ct) ?? throw new ResourceNotFoundException();
        row.Active = false; await audit.Record("CompanyDomainRevoked", "Organization", row.OrganizationId, domain, "Future automatic enrollment disabled.", ct); return true;
    }, ct);
    private async Task<LoginAccount> Enroll(UserAccount profile, Guid company, CancellationToken ct)
    {
        var invitation = await db.Set<WorkInvitation>().SingleOrDefaultAsync(x => x.OrganizationId == company && x.Email == profile.Email && x.State == "Pending", ct);
        if (invitation is null) { invitation = new WorkInvitation { OrganizationId = company, OwnerId = profile.Id, Email = profile.Email, DisplayName = profile.DisplayName }; db.Add(invitation); }
        return await Transition(profile, invitation, ct);
    }
    public Task<LoginAccount> AutoEnroll(LoginAccount login, CancellationToken ct) => Run(async () =>
    {
        var p = await db.Set<UserAccount>().SingleAsync(x => x.Id == login.Id, ct);
        if (!login.EmailConfirmed || p.AccountType != AccountType.Personal) return login;
        var domain = p.Email.Split('@').Last(); var company = await db.Set<CompanyDomain>().Where(x => x.Domain == domain && x.Active).Select(x => (Guid?)x.OrganizationId).SingleOrDefaultAsync(ct);
        if (company is null || await db.Set<AccountAccess>().AnyAsync(x => x.OwnerId == p.Id && x.Role != StaffRole.Learner, ct)) return login;
        return await Enroll(p, company.Value, ct);
    }, ct);
    public Task<object> VerifyEmail(Guid owner, CancellationToken ct) => Run(async () =>
    {
        var p = await db.Set<UserAccount>().SingleAsync(x => x.Id == owner && x.AccountType == AccountType.Personal, ct);
        var login = await users.FindByIdAsync(owner.ToString()) ?? throw new ResourceNotFoundException();
        var token = await users.GenerateEmailConfirmationTokenAsync(login);
        var url = $"{PublicOrigin()}/company/verify/{owner}#token={Uri.EscapeDataString(token)}";
        var delivery = await Deliver(p.Email, "Sensei++ email verification / Подтверждение почты", url, ct);
        return (object)new { DeliveryState = delivery, LocalActivationUrl = LocalDelivery ? url : null };
    }, ct);
    public Task<LoginAccount> ConfirmEmail(Guid owner, string token, CancellationToken ct) => Run(async () =>
    {
        var login = await users.FindByIdAsync(owner.ToString()) ?? throw new ResourceNotFoundException();
        if (login.EmailConfirmed) throw Error("activation_invalid", "This email is already verified.", 400);
        Ensure(await users.ConfirmEmailAsync(login, token));
        var p = await db.Set<UserAccount>().SingleAsync(x => x.Id == owner, ct);
        var domain = p.Email.Split('@').Last(); var company = await db.Set<CompanyDomain>().Where(x => x.Domain == domain && x.Active).Select(x => (Guid?)x.OrganizationId).SingleOrDefaultAsync(ct);
        if (company is null) return login;
        await Eligible(owner, ct); return await Enroll(p, company.Value, ct);
    }, ct);
}
