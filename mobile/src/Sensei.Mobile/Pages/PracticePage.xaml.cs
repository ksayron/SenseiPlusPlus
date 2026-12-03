using Sensei.Mobile.Core;
using Sensei.Mobile.Core.Contracts;
namespace Sensei.Mobile.Pages;
public partial class PracticePage : ContentPage
{
    private readonly WorkspaceViewModel vm;
    public PracticePage(WorkspaceViewModel vm) { InitializeComponent(); this.vm = vm; BindingContext = vm; }
    protected override async void OnAppearing()
    {
        base.OnAppearing(); TopicLabel.Text = vm.SelectedTopicName;
        if (vm.SignedIn) await vm.Run(vm.RefreshSessions);
    }
    private async void SignInClicked(object? sender, EventArgs e) => await Shell.Current.GoToAsync("//account");
    private void MixedClicked(object? sender, EventArgs e) { vm.SelectedConcept = null; vm.SelectedTopicName = "Mixed practice"; TopicLabel.Text = vm.SelectedTopicName; }
    private async void RefreshClicked(object? sender, EventArgs e) => await vm.Run(vm.RefreshSessions);
    private async void StartClicked(object? sender, EventArgs e)
    {
        var started = false;
        var success = await vm.Run(async () =>
        {
            var count = int.Parse(CountPicker.SelectedItem?.ToString() ?? "5");
            var preview = await vm.Preview(count);
            if (preview.ActualCount == 0) { vm.Message = preview.UnavailableReason ?? "There are no available exercises for this selection."; return; }
            if (preview.ActualCount < count && !await DisplayAlertAsync("A shorter session", $"There are {preview.ActualCount} available exercise families. Start with these?", "Start", "Back")) return;
            await vm.Start(count); started = true;
        });
        if (success && started && vm.CurrentSession is not null && !vm.Busy) await Navigation.PushAsync(new SessionPage(vm));
    }
    private async void OpenClicked(object? sender, EventArgs e)
    {
        if (sender is Button { CommandParameter: SessionResource session } && await vm.Run(() => vm.Open(session.Id))) await Navigation.PushAsync(new SessionPage(vm));
    }
}
