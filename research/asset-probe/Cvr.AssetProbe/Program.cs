using System.Text;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.UnrealTypes;
using UAssetAPI.PropertyTypes.Objects;

if (args.Length < 1)
{
    Console.Error.WriteLine("usage: dotnet run -- <package.uasset> [--grep text]");
    return 2;
}

string path = args[0];
string? grep = args.Length > 2 && args[1] == "--grep" ? args[2] : null;
string FullPath = Path.GetFullPath(path);

Console.WriteLine($"file      : {FullPath}");
Console.WriteLine($"bytes     : {new FileInfo(FullPath).Length}");

UAsset asset;
try
{
    asset = new UAsset(FullPath, EngineVersion.VER_UE5_4, null, CustomSerializationFlags.None);
}
catch (Exception ex)
{
    Console.WriteLine($"PARSE FAILED: {ex.GetType().Name}: {ex.Message}");
    return 1;
}

Console.WriteLine($"version   : {asset.ObjectVersion} / UE5 {asset.ObjectVersionUE5}");
Console.WriteLine($"unversioned properties: {asset.HasUnversionedProperties}");
Console.WriteLine($"names     : {asset.GetNameMapIndexList().Count}");
Console.WriteLine($"imports   : {asset.Imports.Count}");
Console.WriteLine($"exports   : {asset.Exports.Count}");

Console.WriteLine();
Console.WriteLine("--- imports ---");
foreach (var imp in asset.Imports)
{
    string cls = imp.ClassName?.ToString() ?? "?";
    string name = imp.ObjectName?.ToString() ?? "?";
    if (grep is not null && !name.Contains(grep, StringComparison.OrdinalIgnoreCase) && !cls.Contains(grep, StringComparison.OrdinalIgnoreCase))
        continue;
    Console.WriteLine($"{imp.OuterIndex,-6} {cls,-26} {name}");
}

Console.WriteLine();
Console.WriteLine("--- exports ---");
foreach (var exp in asset.Exports)
{
    Console.WriteLine($"{exp.OuterIndex,-6} {exp.GetExportClassType().ToString(),-26} {exp.ObjectName} ({exp.SerialSize} bytes)");
}

Console.WriteLine();
Console.WriteLine("--- default object properties ---");
foreach (var exp in asset.Exports)
{
    if (exp is not NormalExport ne || ne.Data is null || ne.Data.Count == 0) continue;
    Console.WriteLine($"[{ne.ObjectName}]");
    foreach (var p in ne.Data)
    {
        string shown = p switch
        {
            StrPropertyData s => $"\"{s.Value}\"",
            NamePropertyData n => n.Value?.ToString() ?? "",
            BoolPropertyData b => b.Value.ToString(),
            IntPropertyData i => i.Value.ToString(),
            ArrayPropertyData a => $"{a.Value.Length} items",
            _ => "",
        };
        if (shown.Length > 0) Console.WriteLine($"  {p.Name} = {shown}");
    }
}

Console.WriteLine();
Console.WriteLine("--- string constants in export data ---");
var bytes = File.ReadAllBytes(FullPath);
var seen = new HashSet<string>();
foreach (var exp in asset.Exports)
{
    if (exp.SerialSize <= 4) continue;
    int start = (int)exp.SerialOffset;
    int length = (int)Math.Min(exp.SerialSize, bytes.Length - start);
    string text = Encoding.Latin1.GetString(bytes, start, length);
    foreach (var s in ExtractStrings(text, 4))
    {
        if (grep is not null && !s.Contains(grep, StringComparison.OrdinalIgnoreCase)) continue;
        if (!seen.Add(s)) continue;
        Console.WriteLine($"[{exp.ObjectName}] {s}");
    }
}

return 0;

static IEnumerable<string> ExtractStrings(string text, int min)
{
    var sb = new StringBuilder();
    foreach (char c in text)
    {
        if (c >= 0x20 && c < 0x7f) sb.Append(c);
        else
        {
            if (sb.Length >= min) yield return sb.ToString();
            sb.Clear();
        }
    }
    if (sb.Length >= min) yield return sb.ToString();
}
