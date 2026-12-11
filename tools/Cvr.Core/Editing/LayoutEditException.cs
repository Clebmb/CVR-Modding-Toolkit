namespace Cvr.Core.Editing;

/// <summary>An edit that cannot be made, with a message that says why.</summary>
public sealed class LayoutEditException : Exception
{
    public LayoutEditException(string message)
        : base(message)
    {
    }
}
