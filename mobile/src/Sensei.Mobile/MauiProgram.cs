using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using OpenIddict.Client;
using OpenIddict.Client.SystemIntegration;
using Sensei.Mobile.Core;
using Sensei.Mobile.Pages;
using Sensei.Mobile.Services;
namespace Sensei.Mobile;
public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder().UseMauiApp<App>().ConfigureFonts(fonts =>
        {
            fonts.AddFont("PlusJakartaSans.ttf", "Jakarta");
            fonts.AddFont("DMMono-Regular.ttf", "DMMono");
        });
        builder.Services.AddSingleton(new HttpClient(new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false })
            { BaseAddress = ClientSettings.Origin, Timeout = TimeSpan.FromSeconds(30) });
        builder.Services.AddSingleton<IHostEnvironment>(new HostingEnvironment { ApplicationName = typeof(MauiProgram).Assembly.GetName().Name! });
        builder.Services.AddSingleton<IHostApplicationLifetime, MauiHostLifetime>();
        builder.Services.AddOpenIddict().AddClient(o =>
        {
            o.AllowAuthorizationCodeFlow().AllowRefreshTokenFlow().DisableTokenStorage().AddEphemeralEncryptionKey().AddEphemeralSigningKey();
            o.UseSystemNetHttp().SetHttpResiliencePipeline(_ => { });
            o.SetClientUri(new Uri("com.senseiplusplus.mobile:/"));
            o.UseSystemIntegration();
            o.AddRegistration(new OpenIddictClientRegistration
            {
                RegistrationId = "sensei", Issuer = ClientSettings.Origin, ClientId = ClientSettings.ClientId,
                RedirectUri = new Uri(ClientSettings.Callback),
                Scopes = { "openid", "profile", "offline_access", "account:read", "learning:read", "learning:practice" }
            });
        });
        builder.Services.AddSingleton<IMauiInitializeService>(p => new MauiHostedServiceAdapter(ActivatorUtilities.CreateInstance<OpenIddictClientSystemIntegrationActivationHandler>(p)));
        builder.Services.AddSingleton<IMauiInitializeService>(p => new MauiHostedServiceAdapter(ActivatorUtilities.CreateInstance<OpenIddictClientSystemIntegrationHttpListener>(p)));
        builder.Services.AddSingleton<IMauiInitializeService>(p => new MauiHostedServiceAdapter(ActivatorUtilities.CreateInstance<OpenIddictClientSystemIntegrationPipeListener>(p)));
        builder.Services.AddSingleton<ICredentialStore, ProtectedCredentialStore>();
        builder.Services.AddSingleton<IBrowserAuthentication, BrowserAuthentication>();
        builder.Services.AddSingleton<SessionManager>(); builder.Services.AddSingleton<LearningApi>();
        builder.Services.AddSingleton(_ => new LocalWorkStore(Path.Combine(FileSystem.AppDataDirectory, "learning-recovery-v1.sqlite")));
        builder.Services.AddSingleton<DurableLearning>(); builder.Services.AddSingleton<WorkspaceViewModel>();
        builder.Services.AddSingleton<LearnPage>(); builder.Services.AddSingleton<PracticePage>(); builder.Services.AddSingleton<AccountPage>();
        builder.Services.AddSingleton<AppShell>();
        return builder.Build();
    }
}
