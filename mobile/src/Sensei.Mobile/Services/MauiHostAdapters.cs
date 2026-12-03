using Microsoft.Extensions.Hosting;

namespace Sensei.Mobile.Services;

// MAUI does not implement Generic Host lifecycle services required by OpenIddict.
// Adapted from the OpenIddict engineering sample (Apache-2.0); see mobile/README.md.
public sealed class MauiHostLifetime : IHostApplicationLifetime
{
    private readonly CancellationTokenSource stopping = new();
    public CancellationToken ApplicationStarted => new(true);
    public CancellationToken ApplicationStopping => stopping.Token;
    public CancellationToken ApplicationStopped => stopping.Token;
    public void StopApplication() => stopping.Cancel();
}
public sealed class MauiHostedServiceAdapter(IHostedService service) : IMauiInitializeService
{
    public void Initialize(IServiceProvider services) => Task.Run(() => service.StartAsync(CancellationToken.None)).GetAwaiter().GetResult();
}
