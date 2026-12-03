namespace Sensei.BuildingBlocks.Api;

/// <summary>Server policies shared by API modules; authentication and role storage belong to the host.</summary>
public static class StaffPolicies
{
    public const string Content = "StaffContent";
    public const string Administration = "StaffAdministration";
}
