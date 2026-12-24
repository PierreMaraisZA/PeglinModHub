using System;

namespace PeglinModHub.Core
{
    /// <summary>
    /// Plays a GIF one frame at a time, so a long one needs no more memory than a short one. The game can't read GIFs itself.
    /// </summary>
    public sealed class Gif
    {
        private readonly byte[] _data;
        private readonly int _first;
        private readonly byte[] _global;
        private readonly byte[] _indexes;
        private readonly byte[] _before;
        private int _at;

        // The last frame's place and what to do with it before the next.
        private int _left, _top, _wide, _high, _disposal;

        // Decoding tables, kept between frames.
        private readonly short[] _prefix = new short[4096];
        private readonly byte[] _suffix = new byte[4096];
        private readonly byte[] _stack = new byte[4097];

        public int Width { get; }
        public int Height { get; }

        /// <summary>The current frame, four bytes a pixel (red, green, blue, alpha), with the bottom row first.</summary>
        public byte[] Pixels { get; }

        private Gif(byte[] data, int width, int height)
        {
            _data = data;
            Width = width;
            Height = height;
            _at = 13;
            if ((data[10] & 0x80) != 0) _global = Palette(data[10]);
            _first = _at;
            Pixels = new byte[width * height * 4];
            _before = new byte[Pixels.Length];
            _indexes = new byte[width * height];
        }

        public static bool TryReadSize(byte[] data, out int width, out int height)
        {
            width = height = 0;
            if (data == null || data.Length < 14 || data[0] != 'G' || data[1] != 'I' || data[2] != 'F' || data[3] != '8') return false;
            width = data[6] | data[7] << 8;
            height = data[8] | data[9] << 8;
            return width > 0 && height > 0;
        }

        /// <summary>Null if it isn't a GIF, or its start is damaged. Check its size first.</summary>
        public static Gif Open(byte[] data)
        {
            if (!TryReadSize(data, out int width, out int height)) return null;
            try
            {
                return new Gif(data, width, height);
            }
            catch (IndexOutOfRangeException)
            {
                return null;
            }
        }

        /// <summary>Draws the next frame, going back to the first after the last or at any damage.</summary>
        /// <returns>How long to show it, in seconds; 0 if there are no frames at all.</returns>
        public float Next()
        {
            for (int tries = 0; tries < 2; tries++)
            {
                try
                {
                    float seconds = Read();
                    if (seconds > 0) return seconds;
                }
                catch (IndexOutOfRangeException)
                {
                    // The file ends early.
                }
                _at = _first;
                _disposal = 0;
                Array.Clear(Pixels, 0, Pixels.Length);
            }
            return 0;
        }

        private float Read()
        {
            int delay = 0, disposal = 0, clear = -1;
            while (true)
            {
                int kind = _data[_at++];
                if (kind == 0x21)
                {
                    if (_data[_at++] == 0xF9)
                    {
                        int flags = _data[_at + 1];
                        disposal = flags >> 2 & 7;
                        delay = _data[_at + 2] | _data[_at + 3] << 8;
                        clear = (flags & 1) != 0 ? _data[_at + 4] : -1;
                    }
                    SkipBlocks();
                }
                else if (kind == 0x2C)
                {
                    Dispose();
                    Frame(clear);
                    _disposal = disposal;
                    // As browsers do: no delay, or next to none, means a tenth of a second.
                    return delay <= 1 ? 0.1f : delay / 100f;
                }
                else if (kind != 0)
                {
                    return 0;
                }
            }
        }

        private void SkipBlocks()
        {
            int length;
            while ((length = _data[_at++]) != 0) _at += length;
        }

        private byte[] Palette(int flags)
        {
            var colours = new byte[256 * 3];
            int length = 3 * (2 << (flags & 7));
            for (int i = 0; i < length; i++) colours[i] = _data[_at++];
            return colours;
        }

        /// <summary>Clears the last frame away, if it asked for that.</summary>
        private void Dispose()
        {
            if (_disposal == 3) Array.Copy(_before, Pixels, Pixels.Length);
            if (_disposal != 2) return;
            int right = Math.Min(Width, _left + _wide), bottom = Math.Min(Height, _top + _high);
            for (int y = _top; y < bottom && _left < right; y++) Array.Clear(Pixels, ((Height - 1 - y) * Width + _left) * 4, (right - _left) * 4);
        }

        private void Frame(int clear)
        {
            _left = _data[_at] | _data[_at + 1] << 8;
            _top = _data[_at + 2] | _data[_at + 3] << 8;
            _wide = _data[_at + 4] | _data[_at + 5] << 8;
            _high = _data[_at + 6] | _data[_at + 7] << 8;
            int flags = _data[_at + 8];
            _at += 9;
            byte[] colours = (flags & 0x80) != 0 ? Palette(flags) : _global ?? new byte[256 * 3];
            Array.Copy(Pixels, _before, Pixels.Length);

            // A frame bigger than the picture is only decoded as far as the picture's own number of pixels.
            int count = (int)Math.Min((long)_wide * _high, _indexes.Length);
            int decoded = Decode(count);
            bool interlaced = (flags & 0x40) != 0;
            int row = 0, pass = 0, step = interlaced ? 8 : 1;
            for (int i = 0; i < decoded; row += step)
            {
                while (interlaced && row >= _high && pass < 3)
                {
                    pass++;
                    row = 8 >> pass;
                    step = 16 >> pass;
                }
                int y = _top + row;
                for (int x = _left; x < _left + _wide && i < decoded; x++, i++)
                {
                    int colour = _indexes[i];
                    if (colour == clear || x >= Width || y >= Height) continue;
                    int to = ((Height - 1 - y) * Width + x) * 4;
                    Pixels[to] = colours[colour * 3];
                    Pixels[to + 1] = colours[colour * 3 + 1];
                    Pixels[to + 2] = colours[colour * 3 + 2];
                    Pixels[to + 3] = 255;
                }
            }
        }

        /// <summary>Unpacks a frame's colour numbers (LZW), and returns how many there were.</summary>
        private int Decode(int count)
        {
            int start = _data[_at++];
            if (start < 1 || start > 8)
            {
                SkipBlocks();
                return 0;
            }
            int clear = 1 << start, end = clear + 1, next = clear + 2, size = start + 1, old = -1, first = 0;
            int bits = 0, held = 0, left = 0, done = 0;
            for (int i = 0; i < clear; i++) _suffix[i] = (byte)i;
            while (done < count)
            {
                while (held < size)
                {
                    if (left == 0)
                    {
                        left = _data[_at++];
                        if (left == 0) return done;
                    }
                    bits |= _data[_at++] << held;
                    held += 8;
                    left--;
                }
                int code = bits & (1 << size) - 1;
                bits >>= size;
                held -= size;
                if (code == clear)
                {
                    size = start + 1;
                    next = clear + 2;
                    old = -1;
                    continue;
                }
                if (code == end || code > next || (code == next && old < 0)) break;
                int walk = code, depth = 0;
                if (code == next)
                {
                    _stack[depth++] = (byte)first;
                    walk = old;
                }
                while (walk >= clear)
                {
                    _stack[depth++] = _suffix[walk];
                    walk = _prefix[walk];
                }
                first = _suffix[walk];
                _stack[depth++] = (byte)first;
                if (old >= 0 && next < 4096)
                {
                    _prefix[next] = (short)old;
                    _suffix[next++] = (byte)first;
                    if (next == 1 << size && size < 12) size++;
                }
                old = code;
                while (depth > 0 && done < count) _indexes[done++] = _stack[--depth];
            }
            _at += left;
            SkipBlocks();
            return done;
        }
    }
}
