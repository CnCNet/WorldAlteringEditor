using MapEditorLibrary.Models;
using System.Buffers.Binary;

namespace MapEditorLibrary.CCEngine;


public class CsfLoadException : Exception
{
    public CsfLoadException(string message) : base(message)
    {
    }
}

public enum CsfVersion
{
    Nox = 2,
    Cnc = 3,
}

public enum CsfLanguage
{
    EnglishAmerican = 0,
    EnglishBritish = 1,
    German = 2,
    French = 3,
    Spanish = 4,
    Italian = 5,
    Japanese = 6,
    Jabberwockie = 7,  // According to ModEnc.
    Korean = 8,
    Chinese = 9,
}

/// <summary>
/// Represents a CSF file header. Most of the information here is not useful.
/// </summary>
struct CsfFileHeader
{
    public const int SizeOf = 24;
    private const uint CsfPrefix = 0x43534620;  // " FSC" as a LE-uint32

    public CsfFileHeader(byte[] buffer)
    {
        if (buffer.Length < SizeOf)
            throw new CsfLoadException(nameof(CsfFileHeader) + ": buffer is not long enough");

        var span = new Span<byte>(buffer);

        if (BinaryPrimitives.ReadUInt32LittleEndian(span)!= CsfPrefix)
            throw new CsfLoadException(nameof(CsfFileHeader) + ": FSC prefix not found");

        Version = (CsfVersion)BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(4));
        NumberOfLabels = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(8));
        NumberOfStrings = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(12));
        Unused = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(16));
        Language = (CsfLanguage)BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(20));
    }

    public CsfVersion Version;
    public uint NumberOfLabels;
    public uint NumberOfStrings;
    public uint Unused;
    public CsfLanguage Language;
}

/// <summary>
/// Represents a CSF (stringtable) file. Contains several string labels: text key-value pairs.
/// </summary>
public class CsfFile
{
    private const uint LblPrefix = 0x4C424C20;  // " LBL" as a LE-uint32
    private const uint StrPrefix = 0x53545220;  // " RTS" as a LE-uint32
    private const uint StrwPrefix = 0x53545257;  // "WRTS" as a LE-uint32

    public CsfFile() { }

    public CsfFile(string fileName)
    {
        this.fileName = fileName;
    }

    private readonly string fileName;
    private CsfFileHeader csfFileHeader;

    public CsfString[] Strings { get; private set; }

    /// <summary>
    /// Creates a CSf file from a directory + path or from MIX file system.
    /// </summary>
    /// <param name="filePath">Path to file or file name inside MIX file system.</param>
    /// <param name="gameDirectory">The path to the game directory.</param>
    /// <param name="ccFileManager">File manager object holding MIXes.</param>
    /// <returns>Loaded CSF file, or empty CSF file object if the file was not found.</returns>
    public static CsfFile FromPathOrMix(string filePath, string gameDirectory, CCFileManager ccFileManager)
    {
        if (filePath.Length == 0)
            return new();

        string path = Path.Combine(gameDirectory, filePath);
        if (File.Exists(path))
        {
            var file = new CsfFile(path);
            file.ParseFromFile(path);

            return file;
        }

        var bytes = ccFileManager.LoadFile(filePath);
        if (bytes != null)
        {
            var file = new CsfFile(filePath);
            file.ParseFromBuffer(bytes);
        }

        return new();
    }

    public void ParseFromFile(string filePath)
    {
        using (FileStream stream = File.OpenRead(filePath))
        {
            Parse(stream);
        }
    }

    public void Parse(Stream stream)
    {
        byte[] buffer = new byte[stream.Length];
        stream.Position = 0;
        stream.Read(buffer, 0, buffer.Length);
        ParseFromBuffer(buffer);
    }

    public void ParseFromBuffer(byte[] buffer)
    {
        try
        {
            csfFileHeader = new CsfFileHeader(buffer);
            var strings = new List<CsfString>((int)csfFileHeader.NumberOfLabels);

            using (var memoryStream = new MemoryStream(buffer))
            {
                memoryStream.Position = CsfFileHeader.SizeOf;
                for (int i = 0; i < csfFileHeader.NumberOfLabels; i++)
                    strings.Add(ParseLabel(memoryStream));
            }

            Strings = strings.ToArray();
        }
        catch (CsfLoadException ex)
        {
            throw new CsfLoadException("Failed to load CSF file. Make sure that the file is not corrupted. Filename: " + fileName + ", original exception: " + ex.Message);
        }
    }

    /// <summary>
    /// Parse a CsfString from a stream.
    /// </summary>
    /// <param name="memoryStream">Input stream.</param>
    /// <exception cref="CsfLoadException"></exception>
    public CsfString ParseLabel(MemoryStream memoryStream)
    {
        Span<byte> buffer = stackalloc byte[4];

        memoryStream.ReadExactly(buffer);

        if (BinaryPrimitives.ReadUInt32LittleEndian(buffer) != LblPrefix)
            throw new CsfLoadException(nameof(CsfFile) + ": LBL prefix not found");

        memoryStream.ReadExactly(buffer);
        uint numberOfPairs = BinaryPrimitives.ReadUInt32LittleEndian(buffer);
        memoryStream.ReadExactly(buffer);
        uint labelLength = BinaryPrimitives.ReadUInt32LittleEndian(buffer);

        var labelBuffer = new byte[labelLength];
        memoryStream.Read(labelBuffer, 0, labelBuffer.Length);
        var csfLabel = System.Text.Encoding.ASCII.GetString(labelBuffer);

        var csfString = ParseString(memoryStream, buffer);
        for (uint i = 1; i < numberOfPairs; i++)
            ParseString(memoryStream, buffer, skip: true);

        return new CsfString(csfLabel, csfString);
    }

    /// <summary>
    /// Parse a single string from a stream.
    /// </summary>
    /// <param name="memoryStream">Input stream.</param>
    /// <param name="buffer">4 byte long temporary buffer.</param>
    /// <param name="skip">Only advance the stream and return null.</param>
    /// <returns>Read string or null if `skip` was true.</returns>
    /// <exception cref="CsfLoadException"></exception>
    public string ParseString(MemoryStream memoryStream, Span<byte> buffer, bool skip = false)
    {
        memoryStream.ReadExactly(buffer);
        uint prefix = BinaryPrimitives.ReadUInt32LittleEndian(buffer);
        bool hasExtra = prefix == StrwPrefix;

        if ((prefix != StrPrefix) && !hasExtra)
            throw new CsfLoadException(nameof(CsfFile) + ": STR/STRW prefix not found");

        memoryStream.ReadExactly(buffer);
        uint stringLength = BinaryPrimitives.ReadUInt32LittleEndian(buffer);
        string csfString = null;

        if (!skip)
        {
            var stringBuffer = new byte[stringLength * 2];
            memoryStream.Read(stringBuffer, 0, stringBuffer.Length);
            // Westwood's "encoding".
            for (uint i = 0; i < stringBuffer.Length; i++)
                stringBuffer[i] = (byte)~stringBuffer[i];

            csfString = System.Text.Encoding.Unicode.GetString(stringBuffer);
        }
        else
        {
            // Strings are stored as UTF-16, so the byte length is twice the character count.
            memoryStream.Position += stringLength * 2;
        }

        if (hasExtra)
        {
            memoryStream.ReadExactly(buffer);
            uint extraLength = BinaryPrimitives.ReadUInt32LittleEndian(buffer);
            // Skip the extra data, as it's unused by the game.
            memoryStream.Position += extraLength;
        }

        return csfString;
    }
}
