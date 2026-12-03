namespace Sensei.Modules.Learning.Domain;

public sealed class DeveloperFocus
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid OwnerId { get; init; }
    public string Specialization { get; set; } = "";
    public string Stack { get; set; } = "";
    public string Avatar { get; set; } = "robot";
}
