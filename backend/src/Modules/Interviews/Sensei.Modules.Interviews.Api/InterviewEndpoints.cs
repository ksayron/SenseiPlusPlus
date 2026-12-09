using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using System.Security.Cryptography;
using Sensei.BuildingBlocks.Api;
using Sensei.BuildingBlocks.Application;
using Sensei.Modules.Interviews.Application;
using Sensei.Modules.Interviews.Domain;

namespace Sensei.Modules.Interviews.Api;

public sealed record JoinRequest(Guid SessionId, string Invitation);
public sealed record SpeakRequest(Guid QuestionId);
public sealed class InterviewEndpoint;

public static class InterviewEndpoints
{
    public static IEndpointRouteBuilder MapInterviewEndpoints(this IEndpointRouteBuilder app)
    {
        var owner = app.MapGroup("/api/v1/interviews").WithTags("Mock interviews").WithMetadata(new InterviewEndpoint()).RequireAuthorization().AddEndpointFilter<InterviewErrorFilter>()
            .AddEndpointFilter(async (context, next) =>
            {
                var http = context.HttpContext;
                if (http.GetEndpoint()?.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName != "GetInterviewAccess")
                    await http.RequestServices.GetRequiredService<IInterviewAccountAccess>().OwnerIsInterviewerAsync(http.OwnerId(), http.RequestAborted);
                return await next(context);
            });
        owner.MapGet("/access", async (ICurrentOwner current, IInterviewAccountAccess access, CancellationToken ct) => Results.Ok(new { canConduct = await access.CanConductAsync(current.Id, ct) })).WithName("GetInterviewAccess");
        owner.MapGet("/", async (ICurrentOwner current, InterviewService service, CancellationToken ct) => Results.Ok(new { items = await service.ListAsync(current.Id, ct) })).WithName("ListInterviews");
        owner.MapGet("/runtimes", async (IInterviewRuntimeHealth health, CancellationToken ct) => Results.Ok(await health.CheckAsync(ct))).WithName("GetInterviewRuntimes");
        owner.MapPost("/", async (InterviewSetup request, ICurrentOwner current, InterviewService service, HttpContext context, CancellationToken ct) =>
        {
            var result = await service.CreateAsync(current.Id, request, ct);
            return HttpContract.CreatedVersioned(context.Response, $"/api/v1/interviews/{result.Id}", result, result.Version);
        }).WithName("CreateInterview");
        owner.MapGet("/{id:guid}", async (Guid id, ICurrentOwner current, InterviewService service, HttpContext context, CancellationToken ct) => Versioned(context, await service.GetAsync(current.Id, id, ct))).WithName("GetInterview");
        owner.MapGet("/{id:guid}/recommendations", async (Guid id, ICurrentOwner current, InterviewService service, IInterviewLearningResources resources, CancellationToken ct) =>
        {
            var s = await service.OwnedAsync(current.Id, id, ct);
            if (s.OwnerIsInterviewer) throw new UnauthorizedAccessException("Learning recommendations belong to Personal interviews.");
            if (s.Status != InterviewStatus.Completed) throw new InvalidOperationException("Recommendations follow the completed review.");
            var topics = s.Feedback.Where(f => f.Score is null or < 3).Select(f => s.Questions.Single(q => q.Id == f.QuestionId).Topic).Distinct().ToArray();
            return Results.Ok(new { items = await resources.FindAsync(topics, ct) });
        }).WithName("GetInterviewLearningRecommendations");
        owner.MapPost("/{id:guid}/invite", async (Guid id, ICurrentOwner current, InterviewService service, HttpContext context, CancellationToken ct) => Results.Ok(await service.InviteAsync(current.Id, id, HttpContract.RequireVersion(context.Request), ct))).WithName("InviteInterviewer");
        owner.MapPost("/{id:guid}/revoke", async (Guid id, ICurrentOwner current, InterviewService service, HttpContext context, CancellationToken ct) =>
        { await service.RevokeAsync(current.Id, id, HttpContract.RequireVersion(context.Request), ct); return Results.NoContent(); }).WithName("RevokeInterviewer");
        owner.MapDelete("/{id:guid}", async (Guid id, ICurrentOwner current, InterviewService service, HttpContext context, CancellationToken ct) =>
        { await service.DeleteAsync(current.Id, id, HttpContract.RequireVersion(context.Request), ct); return Results.NoContent(); }).WithName("DeleteInterview");
        owner.MapPost("/{id:guid}/speak", async (Guid id, SpeakRequest request, ICurrentOwner current, InterviewService service, ISpeechSynthesizer speech, CancellationToken ct) =>
        {
            var s = await service.OwnedAsync(current.Id, id, ct); s.RequireActive();
            if (s.OwnerIsInterviewer) throw new UnauthorizedAccessException("Question speech belongs to Personal interviews.");
            var q = s.Questions.SingleOrDefault(q => q.Id == request.QuestionId) ?? throw new ArgumentException("Unknown question.");
            var audio = await speech.SynthesizeAsync(q.Prompt, s.Language, ct); return Results.Bytes(audio.Bytes, audio.ContentType);
        }).WithName("SpeakInterviewQuestion");
        owner.MapPost("/{id:guid}/{action}", async (Guid id, string action, InterviewAction request, ICurrentOwner current, InterviewService service, HttpContext context, CancellationToken ct) =>
            Versioned(context, await service.CommandAsync(current.Id, id, HttpContract.RequireVersion(context.Request), action, request, ct))).WithName("InterviewCommand");

        // These capability endpoints still use the existing antiforgery contract; cookies never grant interviewer access.
        var guest = app.MapGroup("/api/v1/interview-guest").WithTags("Guest interview room").WithMetadata(new InterviewEndpoint()).AllowAnonymous().AddEndpointFilter<InterviewErrorFilter>();
        guest.MapPost("/join", async (JoinRequest request, InterviewService service, CancellationToken ct) => Results.Ok(await service.JoinAsync(request.SessionId, request.Invitation, ct))).WithName("JoinGuestInterview");
        guest.MapGet("/{id:guid}", async (Guid id, HttpContext context, InterviewService service, CancellationToken ct) => Versioned(context, await service.GuestViewAsync(id, GuestToken(context), ct))).WithName("GetGuestInterview");
        guest.MapPost("/{id:guid}/{action}", async (Guid id, string action, InterviewAction request, HttpContext context, InterviewService service, CancellationToken ct) =>
            Versioned(context, await service.GuestCommandAsync(id, GuestToken(context), HttpContract.RequireVersion(context.Request), action, request, ct))).WithName("GuestInterviewCommand");

        // Dedicated canonical PCM transport. Does not pass through the buffered JSON-body API middleware.
        app.MapPost("/media/v1/interviews/{id:guid}/audio", AudioAsync).WithMetadata(new InterviewEndpoint()).AllowAnonymous().AddEndpointFilter<InterviewErrorFilter>().WithName("TranscribeInterviewAudio");
        app.MapHub<InterviewHub>("/realtime/interviews").WithMetadata(new InterviewEndpoint());
        return app;
    }
    private static IResult Versioned(HttpContext context, InterviewView value) => HttpContract.OkVersioned(context.Response, value, value.Version);
    private static string GuestToken(HttpContext context) => context.Request.Headers["X-Interview-Guest"].ToString();
    private static async Task<IResult> AudioAsync(Guid id, HttpContext context, InterviewService service, ISpeechTranscriber transcriber, IAntiforgery antiforgery, CancellationToken ct)
    {
        try { await antiforgery.ValidateRequestAsync(context); }
        catch (AntiforgeryValidationException) { return Results.Problem(statusCode: 400, title: "Refresh your security token", extensions: new Dictionary<string, object?> { ["code"] = "antiforgery_failed" }); }
        var guest = GuestToken(context);
        var s = guest.Length > 0 ? await service.GuestAsync(id, guest, ct) : await service.OwnedAsync(context.OwnerId(), id, ct);
        context.Response.Headers.CacheControl = "no-store";
        if (!Guid.TryParse(context.Request.Headers["X-Interview-Question"], out var question) ||
            !Guid.TryParse(context.Request.Headers["X-Operation-Id"], out var operation) || operation == Guid.Empty) throw new ArgumentException("A current question and operation ID are required.");
        if (context.Request.ContentType != "audio/wav") return Results.StatusCode(415);
        var size = context.Features.Get<IHttpMaxRequestBodySizeFeature>(); if (size is { IsReadOnly: false }) size.MaxRequestBodySize = 512044;
        using var body = new MemoryStream(); var buffer = new byte[8192];
        while (true) { var n = await context.Request.Body.ReadAsync(buffer, ct); if (n == 0) break; if (body.Length + n > 512044) return Results.StatusCode(413); body.Write(buffer, 0, n); }
        var bytes = body.ToArray(); var digest = Convert.ToHexString(SHA256.HashData(bytes));
        var replay = s.Receipts.SingleOrDefault(r => r.OperationId == operation);
        if (replay is not null)
        {
            if (replay.AudioDigest != digest || replay.QuestionId != question || replay.Guest != (guest.Length > 0) || replay.Action != "turn") throw new InvalidOperationException("Operation ID was reused with different audio.");
            return Versioned(context, InterviewViews.Map(s, guest.Length > 0));
        }
        s.RequireActive();
        if (s.ActiveQuestionId != question) throw new InvalidOperationException("This audio belongs to an older question.");
        var text = await transcriber.TranscribeAsync(bytes, s.Language, ct);
        // Transcription can take time. The command rechecks the version and active question before persisting.
        var action = new InterviewAction(operation, question, text, digest);
        var result = guest.Length > 0 ? await service.GuestCommandAsync(id, guest, s.Version, "turn", action, ct) : await service.CommandAsync(context.OwnerId(), id, s.Version, "turn", action, ct);
        return Versioned(context, result);
    }
}

public sealed class InterviewErrorFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        try { return await next(context); }
        catch (UnauthorizedAccessException) { return HttpContract.Problem(context.HttpContext, "interview_access_denied", 403, "Interview access unavailable", "Check your Work role or ask the host for a new invitation if the interview is still active."); }
        catch (InterviewVersionException) { return HttpContract.Problem(context.HttpContext, "precondition_failed", 412, "Interview changed", "Reload the interview and retry."); }
        catch (InterviewModelUnavailableException) { return HttpContract.Problem(context.HttpContext, "interview_model_unavailable", 503, "Local model unavailable", "Start the local interview runtimes, then retry or type your answer."); }
        catch (OperationCanceledException) when (!context.HttpContext.RequestAborted.IsCancellationRequested) { return HttpContract.Problem(context.HttpContext, "interview_model_timeout", 503, "Local model timed out", "Retry with the local runtime running."); }
    }
}
