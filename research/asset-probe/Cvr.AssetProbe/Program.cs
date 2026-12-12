using System.Text;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.Kismet;
using UAssetAPI.UnrealTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.PropertyTypes.Objects;
using System.Reflection;

if (args.Length < 2)
{
    Console.Error.WriteLine("usage: dotnet run -- <package.uasset> [--grep text] [--functions] [--actors] [--dump name]");
    return 2;
}

string path = args[0];
string? grep = null;
bool types = false;
bool exports = false;
string? layer = null;
bool functions = false;
bool actors = false;
string? dump = null;

for (int index = 1; index < args.Length; index++)
{
    switch (args[index])
    {
        case "--grep":
            if (index + 1 >= args.Length) return 2;
            grep = args[++index];
            break;
        case "--functions":
            functions = true;
            break;
        case "--actors":
            actors = true;
            break;
        case "--types":
            types = true;
            break;
        case "--exports":
            exports = true;
            break;
        case "--layer":
            if (index + 1 >= args.Length) return 2;
            layer = args[++index];
            break;
        case "--dump":
            if (index + 1 >= args.Length) return 2;
            dump = args[++index];
            break;
        default:
            Console.Error.WriteLine($"unknown option {args[index]}");
            return 2;
    }
}

string fullPath = Path.GetFullPath(path);

Console.WriteLine($"file      : {fullPath}");
Console.WriteLine($"bytes     : {new FileInfo(fullPath).Length}");

UAsset asset;
try
{
    asset = new UAsset(fullPath, EngineVersion.VER_UE5_4, null, CustomSerializationFlags.None);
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

if (layer is not null)
{
    foreach (Export export in asset.Exports)
    {
        if (export.ObjectName.ToString() != layer || export is not NormalExport normal || normal.Data is null) continue;

        Console.WriteLine($"export {export.ObjectName} class={export.GetExportClassType()} size={export.SerialSize} extras={normal.Extras?.Length}");

        foreach (PropertyData property in normal.Data)
        {
            Console.WriteLine($"  {property.Name} : {property.GetType().Name}");

            if (property is ArrayPropertyData array && array.Value.Length > 0)
            {
                Console.WriteLine($"    count={array.Value.Length} item={array.Value[0].GetType().Name}");

                foreach (PropertyData item in array.Value.Take(3))
                {
                    Console.WriteLine($"      {item.Name} {item.GetType().Name}");

                    if (item is StructPropertyData structItem && structItem.Value is not null)
                    {
                        foreach (PropertyData inner in structItem.Value)
                        {
                            string shown = inner switch
                            {
                                ObjectPropertyData o => $"index={o.Value.Index}",
                                IntPropertyData i => $"value={i.Value}",
                                NamePropertyData n => $"name={n.Value}",
                                _ => inner.GetType().Name,
                            };

                            Console.WriteLine($"        cell {inner.Name} {inner.GetType().Name} {shown}");
                        }
                    }

                    foreach (var info in item.GetType().GetProperties())
                    {
                        object? value = null;

                        try { value = info.GetValue(item); } catch { }

                        string text = value switch
                        {
                            null => "null",
                            byte[] raw => $"bytes[{raw.Length}] {Convert.ToHexString(raw.AsSpan(0, Math.Min(16, raw.Length)))}",
                            System.Collections.ICollection collection => $"count={collection.Count}",
                            _ => value.ToString() ?? "",
                        };

                        Console.WriteLine($"        {info.Name} = {text}");
                    }
                }
            }
        }
    }

    return 0;
}

if (exports)
{
    int number = 0;

    foreach (Export export in asset.Exports)
    {
        Console.WriteLine($"{number,3} {export.GetExportClassType(),-28} {export.ObjectName,-32} offset={export.SerialOffset,8} size={export.SerialSize,8}");
        number++;
    }

    return 0;
}

if (types)
{
    foreach (string name in typeof(UAsset).Assembly.GetTypes()
        .Where(type => type.Name.Contains("Texture", StringComparison.OrdinalIgnoreCase)
            || type.Name.Contains("Mip", StringComparison.OrdinalIgnoreCase)
            || type.Name.Contains("Tile", StringComparison.OrdinalIgnoreCase))
        .Select(type => type.FullName ?? type.Name)
        .OrderBy(name => name, StringComparer.Ordinal))
    {
        Console.WriteLine(name);
    }

    return 0;
}

if (actors)
{
    Console.WriteLine();
    Console.WriteLine("--- level actors ---");
    int index = 0;

    foreach (Export export in asset.Exports)
    {
        if (export is not NormalExport normal || normal.Data is null) { index++; continue; }

        ObjectPropertyData? root = normal.Data.OfType<ObjectPropertyData>().FirstOrDefault(property => property.Name.ToString() == "RootComponent");
        string cls = export.GetExportClassType().ToString();

        if (root is null)
        {
            index++;
            continue;
        }

        Console.WriteLine($"{index,4} {cls,-34} {export.ObjectName,-30} root={root.Value.Index}");

        // The place of an actor is on its root component, as a location and a rotation.
        if (root.Value.Index > 0 && root.Value.Index <= asset.Exports.Count
            && asset.Exports[root.Value.Index - 1] is NormalExport component
            && component.Data is not null)
        {
            foreach (StructPropertyData structure in component.Data.OfType<StructPropertyData>())
            {
                string values = string.Join(" ", (structure.Value ?? new System.Collections.Generic.List<PropertyData>()).Select(inner => inner switch
                {
                    DoublePropertyData d => $"{inner.Name}={d.Value:0.###}",
                    FloatPropertyData f => $"{inner.Name}={f.Value:0.###}",
                    _ => string.Empty,
                }).Where(text => text.Length > 0));

                if (values.Length > 0)
                {
                    Console.WriteLine($"       {structure.Name}: {values}");
                }
            }
        }

        index++;
    }

    return 0;
}

if (dump is not null)
{
    // The serializer reads names through the asset, so hand it over first.
    KismetSerializer.asset = asset;

    FunctionExport[] wanted = asset.Exports
        .OfType<FunctionExport>()
        .Where(export => export.ObjectName.ToString().Contains(dump, StringComparison.OrdinalIgnoreCase))
        .ToArray();

    Console.WriteLine($"functions matching '{dump}': {wanted.Length}");

    foreach (FunctionExport function in wanted)
    {
        Console.WriteLine();
        Console.WriteLine($"=== {function.ObjectName} ===");

        if (function.ScriptBytecode is null)
        {
            Console.WriteLine($"(no bytecode: {function.ScriptBytecodeSize} raw bytes)");
            continue;
        }

        Newtonsoft.Json.Linq.JArray code = KismetSerializer.SerializeScript(function.ScriptBytecode);
        int index = 0;
        foreach (Newtonsoft.Json.Linq.JToken instruction in code)
            Console.WriteLine($"{index++,4}: {instruction.ToString(Newtonsoft.Json.Formatting.None)}");
    }

    return 0;
}

if (functions)
{
    Console.WriteLine();
    Console.WriteLine("--- functions with bytecode ---");

    foreach (FunctionExport function in asset.Exports.OfType<FunctionExport>().OrderBy(export => export.ObjectName.ToString(), StringComparer.Ordinal))
    {
        string name = function.ObjectName.ToString();

        if (grep is not null && !name.Contains(grep, StringComparison.OrdinalIgnoreCase)) continue;

        Console.WriteLine($"{name,-44} {function.ScriptBytecode?.Length ?? 0,5} instructions");
    }

    return 0;
}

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
    if (grep is not null && !exp.ObjectName.ToString().Contains(grep, StringComparison.OrdinalIgnoreCase) && exp.GetExportClassType().ToString().Contains(grep, StringComparison.OrdinalIgnoreCase) == false)
        continue;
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
var bytes = File.ReadAllBytes(fullPath);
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
