using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Sensei.BuildingBlocks.Api;
using Sensei.BuildingBlocks.Application;
using Sensei.Modules.Interviews.Application;

namespace Sensei.Modules.Interviews.Api;

public sealed record InterviewConnection(Guid SessionId, Guid? OwnerId, string? GuestToken, Action Abort);
public sealed class InterviewConnections
{
    public ConcurrentDictionary<string, InterviewConnection> Items { get; } = new();
}
public sealed class InterviewHub(InterviewService service, InterviewConnections connections) : Hub
{
    public async Task Join(Guid sessionId, string? guestToken)
    {
        var http = Context.GetHttpContext();
        var origin = http?.Request.Headers.Origin.ToString();
        if (!string.IsNullOrEmpty(origin) && (!Uri.TryCreate(origin, UriKind.Absolute, out var source) || !string.Equals(source.Authority, http!.Request.Host.Value, StringComparison.OrdinalIgnoreCase))) throw new HubException("Use the interview's own origin.");
        Guid? ownerId = null;
        if (!string.IsNullOrEmpty(guestToken)) await service.GuestAsync(sessionId, guestToken, Context.ConnectionAborted);
        else
        {
            ownerId = HttpCurrentOwner.Require(Context.User);
            var session = await service.OwnedAsync(ownerId.Value, sessionId, Context.ConnectionAborted);
            if (!session.GuestAccessAllowed) throw new HubException("Room ended.");
        }
        if (connections.Items.ContainsKey(Context.ConnectionId)) throw new HubException("Already joined.");
        var caller = Context;
        foreach (var old in connections.Items.Where(x => x.Value.SessionId == sessionId && x.Value.OwnerId.HasValue == ownerId.HasValue).ToArray())
        { old.Value.Abort(); connections.Items.TryRemove(old.Key, out _); }
        connections.Items[Context.ConnectionId] = new(sessionId, ownerId, guestToken, caller.Abort);
        await Groups.AddToGroupAsync(Context.ConnectionId, sessionId.ToString());
    }
    public async Task Signal(string kind, string payload)
    {
        if (!connections.Items.TryGetValue(Context.ConnectionId, out var connection) || kind is not ("offer" or "answer" or "ice" or "hangup") || payload.Length > 20000) throw new HubException("Invalid signal.");
        if (connection.GuestToken is { } token) await service.GuestAsync(connection.SessionId, token, Context.ConnectionAborted);
        else { var s = await service.OwnedAsync(connection.OwnerId!.Value, connection.SessionId, Context.ConnectionAborted); if (!s.GuestAccessAllowed) throw new HubException("Room ended."); }
        // Only send to the other role; never reflect signaling or private content to sibling owner tabs.
        foreach (var peer in connections.Items.Where(x => x.Key != Context.ConnectionId && x.Value.SessionId == connection.SessionId && x.Value.OwnerId.HasValue != connection.OwnerId.HasValue))
            await Clients.Client(peer.Key).SendAsync("signal", kind, payload, Context.ConnectionAborted);
    }
    public override Task OnDisconnectedAsync(Exception? exception) { connections.Items.TryRemove(Context.ConnectionId, out _); return base.OnDisconnectedAsync(exception); }
}

internal sealed class InterviewEvents(IHubContext<InterviewHub> hub, InterviewConnections connections, IServiceScopeFactory scopes, Microsoft.Extensions.Logging.ILogger<InterviewEvents> logger) : IInterviewEvents
{
    public async Task ChangedAsync(Guid session, CancellationToken ct)
    {
        await hub.Clients.Group(session.ToString()).SendAsync("changed", session, ct);
        await using var scope = scopes.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<InterviewService>();
        foreach (var item in connections.Items.Where(x => x.Value.SessionId == session && x.Value.GuestToken is not null))
            try { await service.GuestAsync(session, item.Value.GuestToken!, ct); }
            catch (Exception e) when (e is UnauthorizedAccessException or ResourceNotFoundException) { item.Value.Abort(); connections.Items.TryRemove(item.Key, out _); }
                    catch (Exception e) when (e is not OperationCanceledException) { item.Value.Abort(); connections.Items.TryRemove(item.Key, out _); logger.Log(Microsoft.Extensions.Logging.LogLevel.Warning, default, e.GetType().Name, null, static (name, _) => "Interview connection authorization unavailable: " + name); }
    }
}
internal sealed class InterviewConnectionExpiry(InterviewConnections connections, IServiceScopeFactory scopes, Microsoft.Extensions.Logging.ILogger<InterviewConnectionExpiry> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                foreach (var item in connections.Items)
                {
                    await using var scope = scopes.CreateAsyncScope();
                    try
                    {
                        var service = scope.ServiceProvider.GetRequiredService<InterviewService>();
                        if (item.Value.GuestToken is { } token) await service.GuestAsync(item.Value.SessionId, token, stoppingToken);
                        else
                        {
                            var session = await service.OwnedAsync(item.Value.OwnerId!.Value, item.Value.SessionId, stoppingToken);
                            if (!session.GuestAccessAllowed) throw new UnauthorizedAccessException("Room ended.");
                        }
                    }
                    catch (Exception e) when (e is UnauthorizedAccessException or ResourceNotFoundException) { item.Value.Abort(); connections.Items.TryRemove(item.Key, out _); }
                    catch (Exception e) when (e is not OperationCanceledException) { item.Value.Abort(); connections.Items.TryRemove(item.Key, out _); logger.Log(Microsoft.Extensions.Logging.LogLevel.Warning, default, e.GetType().Name, null, static (name, _) => "Interview connection authorization unavailable: " + name); }
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }
}
public static class InterviewRealtimeRegistration
{
    public static IServiceCollection AddInterviewRealtime(this IServiceCollection services)
    {
        services.AddSignalR(options => { options.MaximumReceiveMessageSize = 24 * 1024; options.EnableDetailedErrors = false; });
        return services.AddSingleton<InterviewConnections>().AddSingleton<IInterviewEvents, InterviewEvents>().AddHostedService<InterviewConnectionExpiry>();
    }
}
