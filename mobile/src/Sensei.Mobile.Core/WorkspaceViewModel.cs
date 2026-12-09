using CommunityToolkit.Mvvm.ComponentModel;
using Sensei.Mobile.Core.Contracts;

namespace Sensei.Mobile.Core;

public partial class WorkspaceViewModel(LearningApi api, DurableLearning durable, LocalWorkStore store, SessionManager authentication) : ObservableObject
{
    [ObservableProperty] private bool busy;
    [ObservableProperty] private string message = "";
    [ObservableProperty] private string error = "";
    [ObservableProperty] private TopicResource[] topics = [];
    [ObservableProperty] private SessionResource[] sessions = [];
    [ObservableProperty] private MaterialResource? material;
    [ObservableProperty] private SessionResource? currentSession;
    [ObservableProperty] private string saveState = "";
    [ObservableProperty] private string search = "";
    [ObservableProperty] private bool emptyTopics;
    [ObservableProperty] private bool emptySessions;
    public SessionManager Authentication => authentication;
    public LocalWorkStore Store => store;
    public Guid? SelectedConcept { get; set; }
    public string SelectedTopicName { get; set; } = "Mixed practice";
    public ItemPresentation? Item => CurrentSession?.Items.FirstOrDefault(x => x.Position == CurrentSession.Position);
    public AccountSession? Account => authentication.Account;
    public bool SignedIn => authentication.Current is not null && !authentication.NeedsSignIn;
    public int PendingCount => authentication.Current is { } c ? store.Pending(c.OwnerId).Length : 0;
    public int UnsavedCount => authentication.Current is { } c ? store.Unsaved(c.OwnerId) : 0;
    public string AccountName => Account?.DisplayName ?? "Your learning, with you";
    public string AccountEmail => Account?.Email ?? "Sign in to your Sensei++ account";

    public async Task<bool> Run(Func<Task> action)
    {
        if (Busy) return false;
        Busy = true; Error = ""; Message = "";
        try { await action(); return true; }
        catch (OperationCanceledException) { Message = "Cancelled. Your saved work is still here."; }
        catch (ApiException e) when (e.IsConflict) { Error = "The server version changed. Your answer is kept on this device. Reload and review before sending it again."; }
        catch (Exception e) when (e is System.Text.Json.JsonException or NotSupportedException)
        { Error = "The server response could not be read. Check for an app update and retry."; }
        catch (HttpRequestException) { Error = "Could not reach Sensei++. Check the connection and retry. Device drafts are retained."; }
        catch (Exception e) when (e is not OutOfMemoryException) { Error = e.Message; }
        finally { Busy = false; NotifyAccount(); }
        return false;
    }
    public void NotifyAccount()
    {
        foreach (var name in new[] { nameof(Account), nameof(SignedIn), nameof(AccountName), nameof(AccountEmail), nameof(PendingCount), nameof(UnsavedCount) }) OnPropertyChanged(name);
    }
    public async Task RefreshTopics()
    {
        Topics = await api.List<TopicResource>("learning/topics?search=" + Uri.EscapeDataString(Search));
        EmptyTopics = Topics.Length == 0;
    }
    public async Task RefreshSessions()
    {
        Sessions = await api.List<SessionResource>("learning/sessions?resumable=true");
        EmptySessions = Sessions.Length == 0;
    }
    public async Task ReadMaterial(Guid id)
    {
        Material = await api.Get<MaterialResource>("learning/materials/" + id);
        try { await durable.RecordMaterialView(id); }
        catch (Exception e) when (e is HttpRequestException or ApiException or OperationCanceledException or SignInRequiredException)
        { Message = "Material opened. Reading activity is waiting for confirmation; retry pending requests when connected."; }
    }
    public Task<Preview> Preview(int count) => api.Post<Preview>("learning/session-previews", Setup(count));
    private SessionSetup Setup(int count) => new() { Count = count, ConceptId = SelectedConcept, Locale = "en", FeedbackPolicy = "Immediate", ReturnContext = "/learn" };
    public async Task Start(int count)
    {
        var result = await durable.Execute(Guid.Empty, "", null, new StartSessionRequest { OperationId = Guid.NewGuid(), Setup = Setup(count) });
        SetSession(result.Session);
    }
    public async Task Open(Guid id)
    {
        SetSession(await api.Get<SessionResource>("learning/sessions/" + id));
    }
    private void SetSession(SessionResource session)
    {
        CurrentSession = session;
        OnPropertyChanged(nameof(Item));
        var draft = Draft();
        SaveState = draft is { ServerSaved: false } ? "Saved on this device · not sent" : "Saved to your account";
    }
    public LocalDraft? Draft() => CurrentSession is { } s && Item is { } i ? store.Read(api.Owner, s.Id, i.Id) : null;
    public void Edit(Answer? answer, string note)
    {
        if (CurrentSession is not { } s || Item is not { } i) return;
        var previous = store.Read(api.Owner, s.Id, i.Id);
        var previousAnswer = previous?.Answer ?? i.Draft.Answer;
        var previousNote = previous?.Note ?? i.Draft.Note;
        if (previousNote == note && SameAnswer(previousAnswer, answer)) return;
        store.Save(new(api.Owner, s.Id, i.Id, answer, note, false));
        SaveState = "Saved on this device · not sent"; NotifyAccount();
    }
    private static bool SameAnswer(Answer? a, Answer? b) => a is null || b is null ? a is null && b is null :
        a.NoIssue == b.NoIssue && a.Selected.SequenceEqual(b.Selected) &&
        (a.Pairs?.Count ?? 0) == (b.Pairs?.Count ?? 0) && (a.Pairs is null || a.Pairs.All(x => b.Pairs?.GetValueOrDefault(x.Key) == x.Value));
    public async Task SaveDraft()
    {
        var s = CurrentSession ?? throw new InvalidOperationException("Open a session first.");
        var i = Item ?? throw new InvalidOperationException("No current exercise.");
        var draft = Draft() ?? new LocalDraft(api.Owner, s.Id, i.Id, i.Draft.Answer, i.Draft.Note, false);
        var result = await durable.Execute(s.Id, $"/{s.Id}/items/{i.Id}/draft", s.VersionToken,
            new DraftRequest { OperationId = Guid.NewGuid(), Answer = draft.Answer, Note = draft.Note }, draft, "PUT");
        SetSession(result.Session);
    }
    public async Task Act(string action, string? rating = null, string? assistance = null)
    {
        var s = CurrentSession!; var i = Item!;
        var draft = Draft() ?? new LocalDraft(api.Owner, s.Id, i.Id, i.Draft.Answer, i.Draft.Note, false);
        var result = await durable.Execute(s.Id, $"/{s.Id}/items/{i.Id}/{action}", s.VersionToken,
            new ItemCommand { OperationId = Guid.NewGuid(), Answer = draft.Answer, Note = draft.Note, Rating = rating, Assistance = assistance,
                PreviousAttemptId = i.Feedback.LastOrDefault()?.AttemptId }, action is "attempts" or "self-reviews" ? draft : null);
        SetSession(result.Session);
    }
    public async Task Lifecycle(string action)
    {
        var s = CurrentSession!;
        if (action is "pause" or "advance" or "end" && Draft() is { ServerSaved: false }) await SaveDraft();
        s = CurrentSession!;
        var result = await durable.Execute(s.Id, $"/{s.Id}/{action}", s.VersionToken, new OperationRequest { OperationId = Guid.NewGuid() });
        SetSession(result.Session);
    }
    public Task<AssistanceView> Assistance() => api.Get<AssistanceView>($"learning/sessions/{CurrentSession!.Id}/items/{Item!.Id}/assistance");
    public async Task RetryPending()
    {
        var pending = store.Pending(api.Owner);
        var conflicts = pending.Where(r => r.Path != "learning/material-views" && r.State == "conflict").Select(r => r.Session).ToHashSet();
        foreach (var request in pending)
        {
            if (request.Path != "learning/material-views" && conflicts.Contains(request.Session)) continue;
            if (request.State == "conflict") continue;
            if (request.Path == "learning/material-views") { await durable.RetryMaterialView(request); continue; }
            try
            {
                var session = (await durable.Retry(request)).Session;
                if (CurrentSession is null || CurrentSession.Id == session.Id) SetSession(session);
            }
            catch (ApiException e) when (e.IsConflict)
            {
                // DurableLearning retained this request and its draft for explicit reconciliation.
                conflicts.Add(request.Session);
            }
        }
        if (conflicts.Count > 0) Message = $"Sessions needing review: {conflicts.Count}. Open the affected session and reload the server version before saving again. Device drafts are retained.";
    }
    public async Task ReloadConflict()
    {
        if (CurrentSession is null) throw new InvalidOperationException("Open the affected session first.");
        var requests = store.Pending(api.Owner).Where(x => x.Session == CurrentSession.Id && x.State == "conflict").ToArray();
        await Open(CurrentSession.Id);
        foreach (var request in requests) store.ResolveConflict(request);
        Message = "Server version loaded. Your device draft is preserved; review it before saving again.";
    }
}
