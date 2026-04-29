namespace SKCheckin.Application.Common;

/// <summary>
/// Authorization policy name constants. Use these instead of magic strings.
/// </summary>
public static class PolicyNames
{
    public const string SuperAdmin = "SuperAdmin";
    public const string OrgOwner = "OrgOwner";
    public const string OrgMember = "OrgMember";
    public const string Scanner = "Scanner";
}

/// <summary>
/// SignalR hub group name helpers.
/// </summary>
public static class HubGroups
{
    public static string Event(Guid eventId) => $"event-{eventId}";
    public static string Dashboard(Guid eventId) => $"dashboard-{eventId}";
}

/// <summary>
/// Authentication scheme constants.
/// </summary>
public static class AuthSchemes
{
    public const string CookiesAndBearer = "Cookies,Bearer";
}
