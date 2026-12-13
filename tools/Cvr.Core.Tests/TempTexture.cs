using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.UnrealTypes;
using Xunit;

namespace Cvr.Core.Tests;

public class TempTexture
{
    [Fact]
    public void Probe()
    {
        var lines = new List<string>();

        foreach (string name in new[] { "TEX_EnemySpawn", "TEX_DeathSigil" })
        {
            string? path = Directory
                .EnumerateFiles(@"C:\Users\User\Documents\CVR\Content", name + ".uasset", SearchOption.AllDirectories)
                .FirstOrDefault();

            if (path is null)
            {
                lines.Add($"{name}: no package");
                continue;
            }

            byte[] bytes = File.ReadAllBytes(path);
            lines.Add($"{name}: {Path.GetRelativePath(@"C:\Users\User\Documents\CVR", path)} {bytes.Length} bytes");

            var package = new UAsset(path, EngineVersion.VER_UE5_4, null, CustomSerializationFlags.None);

            foreach (NormalExport export in package.Exports.OfType<NormalExport>())
            {
                foreach (PropertyData property in export.Data ?? new List<PropertyData>())
                {
                    string field = property.Name.ToString();

                    if (!field.Contains("Format") && !field.Contains("Size") && !field.Contains("Compression") && !field.Contains("Oodle")) continue;

                    string text = property switch
                    {
                        BytePropertyData y => y.Value.ToString(),
                        IntPropertyData i => i.Value.ToString(),
                        NamePropertyData n => n.Value.ToString(),
                        ArrayPropertyData a => $"{a.Value.Length} items",
                        _ => property.GetType().Name,
                    };

                    lines.Add($"   {field} = {text}");
                }
            }

            foreach (var entry in package.Imports.Select(import => import.ObjectName.ToString()).Where(name => name.Contains("Oodle") || name.Contains("PNG")))
            {
                lines.Add("   import " + entry);
            }
        }

        Assert.Fail(string.Join("\n", lines));
    }
}
