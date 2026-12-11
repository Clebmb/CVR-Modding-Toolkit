namespace Cvr.Core.Formats;

/// <summary>A layout cannot be written because the format cannot hold one of its values.</summary>
public sealed class LayoutWriteException : Exception
{
    public LayoutWriteException(int roomIndex, string message) : base(message)
    {
        RoomIndex = roomIndex;
    }

    /// <summary>Index of the room in the layout that cannot be written.</summary>
    public int RoomIndex { get; }
}
