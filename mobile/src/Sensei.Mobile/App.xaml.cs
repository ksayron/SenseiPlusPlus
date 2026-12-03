using Sensei.Mobile.Core;
namespace Sensei.Mobile;
public partial class App : Application
{
    private readonly IServiceProvider services;
    public App(IServiceProvider services)
    {
        InitializeComponent(); this.services = services;
        UserAppTheme = Preferences.Default.Get("appearance", "light") == "dark" ? AppTheme.Dark : AppTheme.Light;
        ApplyTheme(UserAppTheme == AppTheme.Dark);
    }
    public void ApplyTheme(bool dark)
    {
        UserAppTheme = dark ? AppTheme.Dark : AppTheme.Light;
        Preferences.Default.Set("appearance", dark ? "dark" : "light");
        var palette = new Dictionary<string, string>
        {
            ["Canvas"] = dark ? "#121c2d" : "#eef3fa", ["Card"] = dark ? "#1c2940" : "#ffffff",
            ["Ink"] = dark ? "#e3ebf8" : "#253b59", ["MutedInk"] = dark ? "#b0c0d9" : "#52657f",
            ["Primary"] = dark ? "#97b8ff" : "#315fc4", ["PrimaryInk"] = dark ? "#162846" : "#ffffff",
            ["Soft"] = dark ? "#283954" : "#e3eaf5", ["Outline"] = dark ? "#3c506d" : "#d9e2ef",
            ["Guidance"] = dark ? "#383229" : "#fff3de", ["GuidanceInk"] = dark ? "#ebd5b0" : "#725a33",
            ["ErrorInk"] = dark ? "#ffc4b9" : "#a73229", ["Nav"] = dark ? "#0d1524" : "#253b59"
        };
        foreach (var (key, value) in palette) Resources[key] = Color.FromArgb(value);
    }
    protected override Window CreateWindow(IActivationState? activationState) => new(services.GetRequiredService<AppShell>());
}
