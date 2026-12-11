namespace Cvr.Core.Model;

/// <summary>The two room name shapes in use: <c>&lt;AREA&gt;_&lt;index&gt;</c> and <c>Transition.&lt;n&gt;</c>.</summary>
public static class RoomNames
{
    /// <summary>Area code used for transition rooms, which belong to no area.</summary>
    public const string Transition = "Transition";

    /// <summary>Area of a room name: the part before the underscore, or <c>Transition</c>.</summary>
    public static string AreaOf(string roomName)
    {
        ArgumentNullException.ThrowIfNull(roomName);

        if (roomName.StartsWith(Transition, StringComparison.Ordinal)) return Transition;

        int separator = roomName.IndexOf('_', StringComparison.Ordinal);
        return separator > 0 ? roomName[..separator] : roomName;
    }
}
