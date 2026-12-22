using System;
using System.IO;

namespace CapriceForever.Core.Host;

public sealed partial class M4SdCard
{
    /// <summary>A file of an ISO image read from the image as it is read (its extents one after the other).</summary>
    sealed class IsoFileStream : Stream
    {
        readonly FileStream _image;
        readonly (long Offset, long Length)[] _extents;
        readonly long _length;
        long _position;

        public IsoFileStream(FileStream image, (long Offset, long Length)[] extents)
        {
            _image = image;
            _extents = extents;
            foreach ((long _, long length) in extents)
                _length += length;
        }

        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => _length;

        public override long Position
        {
            get => _position;
            set => _position = Math.Clamp(value, 0, _length);
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int total = 0;
            while (count > 0 && _position < _length)
            {
                // the extent of the position
                long start = 0;
                int i = 0;
                while (start + _extents[i].Length <= _position)
                    start += _extents[i++].Length;
                long inExtent = _position - start;
                int n = (int)Math.Min(count, _extents[i].Length - inExtent);
                _image.Position = _extents[i].Offset + inExtent;
                int read = _image.Read(buffer, offset, n);
                if (read <= 0)
                    break;
                _position += read;
                offset += read;
                count -= read;
                total += read;
            }
            return total;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            Position = origin switch
            {
                SeekOrigin.Current => _position + offset,
                SeekOrigin.End => _length + offset,
                _ => offset,
            };
            return _position;
        }

        public override void Flush()
        {
        }

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _image.Dispose();
            base.Dispose(disposing);
        }
    }
}
