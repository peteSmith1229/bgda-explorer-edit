using System.IO;
using System.Text;

namespace JetBlackEngineLib.Data.Scripting;

/// <summary>A script function: its name and where its code starts (a byte offset into the code).</summary>
public readonly record struct ScriptSymbol(string Name, int Address);

/// <summary>
/// A Dark Alliance level script (script.scr) taken apart into its function table, imports, code and data, and put
/// back together in the layout the game's own compiler writes.
/// <para>
/// The file is 0x60 bytes the game uses while the script runs, then a 0x40-byte header (offsets are relative to
/// it): +0x00 data end, +0x04 0xF1E0 / 0x0103, +0x08 0 / 0x18, +0x0C code offset, +0x10 data offset, +0x14 data end,
/// +0x18 end of the stack (data end + 0x2000), +0x1C -1, +0x20/+0x24 the functions' count and offset, +0x28/+0x2C the
/// imports' count and offset, +0x30..+0x3C (0, code offset) twice. The function table is 0x18-byte {address,
/// name[0x14]} entries sorted by name (the game looks names up by binary search); the import table is {0,
/// name[0x14]} entries bound by name to the engine's functions and called by index. The data holds the global
/// variables (a variable is its data offset), then text, each 32-bit word byte-reversed, NUL-terminated and padded
/// to a word. The stack the script runs on follows the data.
/// </para>
/// <para>
/// Any layout whose header offsets are consistent can be read, including the one WorldExplorer's reward detours
/// write (tables after the stack); <see cref="ToArray"/> always writes the compiler's layout.
/// </para>
/// </summary>
public sealed class ScriptImage
{
    public const int PrefixSize = 0x60;
    public const int HeaderSize = 0x40;
    public const int TableEntrySize = 0x18;

    /// <summary>Longest function or import name: the table's name field is 0x14 bytes, terminator included.</summary>
    public const int MaxNameLength = 0x13;

    /// <summary>The stack the game's compiler leaves after the data.</summary>
    public const int DefaultStackSize = 0x2000;

    private const int Magic1 = 0x0103F1E0;
    private const int Magic2 = 0x00180000;

    private readonly byte[] _prefix;
    private readonly int[] _tail;
    private readonly bool[] _tailIsCodeOffset;

    private ScriptImage(byte[] prefix, int[] tail, bool[] tailIsCodeOffset)
    {
        _prefix = prefix;
        _tail = tail;
        _tailIsCodeOffset = tailIsCodeOffset;
    }

    /// <summary>The script's functions (any order; <see cref="ToArray"/> sorts them as the game needs).</summary>
    public List<ScriptSymbol> Functions { get; } = new();

    /// <summary>The engine functions the script imports, by index.</summary>
    public List<string> Externals { get; } = new();

    /// <summary>The code: 32-bit words, an instruction's opcode followed by its operands.</summary>
    public byte[] Code { get; set; } = Array.Empty<byte>();

    /// <summary>Global variables, then text (word-reversed), a whole number of words.</summary>
    public byte[] Data { get; set; } = Array.Empty<byte>();

    /// <summary>Size of the stack the script runs on, after the data.</summary>
    public int StackSize { get; set; } = DefaultStackSize;

    /// <summary>An empty script, laid out as the game's compiler does.</summary>
    public static ScriptImage CreateEmpty() =>
        new(new byte[PrefixSize], new[] { 0, 0, 0, 0 }, new[] { false, true, false, true });

    /// <summary>Reads a script; throws <see cref="InvalidDataException"/> when its layout isn't a script's.</summary>
    public static ScriptImage Read(byte[] scr)
    {
        if (scr.Length < PrefixSize + HeaderSize) throw Invalid("The script is too short to have a header.");
        int Field(int offset) => BitConverter.ToInt32(scr, PrefixSize + offset);

        if (Field(0x04) != Magic1 || Field(0x08) != Magic2) throw Invalid("This isn't a Dark Alliance script.");

        var body = scr.Length - PrefixSize;
        var codeOffset = Field(0x0C);
        var dataOffset = Field(0x10);
        var dataEnd = Field(0x14);
        var stackEnd = Field(0x18);
        if (codeOffset < HeaderSize || dataOffset < codeOffset || dataEnd < dataOffset || dataEnd > body ||
            stackEnd < dataEnd || stackEnd > body)
        {
            throw Invalid("The script's header offsets are out of range.");
        }

        if ((dataOffset - codeOffset) % 4 != 0 || (dataEnd - dataOffset) % 4 != 0 || codeOffset % 4 != 0)
        {
            throw Invalid("The script's code or data isn't a whole number of words.");
        }

        var tail = new int[4];
        var tailIsCode = new bool[4];
        for (var i = 0; i < 4; i++)
        {
            tail[i] = Field(0x30 + 4 * i);
            tailIsCode[i] = tail[i] == codeOffset && codeOffset != 0;
        }

        var image = new ScriptImage(scr.AsSpan(0, PrefixSize).ToArray(), tail, tailIsCode)
        {
            Code = scr.AsSpan(PrefixSize + codeOffset, dataOffset - codeOffset).ToArray(),
            Data = scr.AsSpan(PrefixSize + dataOffset, dataEnd - dataOffset).ToArray(),
            StackSize = stackEnd - dataEnd
        };

        foreach (var (name, value) in ReadTable(scr, Field(0x20), Field(0x24), "function"))
        {
            if (value < 0 || value >= image.Code.Length || value % 4 != 0)
            {
                throw Invalid($"Function '{name}' starts outside the code.");
            }

            image.Functions.Add(new ScriptSymbol(name, value));
        }

        image.Externals.AddRange(ReadTable(scr, Field(0x28), Field(0x2C), "import").Select(e => e.Name));
        return image;
    }

    /// <summary>Reads a script, or says why it can't be read.</summary>
    public static bool TryRead(byte[] scr, out ScriptImage? image, out string error)
    {
        try
        {
            image = Read(scr);
            error = "";
            return true;
        }
        catch (InvalidDataException ex)
        {
            image = null;
            error = ex.Message;
            return false;
        }
    }

    private static List<(string Name, int Value)> ReadTable(byte[] scr, int count, int offset, string what)
    {
        if (count < 0 || count > 4096 ||
            (count > 0 && (offset < HeaderSize || PrefixSize + offset + (long)count * TableEntrySize > scr.Length)))
        {
            throw Invalid($"The script's {what} table is out of range.");
        }

        var entries = new List<(string, int)>(count);
        for (var i = 0; i < count; i++)
        {
            var at = PrefixSize + offset + i * TableEntrySize;
            var end = at + 4;
            while (end < at + TableEntrySize && scr[end] != 0) end++;
            entries.Add((Encoding.ASCII.GetString(scr, at + 4, end - at - 4), BitConverter.ToInt32(scr, at)));
        }

        return entries;
    }

    /// <summary>A copy that can be changed without changing this one.</summary>
    public ScriptImage Clone()
    {
        var copy = new ScriptImage(_prefix.ToArray(), _tail.ToArray(), _tailIsCodeOffset.ToArray())
        {
            Code = Code.ToArray(), Data = Data.ToArray(), StackSize = StackSize
        };
        copy.Functions.AddRange(Functions);
        copy.Externals.AddRange(Externals);
        return copy;
    }

    /// <summary>The address of function <paramref name="name"/>, or -1.</summary>
    public int AddressOf(string name)
    {
        foreach (var function in Functions)
        {
            if (function.Name == name) return function.Address;
        }

        return -1;
    }

    /// <summary>
    /// The script, laid out as the game's compiler does: header, functions (sorted by name), imports, code, data,
    /// stack.
    /// </summary>
    public byte[] ToArray()
    {
        if (Code.Length % 4 != 0 || Data.Length % 4 != 0)
        {
            throw new InvalidOperationException("The code and data must be whole numbers of words.");
        }

        var functions = Functions.OrderBy(f => f.Name, StringComparer.Ordinal).ToList();
        for (var i = 1; i < functions.Count; i++)
        {
            if (functions[i].Name == functions[i - 1].Name)
            {
                throw new InvalidOperationException($"Two functions are called '{functions[i].Name}'.");
            }
        }

        var functionsOffset = HeaderSize;
        var externalsOffset = functionsOffset + TableEntrySize * functions.Count;
        var codeOffset = externalsOffset + TableEntrySize * Externals.Count;
        var dataOffset = codeOffset + Code.Length;
        var dataEnd = dataOffset + Data.Length;
        var stackEnd = dataEnd + StackSize;

        var scr = new byte[PrefixSize + stackEnd];
        _prefix.CopyTo(scr, 0);
        void Set(int offset, int value) => BitConverter.GetBytes(value).CopyTo(scr, PrefixSize + offset);
        Set(0x00, dataEnd);
        Set(0x04, Magic1);
        Set(0x08, Magic2);
        Set(0x0C, codeOffset);
        Set(0x10, dataOffset);
        Set(0x14, dataEnd);
        Set(0x18, stackEnd);
        Set(0x1C, -1);
        Set(0x20, functions.Count);
        Set(0x24, functionsOffset);
        Set(0x28, Externals.Count);
        Set(0x2C, externalsOffset);
        for (var i = 0; i < 4; i++) Set(0x30 + 4 * i, _tailIsCodeOffset[i] ? codeOffset : _tail[i]);

        for (var i = 0; i < functions.Count; i++)
        {
            WriteEntry(scr, PrefixSize + functionsOffset + TableEntrySize * i, functions[i].Address, functions[i].Name);
        }

        for (var i = 0; i < Externals.Count; i++)
        {
            WriteEntry(scr, PrefixSize + externalsOffset + TableEntrySize * i, 0, Externals[i]);
        }

        Code.CopyTo(scr, PrefixSize + codeOffset);
        Data.CopyTo(scr, PrefixSize + dataOffset);
        return scr;
    }

    private static void WriteEntry(byte[] scr, int at, int value, string name)
    {
        if (name.Length == 0 || name.Length > MaxNameLength)
        {
            throw new InvalidOperationException($"'{name}' can't be a script name: names are 1 to {MaxNameLength} characters.");
        }

        BitConverter.GetBytes(value).CopyTo(scr, at);
        Encoding.ASCII.GetBytes(name).CopyTo(scr, at + 4);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Data helpers
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>Text as the script stores it: the bytes, a terminator, padding to a word, each word reversed.</summary>
    public static byte[] EncodeText(string text)
    {
        var bytes = Encoding.Latin1.GetBytes(text);
        var stored = new byte[(bytes.Length + 4) & ~3];
        for (var i = 0; i < bytes.Length; i++) stored[(i & ~3) + 3 - (i & 3)] = bytes[i];
        return stored;
    }

    /// <summary>The text at data offset <paramref name="offset"/> (word-reversed, up to its terminator).</summary>
    public string TextAt(int offset)
    {
        var text = new StringBuilder();
        for (var i = offset; i >= 0 && i < Data.Length; i++)
        {
            var b = Data[(i & ~3) + 3 - (i & 3)];
            if (b == 0) break;
            text.Append((char)b);
        }

        return text.ToString();
    }

    private static InvalidDataException Invalid(string message) => new(message);
}
