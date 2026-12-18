namespace Melodex.Core.Listening;

/// <summary>
/// A FLAC file as a player gets it (#377): without the pictures and padding kept ahead of its sound. Most FLAC files
/// keep their cover, often a megabyte or two, before the first note, and a browser reads it all before it can start the
/// song: seconds on a slow connection. The player shows the cover from the library anyway, so it's left out of what's
/// sent. The file itself is never touched: what's sent is its own blocks, with the last one marked as last, then its
/// sound, read from the file as it's asked for, ranges and all.
/// </summary>
public static class FlacWithoutPictures
{
    private const int Picture = 6;
    private const int Padding = 1;
    private const int MostBlocks = 1000;

    /// <summary>
    /// The file without its pictures and padding, read as it's asked for; null if it isn't FLAC, has none to leave out,
    /// or can't be read as FLAC, when it's sent as it is.
    /// </summary>
    public static Stream? Open(string path)
    {
        FileStream? file = null;
        try
        {
            file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous);
            Span<byte> header = stackalloc byte[4];
            if (file.Read(header) != 4 || !header.SequenceEqual("fLaC"u8))
                return Close(file);
            var kept = new List<byte[]>();
            var leftOut = false;
            var last = false;
            long at = 4;
            for (var count = 0; !last; count++)
            {
                if (count == MostBlocks)
                    return Close(file);
                file.Position = at;
                if (file.Read(header) != 4)
                    return Close(file);
                last = (header[0] & 0x80) != 0;
                var type = header[0] & 0x7f;
                var size = header[1] << 16 | header[2] << 8 | header[3];
                if (at + 4 + size > file.Length)
                    return Close(file);
                if (type is Picture or Padding)
                {
                    leftOut = true;
                }
                else
                {
                    var block = new byte[4 + size];
                    header.CopyTo(block);
                    file.ReadExactly(block.AsSpan(4));
                    kept.Add(block);
                }
                at += 4 + size;
            }
            // STREAMINFO comes first, and is never left out.
            if (!leftOut || kept.Count == 0 || (kept[0][0] & 0x7f) != 0)
                return Close(file);
            var head = new byte[4 + kept.Sum(b => b.Length)];
            "fLaC"u8.CopyTo(head);
            var to = 4;
            for (var i = 0; i < kept.Count; i++)
            {
                var block = kept[i];
                block[0] = (byte)(i == kept.Count - 1 ? block[0] | 0x80 : block[0] & 0x7f);
                block.CopyTo(head, to);
                to += block.Length;
            }
            return new Spliced(head, file, at);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Close(file);
        }
    }

    private static Stream? Close(FileStream? file)
    {
        file?.Dispose();
        return null;
    }

    /// <summary>The kept blocks, then the file from where its sound starts.</summary>
    private sealed class Spliced(byte[] head, FileStream file, long sound) : Stream
    {
        private long _position;

        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => head.Length + file.Length - sound;

        public override long Position
        {
            get => _position;
            set => _position = value is >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
        }

        public override long Seek(long offset, SeekOrigin origin) => Position = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _position + offset,
            _ => Length + offset,
        };

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            if (_position < head.Length)
            {
                var n = (int)Math.Min(buffer.Length, head.Length - _position);
                head.AsSpan((int)_position, n).CopyTo(buffer);
                _position += n;
                return n;
            }
            file.Position = sound + _position - head.Length;
            var read = file.Read(buffer);
            _position += read;
            return read;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) =>
            ReadAsync(buffer.AsMemory(offset, count), ct).AsTask();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            if (_position < head.Length)
                return Read(buffer.Span);
            file.Position = sound + _position - head.Length;
            var read = await file.ReadAsync(buffer, ct);
            _position += read;
            return read;
        }

        public override void Flush()
        {
        }

        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                file.Dispose();
            base.Dispose(disposing);
        }
    }
}
