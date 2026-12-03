using Sensei.Mobile.Core;
using Sensei.Mobile.Core.Contracts;
namespace Sensei.Mobile.Pages;
public partial class LearnPage : ContentPage
{
    private readonly WorkspaceViewModel vm;
    private bool restored;
    public LearnPage(WorkspaceViewModel vm) { InitializeComponent(); this.vm = vm; BindingContext = vm; }
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await vm.Run(async () =>
        {
            if (!restored) { restored = true; await vm.Authentication.Restore(); }
            if (vm.SignedIn) await vm.RefreshTopics();
        });
    }
    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        var compact = width > height;
        WelcomeEyebrow.IsVisible = WelcomeHeading.IsVisible = WelcomeTagline.IsVisible = !compact;
        RootGrid.Padding = new Thickness(20, compact ? 12 : 24, 20, 0);
    }
    private async void SignInClicked(object? sender, EventArgs e) => await Shell.Current.GoToAsync("//account");
    private async void SearchPressed(object? sender, EventArgs e) => await vm.Run(vm.RefreshTopics);
    private async void RefreshClicked(object? sender, EventArgs e) => await vm.Run(vm.RefreshTopics);
    private async void TopicClicked(object? sender, EventArgs e)
    {
        if (sender is Button { CommandParameter: TopicResource topic }) await Navigation.PushAsync(new TopicPage(vm, topic));
    }
}
