namespace Cvr.Core.Formats;

using System.Text;

/// <summary>One name a module imports from one DLL.</summary>
public sealed record PeImport(string Library, string Name);

/// <summary>What one executable or DLL imports, and from where.</summary>
public sealed record PeImportReport(string Path, bool Is64Bit, IReadOnlyList<PeImport> Imports)
{
    /// <summary>Every DLL the file imports a name from, in the order the file lists them.</summary>
    public IReadOnlyList<string> Libraries => Imports.Select(item => item.Library).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    /// <summary>One line for the terminal.</summary>
    public string Summary() => $"{System.IO.Path.GetFileName(Path)}: {Libraries.Count} librar(ies), {Imports.Count} import(s)";
}

/// <summary>
/// The import table of a Windows executable or DLL, read from the file with no system
/// call and nothing executed. It says which DLLs a program asks for, and by which names,
/// which is how a linked-in library is told from one shipped as a DLL.
/// </summary>
public static class PeImports
{
    /// <summary>Read one file's import table.</summary>
    public static PeImportReport Read(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        string full = System.IO.Path.GetFullPath(path);

        if (!File.Exists(full))
        {
            throw new FileNotFoundException($"there is no file at '{full}', so nothing was read.", full);
        }

        byte[] bytes = File.ReadAllBytes(full);
        return Read(bytes, full);
    }

    /// <summary>Read one file's import table from the bytes.</summary>
    public static PeImportReport Read(byte[] bytes, string path = "the file")
    {
        ArgumentNullException.ThrowIfNull(bytes);

        string file = string.IsNullOrWhiteSpace(path) ? "the file" : path;

        if (bytes.Length < 64 || bytes[0] != 'M' || bytes[1] != 'Z')
        {
            throw new InvalidDataException($"{System.IO.Path.GetFileName(path)} does not start with MZ, so it is not an executable or a DLL.");
        }

        int header = BitConverter.ToInt32(bytes, 0x3C);

        if (header <= 0 || header + 24 > bytes.Length || bytes[header] != 'P' || bytes[header + 1] != 'E')
        {
            throw new InvalidDataException($"{System.IO.Path.GetFileName(path)} has no PE header where its DOS header says.");
        }

        int coff = header + 4;
        int sections = BitConverter.ToUInt16(bytes, coff + 2);
        int optionalSize = BitConverter.ToUInt16(bytes, coff + 16);
        int optional = coff + 20;
        ushort magic = BitConverter.ToUInt16(bytes, optional);

        if (magic is not (0x10b or 0x20b))
        {
            throw new InvalidDataException($"{System.IO.Path.GetFileName(path)} holds optional header magic 0x{magic:x}, which is not PE32 or PE32+.");
        }

        bool is64 = magic == 0x20b;
        int directories = optional + (is64 ? 112 : 96);
        int importRva = BitConverter.ToInt32(bytes, directories + 8);
        int sectionTable = optional + optionalSize;
        var imports = new List<PeImport>();

        if (importRva == 0)
        {
            return new PeImportReport(file, is64, imports);
        }

        int descriptor = OffsetOf(bytes, importRva, sectionTable, sections);

        for (int guard = 0; guard < 4096; guard++)
        {
            if (descriptor + 20 > bytes.Length) break;

            int nameRva = BitConverter.ToInt32(bytes, descriptor + 12);
            int thunkRva = BitConverter.ToInt32(bytes, descriptor + 16);

            if (nameRva == 0 && thunkRva == 0) break;

            string library = CString(bytes, OffsetOf(bytes, nameRva, sectionTable, sections));

            // The original thunk is absent in some files; the first thunk holds the same names.
            int lookup = BitConverter.ToInt32(bytes, descriptor);
            int thunks = OffsetOf(bytes, lookup != 0 ? lookup : thunkRva, sectionTable, sections);
            int step = is64 ? 8 : 4;
            long high = is64 ? unchecked((long)0x8000000000000000) : 0x80000000L;

            for (int index = 0; index < 65536; index++)
            {
                long value = is64 ? BitConverter.ToInt64(bytes, thunks + (index * step)) : BitConverter.ToUInt32(bytes, thunks + (index * step));

                if (value == 0) break;

                if ((value & high) != 0)
                {
                    imports.Add(new PeImport(library, $"ordinal {value & 0xffff}"));
                    continue;
                }

                int entry = OffsetOf(bytes, (int)(value & 0x7fffffff), sectionTable, sections);
                imports.Add(new PeImport(library, CString(bytes, entry + 2)));
            }

            descriptor += 20;
        }

        return new PeImportReport(file, is64, imports);
    }

    private static int OffsetOf(byte[] bytes, int rva, int sectionTable, int sections)
    {
        for (int index = 0; index < sections; index++)
        {
            int at = sectionTable + (index * 40);
            int virtualSize = BitConverter.ToInt32(bytes, at + 8);
            int virtualAddress = BitConverter.ToInt32(bytes, at + 12);
            int rawSize = BitConverter.ToInt32(bytes, at + 16);
            int rawPointer = BitConverter.ToInt32(bytes, at + 20);
            int size = Math.Max(virtualSize, rawSize);

            if (rva >= virtualAddress && rva < virtualAddress + size)
            {
                return rawPointer + (rva - virtualAddress);
            }
        }

        throw new InvalidDataException($"the file names address 0x{rva:x}, which is not inside any section.");
    }

    private static string CString(byte[] bytes, int at)
    {
        int end = at;

        while (end < bytes.Length && bytes[end] != 0)
        {
            end++;
        }

        return Encoding.ASCII.GetString(bytes, at, end - at);
    }
}
