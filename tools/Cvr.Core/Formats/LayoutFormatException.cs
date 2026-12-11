namespace Cvr.Core.Formats;

/// <summary>A file does not follow the run layout format, or is cut short.</summary>
public sealed class LayoutFormatException : Exception
{
    public LayoutFormatException(int offset, string message) : base(message)
    {
        Offset = offset;
    }

    /// <summary>Byte offset the problem starts at.</summary>
    public int Offset { get; }
}
