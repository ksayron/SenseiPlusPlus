namespace Sensei.BuildingBlocks.Application;

public interface IStaffAudit
{
    Task Record(string action, string targetType, Guid targetId, string target, string details, CancellationToken ct);
}
