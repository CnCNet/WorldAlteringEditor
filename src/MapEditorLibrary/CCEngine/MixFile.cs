using Microsoft.Win32.SafeHandles;
using System.Buffers.Binary;
using System.Text;

namespace MapEditorLibrary.CCEngine;

/// <summary>
/// A Tiberian Sun / Red Alert 2 type MIX file.
/// </summary>
class MixFile
{

    private const int INDEX_POSITION = 10;


    public MixFile() { }

    public MixFile(MixFile masterMix, int startOffset)
    {
        this.masterMix = masterMix;
        mixStartOffset = startOffset;

        if (masterMix != null)
        {
            mixStartOffset += masterMix.bodyOffset;
        }
    }


    public string FilePath { get; private set; }

    private List<MixFileEntry> entries;

    private int bodyOffset;

    private Stream stream;

    /// <summary>
    /// The MIX file that this MIX file resides in, if any.
    /// </summary>
    private MixFile masterMix;

    /// <summary>
    /// The start offset for this MIX file when it's inside another MIX file.
    /// Should be zero if this MIX file is not inside another MIX file.
    /// </summary>
    private int mixStartOffset = 0;

    /// <summary>
    /// The handle that is used for reading files while the MIX file is kept open.
    /// </summary>
    private SafeFileHandle keptOpenHandle;

    /// <summary>
    /// Reads MIX file information from a MIX file in the given file system path.
    /// </summary>
    /// <param name="path">The path to the MIX file.</param>
    public void Parse(string path)
    {
        if (masterMix != null)
            throw new InvalidOperationException("Can't parse from a file when the MIX file is inside another MIX file.");

        FilePath = path;

        using (FileStream fileStream = File.OpenRead(path))
        {
            Parse(fileStream);
        }
    }

    /// <summary>
    /// Reads MIX file entry information from a stream.
    /// </summary>
    /// <param name="stream">The stream. Can be null for MIX files that
    /// reside inside another MIX file.</param>
    public void Parse(Stream stream = null)
    {
        if (masterMix != null)
        {
            masterMix.OpenFile();
            stream = this.stream = masterMix.stream;
            stream.Position = mixStartOffset;
        }

        if (stream.Length < INDEX_POSITION)
            return;

        entries = new List<MixFileEntry>();

        byte[] buffer = new byte[256];
        stream.ReadExactly(buffer, 0, 4);
        MixType mixType = (MixType)BitConverter.ToInt32(buffer, 0);
        
        bool isEncrypted = (mixType & MixType.ENCRYPTED) != 0;

        if (isEncrypted)
        {
            // Read and decrypt the Blowfish associated with this MIX.
            stream.ReadExactly(buffer, 0, KeyDecryptor.SIZE_OF_ENCRYPTED_KEY);
            stream = new BlowfishStream(stream, KeyDecryptor.DecryptBlowfishKey(buffer));
        }

        stream.ReadExactly(buffer, 0, MixFileHeader.SIZE_OF_HEADER);

        MixFileHeader header = new MixFileHeader(buffer);

        bodyOffset = INDEX_POSITION + MixFileEntry.SIZE_OF_FILE_ENTRY * header.FileCount;

        if (isEncrypted)
        {
            // Account for Blowfish key and padding.
            bodyOffset += KeyDecryptor.SIZE_OF_ENCRYPTED_KEY;
            bodyOffset += (header.FileCount % 2) == 0 ? 2 : 6;
        }

        for (int i = 0; i < header.FileCount; i++)
        {
            if (stream.Position + MixFileEntry.SIZE_OF_FILE_ENTRY >= stream.Length)
                throw new MixParseException("Invalid MIX file.");

            stream.ReadExactly(buffer, 0, MixFileEntry.SIZE_OF_FILE_ENTRY);
            entries.Add(new MixFileEntry(buffer));
        }

        if (masterMix != null)
            masterMix.CloseFile();
    }

    /// <summary>
    /// Returns a list of file entries in this MIX file.
    /// </summary>
    public List<MixFileEntry> GetEntries()
    {
        // Return a copy of the list so the callee can't modify our original list
        return new List<MixFileEntry>(entries);
    }

    /// <summary>
    /// Opens the MIX file for performing one or more read operations.
    /// </summary>
    public void OpenFile()
    {
        if (masterMix != null)
        {
            masterMix.OpenFile();
            this.stream = masterMix.stream;
            return;
        }

        if (FilePath == null)
            throw new MixParseException("No MIX file path defined!");

        if (stream == null || !stream.CanRead)
            stream = File.OpenRead(FilePath);
    }

    public MixFileEntry? GetEntry(uint id)
    {
        int index = entries.FindIndex(e => e.Identifier == id);
        if (index < 0)
            return null;

        return entries[index];
    }

    /// <summary>
    /// Closes the MIX file.
    /// </summary>
    public void CloseFile()
    {
        stream.Close();
    }

    /// <summary>
    /// Gets data for a single file from the MIX file. Thread-safe.
    /// </summary>
    /// <param name="offset">The start offset from the MIX body.</param>
    /// <param name="count">The number of bytes to read.</param>
    /// <returns>A byte array.</returns>
    public byte[] GetSingleFileData(int offset, int count)
    {
        byte[] buffer = new byte[count];
        long fileOffset = (long)mixStartOffset + bodyOffset + offset;
        MixFile rootMix = GetRootMix();

        if (rootMix.keptOpenHandle != null)
        {
            ReadExactlyAt(rootMix.keptOpenHandle, buffer, fileOffset);
            return buffer;
        }

        using (var handle = File.OpenHandle(rootMix.FilePath))
        {
            ReadExactlyAt(handle, buffer, fileOffset);
        }

        return buffer;
    }

    /// <summary>
    /// Other programs can't write to the MIX file until <see cref="StopKeepingOpen"/> is called.
    /// </summary>
    public void KeepOpen()
    {
        // MIX files inside another MIX file are read through the outermost MIX file
        if (masterMix != null)
            return;

        keptOpenHandle = File.OpenHandle(FilePath, options: FileOptions.RandomAccess);
    }

    public void StopKeepingOpen()
    {
        keptOpenHandle?.Dispose();
        keptOpenHandle = null;
    }

    private MixFile GetRootMix() => masterMix == null ? this : masterMix.GetRootMix();

    private static void ReadExactlyAt(SafeFileHandle handle, byte[] buffer, long fileOffset)
    {
        int totalRead = 0;

        while (totalRead < buffer.Length)
        {
            int read = RandomAccess.Read(handle, buffer.AsSpan(totalRead), fileOffset + totalRead);

            if (read == 0)
                throw new EndOfStreamException();

            totalRead += read;
        }
    }

    /// <summary>
    /// Calculates and returns the internal ID of a file based on its name.
    /// The ID is needed when finding files from inside MIX files.
    /// </summary>
    /// <param name="fileName">The filename.</param>
    /// <returns></returns>
    public static uint GetFileID(string fileName)
    {
        fileName = fileName.ToUpperInvariant();
        int a = fileName.Length >> 2;
        if ((fileName.Length & 3) > 0)
        {
            fileName += (char)(fileName.Length - (a << 2));
            int i = 3 - ((fileName.Length - 1) & 3);
            while (i-- > 0)
                fileName = fileName + fileName[a << 2];
        }

        return MixCRC.GetCRC(Encoding.ASCII.GetBytes(fileName));
    }
}

/// <summary>
/// The type of a MIX file.
/// </summary>
[Flags]
public enum MixType
{
    DEFAULT = 0,
    CHECKSUMMED = 0x00010000,
    ENCRYPTED = 0x00020000
}

/// <summary>
/// A MIX file header. Contains information on the number of files and the size
/// of the body of the MIX file.
/// </summary>
public struct MixFileHeader
{
    public const int SIZE_OF_HEADER = 6;

    public MixFileHeader(byte[] buffer)
    {
        if (buffer.Length < SIZE_OF_HEADER)
            throw new ArgumentException("buffer is not long enough");

        var span = new Span<byte>(buffer);

        FileCount = BinaryPrimitives.ReadUInt16LittleEndian(buffer);
        BodySize = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(2));
    }

    /// <summary>
    /// The number of files in the MIX file.
    /// </summary>
    public ushort FileCount { get; private set; }

    /// <summary>
    /// The size of the MIX file, excluding the header and index.
    /// </summary>
    public uint BodySize { get; private set; }
}

/// <summary>
/// Contains information on a file stored inside a MIX file.
/// </summary>
public struct MixFileEntry
{
    public const int SIZE_OF_FILE_ENTRY = 12;

    public MixFileEntry(byte[] buffer)
    {
        if (buffer.Length < SIZE_OF_FILE_ENTRY)
            throw new ArgumentException("buffer is not long enough");

        var span = new Span<byte>(buffer);

        Identifier = BinaryPrimitives.ReadUInt32LittleEndian(span);
        Offset = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(4));
        Size = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(8));
    }

    /// <summary>
    /// The identifier used to identify the file instead of a normal name.
    /// </summary>
    public uint Identifier { get; private set; }

    /// <summary>
    /// The offset of the file, from the start of the body.
    /// </summary>
    public int Offset { get; private set; }

    /// <summary>
    /// The size of the file.
    /// </summary>
    public int Size { get; private set; }
}

public class MixParseException : Exception
{
    public MixParseException(string message) : base(message)
    {
    }
}
