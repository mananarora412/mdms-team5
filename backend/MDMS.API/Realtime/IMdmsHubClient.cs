using MDMS.Application.Events;

namespace MDMS.API.Realtime;

/// <summary>
/// Strongly typed client contract for <see cref="MdmsHub"/>.
/// </summary>
public interface IMdmsHubClient
{
    Task Invalidate(SignalRInvalidationMessage message);
}
