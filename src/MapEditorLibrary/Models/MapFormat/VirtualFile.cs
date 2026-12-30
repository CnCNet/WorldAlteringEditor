// Virtual file class, originally imported from zzattack's CnC Map Renderer project, since renamed to ccmaps-net.
// Licensed under GPL-3.0.
// https://raw.githubusercontent.com/zzattack/ccmaps-net/refs/heads/main/CNCMaps.FileFormats/VirtualFileSystem/VirtualFile.cs

// Since then, significantly modified in the World-Altering Editor.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace MapEditorLibrary.Models.MapFormat;

/// <summary>
/// Virtual file.
/// A read-only view of a byte array or a region of a seekable stream.
/// </summary>
public class VirtualFile : Stream
{
    private readonly bool isBuffered;
    private byte[] buffer;

    public Stream BaseStream { get; protected internal set; }
    protected int BaseOffset;
    protected long Size;
    protected long Pos;
    public virtual string FileName { get; set; }

    public VirtualFile(Stream baseStream, string filename, int baseOffset, long fileSize, bool isBuffered = false)
    {
        Size = fileSize;
        BaseOffset = baseOffset;
        BaseStream = baseStream;
        this.isBuffered = isBuffered;
        FileName = filename;
    }

    public VirtualFile(Stream baseStream, string filename = "", bool isBuffered = false)
        : this(baseStream, filename, 0, baseStream.Length, isBuffered)
    { }

    /// <summary>
    /// Constructs a new virtual file.
    ///
    /// Uses the supplied array directly. Changes to its contents are visible to subsequent reads.
    /// </summary>
    public VirtualFile(byte[] buffer, string filename = "", bool isBuffered = true)
        : this(new MemoryStream(buffer), filename, isBuffered)
    {
        if (isBuffered)
            this.buffer = buffer;
    }

    public override bool CanRead => Pos < Size;
    public override bool CanWrite => false;
    public override bool CanSeek => true;
    public override long Length => Size;
    public long Remaining => Size - Pos;
    public bool Eof => Remaining <= 0;

    public override void Flush() { }

    private byte[] LoadBuffer()
    {
        BaseStream.Position = BaseOffset;

        var data = new byte[Size];
        BaseStream.ReadAtLeast(data, data.Length, throwOnEndOfStream: false);

        return data;
    }

    private ReadOnlySpan<byte> ReadFromBuffer(int count)
    {
        var data = buffer.AsSpan((int)Pos, count);
        Pos += count;

        return data;
    }

    public override int Read(Span<byte> destination)
    {
        if (Eof || destination.IsEmpty)
            return 0;

        int count = (int)Math.Min(Remaining, destination.Length);
        if (isBuffered)
        {
            buffer ??= LoadBuffer();
            ReadFromBuffer(count).CopyTo(destination);

            return count;
        }

        SyncBaseStreamPosition();
        int bytesRead = BaseStream.Read(destination[..count]);
        Pos += bytesRead;

        return bytesRead;
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public unsafe int Read(byte* buffer, int count) => Read(new Span<byte>(buffer, count));

    /// <summary>
    /// Reads the given span's worth of data from the stream.
    /// Callers should supply zero-initialized storage so short fields stay zero-padded at EOF. 
    /// </summary>
    private void ReadPadded(Span<byte> destination)
    {
        ReadAtLeast(destination, destination.Length, throwOnEndOfStream: false);
    }

    public byte[] Read(int numBytes)
    {
        var data = new byte[numBytes];
        ReadPadded(data);

        return data;
    }

    public sbyte[] ReadSigned(int numBytes)
    {
        var data = new sbyte[numBytes];
        ReadPadded(MemoryMarshal.AsBytes(data.AsSpan()));

        return data;
    }

    public string ReadCString(int count)
    {
        ReadOnlySpan<byte> data = buffer != null && Remaining >= count ? ReadFromBuffer(count) : Read(count);
        int terminator = data.IndexOf((byte)0);

        return Encoding.Latin1.GetString(terminator < 0 ? data : data[..terminator]);
    }

    private T ReadValue<T>() where T : unmanaged
    {
        int size = Unsafe.SizeOf<T>();
        if (buffer != null && Remaining >= size)
            return MemoryMarshal.Read<T>(ReadFromBuffer(size));

        return ReadPaddedValue<T>();
    }

    private T ReadPaddedValue<T>() where T : unmanaged
    {
        // Read directly into the local value's storage.
        T value = default;
        ReadPadded(MemoryMarshal.AsBytes(new Span<T>(ref value)));

        return value;
    }

    public new byte ReadByte() => ReadUInt8();
    public byte ReadUInt8() => ReadValue<byte>();
    public sbyte ReadSByte() => ReadValue<sbyte>();
    public int ReadInt32() => ReadValue<int>();
    public uint ReadUInt32() => ReadValue<uint>();
    public short ReadInt16() => ReadValue<short>();
    public ushort ReadUInt16() => ReadValue<ushort>();
    public float ReadFloat() => ReadValue<float>();
    public float ReadFloat2() => BitConverter.Int32BitsToSingle(BinaryPrimitives.ReverseEndianness(ReadInt32()));
    public double ReadDouble() => ReadValue<double>();

    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            BaseStream.Dispose();

        base.Dispose(disposing);
    }

    public override void SetLength(long value)
    {
        Size = value;
    }

    public override long Position
    {
        get => Pos;
        set
        {
            Pos = value;

            if (!isBuffered)
                SyncBaseStreamPosition();
        }
    }

    private void SyncBaseStreamPosition()
    {
        long position = BaseOffset + Pos;
        if (BaseStream.Position != position)
            BaseStream.Position = position;
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        switch (origin)
        {
            case SeekOrigin.Begin:
                Position = offset;
                break;
            case SeekOrigin.Current:
                Position += offset;
                break;
            case SeekOrigin.End:
                Position = Length - offset;
                break;
        }

        return Position;
    }

    public override string ToString() => FileName;
}