using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using OpenIddict.Client.SystemIntegration;

namespace Sensei.Mobile;

[Activity(NoHistory = true, LaunchMode = LaunchMode.SingleTop, Exported = true)]
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable], DataScheme = "com.senseiplusplus.mobile")]
public sealed class CallbackActivity : Activity
{
    protected override async void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        try
        {
            if (Intent is not { } intent || intent.Data is not { } data || data.Scheme != "com.senseiplusplus.mobile" || data.Path != "/oauth/callback") return;
            var provider = IPlatformApplication.Current?.Services;
            if (provider is not null) await provider.GetRequiredService<OpenIddictClientSystemIntegrationService>().HandleCustomTabsIntentAsync(intent);
        }
        catch (Exception)
        {
            // Reject unsolicited callbacks without crashing or logging authorization codes.
        }
        finally { Finish(); }
    }
}
