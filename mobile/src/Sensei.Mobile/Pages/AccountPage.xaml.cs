using Sensei.Mobile.Core;
namespace Sensei.Mobile.Pages;
public partial class AccountPage : ContentPage
{
    private readonly WorkspaceViewModel vm;
    private CancellationTokenSource? signIn;
    public AccountPage(WorkspaceViewModel vm) { InitializeComponent(); this.vm = vm; BindingContext = vm; NightSwitch.IsToggled = Preferences.Default.Get("appearance", "light") == "dark"; }
    protected override void OnAppearing() { base.OnAppearing(); vm.NotifyAccount(); }
    private async void SignInClicked(object? sender, EventArgs e)
    {
        signIn?.Dispose(); signIn = new CancellationTokenSource();
        if (await vm.Run(() => vm.Authentication.SignIn(signIn.Token)))
        {
            vm.Topics = []; vm.Sessions = []; vm.CurrentSession = null; vm.Material = null;
            vm.SelectedConcept = null; vm.SelectedTopicName = "Mixed practice";
            await Shell.Current.GoToAsync("//learn");
        }
    }
    private void CancelClicked(object? sender, EventArgs e) => signIn?.Cancel();
    private async void CheckClicked(object? sender, EventArgs e) => await vm.Run(async () => { await vm.Authentication.LoadAccount(CancellationToken.None); vm.Message = "Connected. Your account is up to date."; });
    private void ThemeToggled(object? sender, ToggledEventArgs e) { if (Application.Current is App app) app.ApplyTheme(e.Value); }
    private async void RetryClicked(object? sender, EventArgs e) => await vm.Run(vm.RetryPending);
    private async void SignOutClicked(object? sender, EventArgs e)
    {
        if (!await DisplayAlertAsync("Sign out?", $"{vm.UnsavedCount} device drafts and {vm.PendingCount} pending requests will stay on this device for their original account.", "Sign out", "Stay")) return;
        if (!await vm.Run(() => vm.Authentication.SignOut(true)) && await DisplayAlertAsync("Could not revoke the connection", "You can sign out on this device now and revoke the connection later from the web app.", "Sign out locally", "Stay")) await vm.Run(() => vm.Authentication.SignOut(false));
        if (vm.Authentication.Current is null) { vm.Topics = []; vm.Sessions = []; vm.CurrentSession = null; vm.Material = null; await Shell.Current.GoToAsync("//learn"); }
    }
}
