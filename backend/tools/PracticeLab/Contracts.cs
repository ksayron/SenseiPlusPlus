namespace Sensei.PracticeLab;

record Edge(string From, string Port, string To);
record Rule(string Condition, string Action);
record Solution(Edge[]? Edges, Rule[]? Rules);
record RunInput(Solution? Solution, int Seed, bool Grade, string? MissionId, int? Revision);
record Trace(int Tick, string Id, string OperationType, string Delivery, string From, string To, string Kind, int Rule, string Detail, string Port);
record Trial(int Seed, bool Passed, int Correct);
record Output(bool Passed, int Seed, int Correct, string[] Duplicates, string[] Lost, string[] Wrong, List<Trace> Events, Trial[] Cases);

