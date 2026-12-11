namespace Cvr.Core.Formats;

/// <summary>A project document is not readable, or not in the shape this version expects.</summary>
public sealed class ProjectFormatException : Exception
{
    public ProjectFormatException(string message) : base(message)
    {
    }
}
