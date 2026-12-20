namespace Sensei.PracticeLab;

static class AssemblyMission
{
    // Transparent exchange is optional. No pre-wired routes are sent to the player.
    public static readonly Mission Blueprint = Catalogue.Default with
    {
        Id = "assembly",
        Title = "С нуля: надёжная доставка",
        Brief = "Доставьте 20 операций. Каждый возврат должен попасть в базу один раз, уведомление — в почту. Потребитель может перезапуститься. Обменник необязателен.",
        Category = "RabbitMQ · Конструктор",
        Nodes = [.. Catalogue.Default.Nodes, new("relay", "Обменник", "broker", 228, 24, "#a5b4ca", true, "relay")],
        Ports = [.. Catalogue.Default.Ports.Select(p => p with { To = "" }), new("relay","out","Пересылка",50,"","forward")],
        Rules = [],
        Seed = 84,
        GradeSeedOffsets = [5, 23, 42]
    };

    public static IResult Check(RunInput input)
    {
        var mission = Blueprint;
        if (input.MissionId != mission.Id || input.Revision != mission.Revision ||
            !Simulation.IsValid(input.Solution, mission)) return Results.BadRequest();
        var primary = Simulation.Run(input.Solution!,mission.Seed,false,mission);
        if (!input.Grade) return Results.Ok(primary);
        var series = Simulation.Run(input.Solution!,mission.Seed,true,mission);
        return Results.Ok(primary with { Passed = series.Passed,
            Cases = series.Cases.Select((c,i) => c with { Seed = i+1 }).ToArray() });
    }
}
