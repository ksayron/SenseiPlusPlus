using Sensei.PracticeLab;
using System.Net;
using Microsoft.AspNetCore.Http.Json;

if (args.SequenceEqual(new[] { "--self-test" })) { DemoTests.Run(); return; }
var builder = WebApplication.CreateBuilder();
builder.WebHost.ConfigureKestrel(server => {
    server.Listen(IPAddress.Loopback, 52791);
    server.Limits.MaxRequestBodySize = 16 * 1024;
    server.Limits.MaxConcurrentConnections = 16;
});
builder.Services.Configure<JsonOptions>(o => o.SerializerOptions.MaxDepth = 12);
var app = builder.Build();
var catalogue = new Catalogue(AppContext.BaseDirectory);
app.MapGet("/assembly/mission", () => Results.Ok(AssemblyMission.Blueprint.Public()));
app.MapPost("/assembly/simulate", (RunInput input) => AssemblyMission.Check(input));
app.MapGet("/mission", (string? id) => catalogue.TryGet(id, out var m) ? Results.Ok(m.Public()) : Results.NotFound());
app.MapGet("/health", () => Results.Ok(new { status = "ok", engine = "refund-v1" }));
app.MapPost("/simulate", (RunInput input) => {
    if (!catalogue.TryGet(input.MissionId, out var mission)) return Results.NotFound();
    if (input.Revision is not null && input.Revision != mission.Revision) return Results.Conflict();
    if (!Simulation.IsValid(input.Solution, mission)) return Results.Problem("Недопустимая схема или правило.", statusCode: 400);
    return Results.Ok(Simulation.Run(input.Solution!, input.Seed, input.Grade, mission));
});
app.Run();

