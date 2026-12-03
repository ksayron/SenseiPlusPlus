using System.ComponentModel;
using Sensei.Mobile.Controls;
using Sensei.Mobile.Core;
using Sensei.Mobile.Core.Contracts;
namespace Sensei.Mobile.Pages;

public partial class SessionPage : ContentPage
{
    private readonly WorkspaceViewModel vm;
    private Answer answer = new();
    private string note = "";
    private bool rendering, leaving;
    public SessionPage(WorkspaceViewModel vm) { InitializeComponent(); this.vm = vm; BindingContext = vm; }
    protected override void OnAppearing()
    {
        base.OnAppearing(); vm.PropertyChanged += Changed; Render();
    }
    protected override void OnDisappearing() { vm.PropertyChanged -= Changed; base.OnDisappearing(); }
    private void Changed(object? sender, PropertyChangedEventArgs e) { if (e.PropertyName == nameof(vm.CurrentSession)) MainThread.BeginInvokeOnMainThread(Render); }
    private void Persist()
    {
        if (rendering) return;
        try { vm.Edit(answer, note); }
        catch (Exception) { vm.Error = "Could not save on this device. Keep this screen open and retry saving to your account."; }
    }
    private Button Action(string text, Func<Task> action, bool secondary = false) => MaterialBlocks.Action(text, async () => await vm.Run(action), secondary);
    private void Render()
    {
        rendering = true; Player.Clear();
        try
        {
            if (vm.CurrentSession is not { } session) { Player.Add(MaterialBlocks.Text("Sign in and reopen your session.")); return; }
            if (session.State is SessionState.Completed or SessionState.EndedEarly)
            {
                Player.Add(MaterialBlocks.Text(session.State == SessionState.Completed ? "A little practice,\nwell spent." : "Practice saved.", "Heading"));
                Player.Add(MaterialBlocks.Text($"{session.Items.Count(x => x.Outcome is not null)} of {session.ActualCount} exercises recorded."));
                foreach (var item in session.Items)
                {
                    var feedback = item.Feedback.LastOrDefault();
                    Player.Add(MaterialBlocks.Text($"{item.Position + 1}. {item.Type} · {item.Outcome?.ToString() ?? "Not answered"}", "Subheading"));
                    if (feedback is not null) Player.Add(MaterialBlocks.Text(LearningPresentation.ResultLabel(feedback)));
                }
                Player.Add(MaterialBlocks.Action("Back to practice", async () => await Navigation.PopAsync())); return;
            }
            if (session.State == SessionState.Paused)
            { Player.Add(MaterialBlocks.Text("Ready when you are.", "Heading")); Player.Add(Action("Resume practice", () => vm.Lifecycle("resume"))); return; }
            var current = vm.Item;
            if (current is null) { Player.Add(MaterialBlocks.Text("No current exercise. Reload this session.")); return; }
            var draft = vm.Draft(); answer = draft?.Answer ?? current.Draft.Answer ?? new Answer(); note = draft?.Note ?? current.Draft.Note;
            // Copy mutable answer collections, so unsaved input cannot mutate server DTOs.
            answer = new() { Selected = answer.Selected.ToArray(), Pairs = answer.Pairs is null ? new() : new(answer.Pairs), NoIssue = answer.NoIssue };
            Player.Add(MaterialBlocks.Text($"EXERCISE {current.Position + 1} OF {session.ActualCount} · {current.Type}", "Eyebrow"));
            Player.Add(new ProgressBar { Progress = (double)current.Position / Math.Max(1, session.ActualCount) });
            Player.Add(MaterialBlocks.Build(current.Prompt));
            if (current.Outcome is null)
            {
                var interactions = new VerticalStackLayout { Spacing = 12 };
                BuildInteractions(interactions, current);
                if (interactions.Children.Count > 0) Player.Add(new Border { Content = interactions });
                Player.Add(MaterialBlocks.Text(current.Type == ExerciseType.Flashcard ? "Recall it in your own words" : "Your reasoning / private note", "Subheading"));
                var editor = new Editor { Text = note, Placeholder = "Take a moment to explain your thinking…", AutomationId = "practice-note", MaxLength = 10000 };
                editor.TextChanged += (_, e) => { note = e.NewTextValue ?? ""; Persist(); }; Player.Add(editor);
                Player.Add(Action("Save draft to account", vm.SaveDraft, true));
                if (current.Type == ExerciseType.Flashcard)
                {
                    if (!current.Revealed) Player.Add(Action("Reveal reference answer", () => Assist("Reveal")));
                    else
                    {
                        Player.Add(MaterialBlocks.Text("How much did you recall?", "Subheading"));
                        foreach (var rating in new[] { "Again", "Partly", "Recalled" }) Player.Add(Action(rating, () => vm.Act("self-reviews", rating), true));
                    }
                }
                else Player.Add(Action("Check answer", async () => { Persist(); await vm.Act("attempts"); }));
                if (current.HintCount > 0 && !current.HintUsed) Player.Add(Action("Use a hint", () => Assist("Hint"), true));
                if (current.MaterialVersionId is not null && !current.ReferenceUsed) Player.Add(Action("Read reference", () => Assist("Reference"), true));
                Player.Add(Action("Skip this exercise", () => vm.Act("skip"), true));
            }
            else
            {
                foreach (var feedback in current.Feedback)
                {
                    var result = new VerticalStackLayout { Spacing = 12 };
                    result.Add(MaterialBlocks.Text(feedback.SelfReview is null ? $"Objective check · {feedback.Score}/100" : $"Self review · {feedback.SelfReview}", "Subheading"));
                    result.Add(MaterialBlocks.Text(feedback.Explanation)); result.Add(MaterialBlocks.Text(feedback.ReferenceAnswer));
                    result.Add(MaterialBlocks.Text(feedback.Assisted ? "Assistance was used." : "Recorded without assistance.", "Muted"));
                    if (feedback.AnswerAware) result.Add(MaterialBlocks.Text("Answer-aware retry · retained separately from the first attempt.", "Muted"));
                    Player.Add(new Border { Content = result });
                }
                Player.Add(Action(current.Position == session.ActualCount - 1 ? "Finish session" : "Next exercise", () => vm.Lifecycle("advance")));
            }
            if (current.HintUsed || current.ReferenceUsed || current.Revealed)
                Player.Add(Action("Show saved guidance", ShowAssistance, true));
            Player.Add(Action("Pause session", () => vm.Lifecycle("pause"), true));
            Player.Add(Action("End session", async () =>
            {
                if (await DisplayAlertAsync("End this session?", "Your recorded answers will be kept.", "End session", "Continue")) await vm.Lifecycle("end");
            }, true));
        }
        finally { rendering = false; }
    }
    private void BuildInteractions(VerticalStackLayout layout, ItemPresentation item)
    {
        if (item.Type == ExerciseType.Flashcard) return;
        var choices = item.Interaction.Choices;
        if (item.Type == ExerciseType.Ordering)
        {
            if (answer.Selected.Length != choices.Length) answer.Selected = choices.Select(x => x.Id).ToArray();
            layout.Add(MaterialBlocks.Text("Arrange every item in order.", "Subheading"));
            void BuildOrder()
            {
                while (layout.Children.Count > 1) layout.Children.RemoveAt(1);
                for (var index = 0; index < answer.Selected.Length; index++)
                {
                    var position = index; var choice = choices.Single(x => x.Id == answer.Selected[position]);
                    var row = new VerticalStackLayout { Spacing = 8 }; row.Add(MaterialBlocks.Text($"{position + 1}. {choice.Text}"));
                    var buttons = new HorizontalStackLayout { Spacing = 8 };
                    foreach (var direction in new[] { -1, 1 })
                    {
                        var d = direction;
                        var button = MaterialBlocks.Action(d < 0 ? "Move up" : "Move down", () =>
                        {
                            var selected = answer.Selected.ToArray(); (selected[position], selected[position + d]) = (selected[position + d], selected[position]);
                            answer.Selected = selected; Persist(); BuildOrder(); return Task.CompletedTask;
                        }, true);
                        button.IsEnabled = position + d >= 0 && position + d < answer.Selected.Length;
                        SemanticProperties.SetDescription(button, button.Text + ": " + choice.Text); buttons.Add(button);
                    }
                    row.Add(buttons); layout.Add(row);
                }
            }
            BuildOrder(); return;
        }
        if (item.Type == ExerciseType.Matching)
        {
            layout.Add(MaterialBlocks.Text("Match every item.", "Subheading"));
            var counterparts = item.Interaction.Counterparts ?? [];
            foreach (var choice in choices)
            {
                layout.Add(MaterialBlocks.Text(choice.Text));
                var picker = new Picker { Title = "Choose a counterpart", ItemsSource = new[] { "Not matched" }.Concat(counterparts.Select(x => x.Text)).ToArray(), SelectedIndex = 0 };
                SemanticProperties.SetDescription(picker, "Match " + choice.Text);
                if (answer.Pairs!.TryGetValue(choice.Id, out var selected)) picker.SelectedIndex = Array.FindIndex(counterparts, x => x.Id == selected) + 1;
                picker.SelectedIndexChanged += (_, _) =>
                {
                    if (picker.SelectedIndex <= 0) { answer.Pairs!.Remove(choice.Id); Persist(); return; }
                    var id = counterparts[picker.SelectedIndex - 1].Id;
                    if (item.Interaction.OneToOne && answer.Pairs!.Any(x => x.Key != choice.Id && x.Value == id))
                    { vm.Error = "That counterpart is already matched. Change its previous match first."; picker.SelectedIndex = 0; return; }
                    answer.Pairs![choice.Id] = id; Persist();
                };
                layout.Add(picker);
            }
            return;
        }
        var multiple = item.Type == ExerciseType.BugSpotting || item.Interaction.Multiple;
        layout.Add(MaterialBlocks.Text(multiple ? "Select all that apply." : "Choose one answer.", "Subheading"));
        var controls = new List<(string Id, CheckBox Box)>();
        CheckBox? noIssue = null;
        foreach (var choice in choices)
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitionCollection(new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star)), ColumnSpacing = 8, MinimumHeightRequest = 48 };
            var check = new CheckBox { IsChecked = answer.Selected.Contains(choice.Id), VerticalOptions = LayoutOptions.Center };
            controls.Add((choice.Id, check)); SemanticProperties.SetDescription(check, choice.Text);
            var text = MaterialBlocks.Text(choice.Text); text.VerticalOptions = LayoutOptions.Center; row.Add(check); row.Add(text, 1);
            var tap = new TapGestureRecognizer(); tap.Tapped += (_, _) => check.IsChecked = !check.IsChecked; text.GestureRecognizers.Add(tap);
            check.CheckedChanged += (_, e) =>
            {
                if (rendering) return;
                if (e.Value && !multiple)
                {
                    rendering = true; foreach (var other in controls.Where(x => x.Id != choice.Id)) other.Box.IsChecked = false; rendering = false;
                }
                if (e.Value && noIssue is not null) noIssue.IsChecked = false;
                answer.Selected = controls.Where(x => x.Box.IsChecked).Select(x => x.Id).ToArray(); answer.NoIssue = false; Persist();
            };
            layout.Add(row);
        }
        if (item.Type == ExerciseType.BugSpotting)
        {
            noIssue = new CheckBox { IsChecked = answer.NoIssue }; SemanticProperties.SetDescription(noIssue, "No issue in this code");
            var row = new HorizontalStackLayout { Spacing = 8, Children = { noIssue, MaterialBlocks.Text("No issue in this code") }, MinimumHeightRequest = 48 };
            noIssue.CheckedChanged += (_, e) =>
            {
                if (rendering) return;
                if (e.Value) { rendering = true; foreach (var c in controls) c.Box.IsChecked = false; rendering = false; answer.Selected = []; }
                answer.NoIssue = e.Value; Persist();
            };
            layout.Add(row);
        }
    }
    private async Task Assist(string kind) { Persist(); await vm.SaveDraft(); await vm.Act("assistance", assistance: kind); await ShowAssistance(); }
    private async Task ShowAssistance()
    {
        var assistance = await vm.Assistance();
        if (assistance.Hints.Length > 0 || assistance.Answer is not null) await DisplayAlertAsync("Authored guidance", string.Join("\n\n", assistance.Hints.Append(assistance.Answer ?? "").Where(x => x.Length > 0)), "Continue");
        if (assistance.Reference is { } id)
        {
            await vm.ReadMaterial(id);
            await Navigation.PushAsync(new ContentPage { Title = "Reference", Content = new ScrollView { Content = new VerticalStackLayout { Padding = 20, Children = { MaterialBlocks.Build(vm.Material!.Blocks) } } } });
        }
    }
    private async void RetryClicked(object? sender, EventArgs e) => await vm.Run(vm.RetryPending);
    private async void ReloadClicked(object? sender, EventArgs e) => await vm.Run(vm.ReloadConflict);
    protected override bool OnBackButtonPressed()
    {
        if (leaving || vm.Draft() is not { ServerSaved: false }) return base.OnBackButtonPressed();
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            var choice = await DisplayActionSheetAsync("Your draft is saved on this device", "Stay", null, "Save to account and leave", "Keep device draft and leave");
            if (choice == "Save to account and leave" && !await vm.Run(vm.SaveDraft)) return;
            if (choice is "Save to account and leave" or "Keep device draft and leave") { leaving = true; await Navigation.PopAsync(); }
        });
        return true;
    }
}
