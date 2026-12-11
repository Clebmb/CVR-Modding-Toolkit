using System.Reflection;

namespace Cvr.Server;

/// <summary>The version string of this build, without the build suffix.</summary>
internal static class Toolkit
{
    public static string Version()
    {
        var attribute = typeof(Toolkit).Assembly.GetAttribute<AssemblyInformationalVersionAttribute>();
        string text = attribute?.InformationalVersion ?? "0.0.0";
        int build = text.IndexOf('+', StringComparison.Ordinal);

        return build < 0 ? text : text[..build];
    }

    private static T? GetAttribute<T>(this Assembly assembly)
        where T : Attribute => assembly.GetCustomAttribute<T>();
}
