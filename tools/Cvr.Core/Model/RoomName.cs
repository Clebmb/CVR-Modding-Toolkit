using System.Globalization;
using Cvr.Core.Content;

namespace Cvr.Core.Model;

/// <summary>Which shape a room name has.</summary>
public enum RoomNameKind
{
    /// <summary><c>&lt;AREA&gt;_&lt;index&gt;</c>, for example <c>DAC_007</c>.</summary>
    Area,

    /// <summary><c>Transition.&lt;n&gt;</c>, for example <c>Transition.5</c>.</summary>
    Transition,

    /// <summary>The bare name <c>Transition</c>, the master transition room.</summary>
    BareTransition,
}

/// <summary>
/// A room name, parsed. This is the only place that knows the grammar, and every
/// path that reads or writes a name uses it: the project JSON, the JSON to
/// <c>.cvr</c> conversion, and the index allocation.
/// </summary>
public sealed record RoomName(RoomNameKind Kind, string Area, int Index)
{
    /// <summary>Area room indexes are three digits, so 999 is the last one.</summary>
    public const int MaxIndex = 999;

    /// <summary>Area room indexes are written with three digits.</summary>
    public const int IndexDigits = 3;

    /// <summary>The name as the game and the Map Builder spell it.</summary>
    public string Text => Kind switch
    {
        RoomNameKind.Area => $"{Area}_{Index.ToString("D3", CultureInfo.InvariantCulture)}",
        RoomNameKind.Transition => $"{AreaRegistry.Transition}.{Index.ToString(CultureInfo.InvariantCulture)}",
        _ => AreaRegistry.Transition,
    };

    public override string ToString() => Text;

    public static RoomName ForArea(string area, int index)
    {
        if (index is < 0 or > MaxIndex) throw new ArgumentOutOfRangeException(nameof(index), index, $"Area room indexes run from 0 to {MaxIndex}.");

        return new RoomName(RoomNameKind.Area, area, index);
    }

    public static RoomName ForTransition(int index)
    {
        if (index is < 1 or > MaxIndex) throw new ArgumentOutOfRangeException(nameof(index), index, $"Transition indexes run from 1 to {MaxIndex}.");

        return new RoomName(RoomNameKind.Transition, AreaRegistry.Transition, index);
    }

    public static RoomName Bare => new(RoomNameKind.BareTransition, AreaRegistry.Transition, 0);

    /// <summary>
    /// Parses a name. On failure <paramref name="problem"/> says what is wrong, in
    /// words a person can act on, and <paramref name="problem"/> never repeats the
    /// name: the caller has it.
    /// </summary>
    public static bool TryParse(string? text, AreaRegistry registry, out RoomName? name, out string? problem)
    {
        ArgumentNullException.ThrowIfNull(registry);

        name = null;
        problem = null;

        if (string.IsNullOrEmpty(text))
        {
            problem = "the name is empty";
            return false;
        }

        if (string.Equals(text, AreaRegistry.Transition, StringComparison.Ordinal))
        {
            name = Bare;
            return true;
        }

        string transitionPrefix = AreaRegistry.Transition + ".";
        if (text.StartsWith(transitionPrefix, StringComparison.Ordinal))
        {
            string digits = text[transitionPrefix.Length..];

            if (!TryReadIndex(digits, out int transitionIndex, out problem)) return false;

            if (transitionIndex == 0)
            {
                problem = "a transition index of 0 is written as the bare name 'Transition'";
                return false;
            }

            name = ForTransition(transitionIndex);
            return true;
        }

        int separator = text.IndexOf('_', StringComparison.Ordinal);
        if (separator < 0)
        {
            problem = "expected <AREA>_<index> like 'DAC_007', or 'Transition' or 'Transition.<n>'";
            return false;
        }

        string area = text[..separator];
        string indexText = text[(separator + 1)..];

        if (area.Length != 3 || !area.All(character => character is >= 'A' and <= 'Z'))
        {
            problem = $"the area code '{area}' must be three capital letters";
            return false;
        }

        if (!registry.Contains(area))
        {
            problem = $"the area code '{area}' is not in the area list";
            return false;
        }

        if (indexText.Length != IndexDigits || !indexText.All(character => character is >= '0' and <= '9'))
        {
            problem = $"the index '{indexText}' must be {IndexDigits} digits";
            return false;
        }

        name = ForArea(area, int.Parse(indexText, CultureInfo.InvariantCulture));
        return true;
    }

    private static bool TryReadIndex(string digits, out int index, out string? problem)
    {
        index = 0;
        problem = null;

        if (digits.Length is < 1 or > 3 || !digits.All(character => character is >= '0' and <= '9'))
        {
            problem = $"the transition index '{digits}' must be one to three digits";
            return false;
        }

        if (digits.Length > 1 && digits[0] == '0')
        {
            problem = $"the transition index '{digits}' must not have a leading zero";
            return false;
        }

        index = int.Parse(digits, CultureInfo.InvariantCulture);
        return true;
    }
}
