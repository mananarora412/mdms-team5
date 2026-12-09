namespace MDMS.API.Realtime;

/// <summary>
/// Server-assigned SignalR group names derived strictly from authenticated backend identity and scope.
/// </summary>
public static class MdmsHubGroups
{
    public const string EnterpriseAdmin = "role:EnterpriseAdmin";

    public static string Zone(int zoneId) => $"zone:{zoneId}";

    public static string User(int userId) => $"user:{userId}";
}
