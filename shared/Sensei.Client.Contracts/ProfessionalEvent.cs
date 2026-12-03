namespace Sensei.Client.Contracts;

public sealed record AgentProfile(Guid OwnerId, string DisplayName);
public sealed record AgentConcept(Guid Id, string Name);
