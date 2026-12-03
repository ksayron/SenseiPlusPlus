namespace Sensei.BuildingBlocks.Api;

/// <summary>Opt-in bearer access for the native learning client. All other routes retain cookie authentication.</summary>
public sealed record MobileEndpoint(string Scope);
