using System;
using System.IO;

namespace SurgSim
{
    /// <summary>
    /// One captured frame in memory, and the only code that turns it into a file. Pure C# (no
    /// UnityEngine), so the text burn-in and the file writer can be run and tested outside Unity.
    ///
    /// Pixels: RGBA, 4 bytes per pixel, BOTTOM row first. That is the order of
    /// Texture2D.GetRawTextureData for TextureFormat.RGBA32, so a camera read-back is copied in as it
    /// is, and it is also the row order of a TGA file, so writing needs no flip. Alpha is ignored.
    /// The drawing and query methods take x from the left and y from the TOP, like a screen.
    ///
    /// File format: Truevision TGA, 24 bits per pixel, bottom-left origin, uncompressed (image type
    /// 2) or run-length encoded (type 10). Written by hand because the project does not enable
    /// Unity's ImageConversion module (no EncodeToPNG). unity/cs-tests/playmode/frames_to_png.py
    /// converts the files to PNG; ffmpeg and macOS Preview read them directly.
    /// </summary>
    public sealed class FrameImage
    {
        public const int BytesPerPixel = 4;
        public const int TgaHeaderSize = 18;
        /// <summary>Largest width or height accepted (a TGA header holds 16 bits per side).</summary>
        public const int MaxSide = 16384;

        public readonly int Width;
        public readonly int Height;
        /// <summary>Width * Height * 4 bytes: R, G, B, A per pixel, bottom row first.</summary>
        public readonly byte[] Rgba;

        byte[] _file; // encoded or loaded file bytes, kept between calls so a sequence does not allocate per frame

        public FrameImage(int width, int height)
        {
            if (width < 1 || height < 1 || width > MaxSide || height > MaxSide)
                throw new ArgumentOutOfRangeException("width", "image size must be 1.." + MaxSide + " per side, got " + width + "x" + height);
            Width = width;
            Height = height;
            Rgba = new byte[width * height * BytesPerPixel];
        }

        /// <summary>Uncompressed TGA file size for an image of this size, in bytes.</summary>
        public static long UncompressedFileSize(int width, int height)
        {
            return TgaHeaderSize + (long)width * height * 3;
        }

        // ---- drawing (x from the left, y from the top) -------------------------------------------

        int Index(int x, int yTop) { return ((Height - 1 - yTop) * Width + x) * BytesPerPixel; }

        /// <summary>Sets every pixel to one colour.</summary>
        public void Clear(byte r, byte g, byte b)
        {
            for (int i = 0; i < Rgba.Length; i += BytesPerPixel)
            {
                Rgba[i] = r; Rgba[i + 1] = g; Rgba[i + 2] = b; Rgba[i + 3] = 255;
            }
        }

        /// <summary>Sets one pixel. Outside the image: ignored.</summary>
        public void SetPixel(int x, int yTop, byte r, byte g, byte b)
        {
            if (x < 0 || yTop < 0 || x >= Width || yTop >= Height) return;
            int i = Index(x, yTop);
            Rgba[i] = r; Rgba[i + 1] = g; Rgba[i + 2] = b; Rgba[i + 3] = 255;
        }

        /// <summary>True when the pixel is inside the image and has exactly this colour.</summary>
        public bool PixelIs(int x, int yTop, byte r, byte g, byte b)
        {
            if (x < 0 || yTop < 0 || x >= Width || yTop >= Height) return false;
            int i = Index(x, yTop);
            return Rgba[i] == r && Rgba[i + 1] == g && Rgba[i + 2] == b;
        }

        /// <summary>
        /// Fills a rectangle, clipped to the image. opacity 1 replaces the pixels, less blends the
        /// colour over what is there.
        /// </summary>
        public void FillRect(int x, int yTop, int width, int height, byte r, byte g, byte b, float opacity = 1f)
        {
            int x0 = Math.Max(0, x), y0 = Math.Max(0, yTop);
            int x1 = Math.Min(Width, x + width), y1 = Math.Min(Height, yTop + height);
            if (x1 <= x0 || y1 <= y0 || !(opacity > 0f)) return;
            bool solid = opacity >= 1f;
            int a = solid ? 256 : (int)(opacity * 256f + 0.5f); // fixed point, 0..256
            int keep = 256 - a;
            for (int yy = y0; yy < y1; yy++)
            {
                int i = Index(x0, yy);
                for (int xx = x0; xx < x1; xx++, i += BytesPerPixel)
                {
                    if (solid)
                    {
                        Rgba[i] = r; Rgba[i + 1] = g; Rgba[i + 2] = b;
                    }
                    else
                    {
                        Rgba[i] = (byte)((Rgba[i] * keep + r * a + 128) >> 8);
                        Rgba[i + 1] = (byte)((Rgba[i + 1] * keep + g * a + 128) >> 8);
                        Rgba[i + 2] = (byte)((Rgba[i + 2] * keep + b * a + 128) >> 8);
                    }
                    Rgba[i + 3] = 255;
                }
            }
        }

        /// <summary>
        /// Draws one line of text with CaptureFont; (x, yTop) is the top-left corner of the first
        /// glyph cell and every font pixel becomes a scale x scale block. Clipped to the image.
        /// </summary>
        public void DrawText(int x, int yTop, string text, int scale, byte r, byte g, byte b)
        {
            if (string.IsNullOrEmpty(text) || scale < 1) return;
            for (int c = 0; c < text.Length; c++)
            {
                int gx = x + c * CaptureFont.Advance * scale;
                if (gx >= Width) break;
                char ch = text[c];
                for (int row = 0; row < CaptureFont.GlyphHeight; row++)
                    for (int col = 0; col < CaptureFont.GlyphWidth; col++)
                        if (CaptureFont.Pixel(ch, col, row))
                            FillRect(gx + col * scale, yTop + row * scale, scale, scale, r, g, b);
            }
        }

        /// <summary>
        /// True when the image shows exactly this text at this place: every pixel DrawText would
        /// set is inside the image and has the colour, and the text has at least one such pixel.
        /// Used to prove a frame carries its notice before it is written and after it is read back.
        /// </summary>
        public bool TextIs(int x, int yTop, string text, int scale, byte r, byte g, byte b)
        {
            if (string.IsNullOrEmpty(text) || scale < 1) return false;
            bool any = false;
            for (int c = 0; c < text.Length; c++)
            {
                int gx = x + c * CaptureFont.Advance * scale;
                char ch = text[c];
                for (int row = 0; row < CaptureFont.GlyphHeight; row++)
                {
                    for (int col = 0; col < CaptureFont.GlyphWidth; col++)
                    {
                        if (!CaptureFont.Pixel(ch, col, row)) continue;
                        for (int dy = 0; dy < scale; dy++)
                            for (int dx = 0; dx < scale; dx++)
                                if (!PixelIs(gx + col * scale + dx, yTop + row * scale + dy, r, g, b)) return false;
                        any = true;
                    }
                }
            }
            return any;
        }

        // ---- queries -----------------------------------------------------------------------------

        /// <summary>True when every pixel has the same colour (nothing was rendered).</summary>
        public bool IsFlat() { return IsFlat(0, 0, Width, Height); }

        /// <summary>True when every pixel of the rectangle (clipped to the image) has the same colour, or the rectangle is empty.</summary>
        public bool IsFlat(int x, int yTop, int width, int height)
        {
            int x0 = Math.Max(0, x), y0 = Math.Max(0, yTop);
            int x1 = Math.Min(Width, x + width), y1 = Math.Min(Height, yTop + height);
            if (x1 <= x0 || y1 <= y0) return true;
            int first = Index(x0, y0);
            byte r = Rgba[first], g = Rgba[first + 1], b = Rgba[first + 2];
            for (int yy = y0; yy < y1; yy++)
            {
                int i = Index(x0, yy);
                for (int xx = x0; xx < x1; xx++, i += BytesPerPixel)
                    if (Rgba[i] != r || Rgba[i + 1] != g || Rgba[i + 2] != b) return false;
            }
            return true;
        }

        /// <summary>64-bit FNV-1a hash of the colour bytes: equal images give equal values.</summary>
        public ulong Hash()
        {
            ulong h = 14695981039346656037UL;
            unchecked
            {
                for (int i = 0; i < Rgba.Length; i += BytesPerPixel)
                {
                    h = (h ^ Rgba[i]) * 1099511628211UL;
                    h = (h ^ Rgba[i + 1]) * 1099511628211UL;
                    h = (h ^ Rgba[i + 2]) * 1099511628211UL;
                }
            }
            return h;
        }

        // ---- TGA out -----------------------------------------------------------------------------

        bool SameColour(int i, int j)
        {
            return Rgba[i] == Rgba[j] && Rgba[i + 1] == Rgba[j + 1] && Rgba[i + 2] == Rgba[j + 2];
        }

        // Fills _file with the whole TGA file and returns its length.
        int Encode(bool rle)
        {
            long max = UncompressedFileSize(Width, Height) + (rle ? (long)Height * (Width / 128 + 2) : 0);
            if (max > int.MaxValue) throw new InvalidOperationException("image too large for one TGA buffer: " + Width + "x" + Height);
            if (_file == null || _file.Length < max) _file = new byte[max];
            byte[] o = _file;
            Array.Clear(o, 0, TgaHeaderSize);
            o[2] = (byte)(rle ? 10 : 2);          // true colour, run-length encoded or not
            o[12] = (byte)(Width & 0xFF); o[13] = (byte)(Width >> 8);
            o[14] = (byte)(Height & 0xFF); o[15] = (byte)(Height >> 8);
            o[16] = 24;                            // bits per pixel: B, G, R
            o[17] = 0;                             // origin bottom-left, no alpha bits
            int n = TgaHeaderSize;

            if (!rle)
            {
                for (int i = 0; i < Rgba.Length; i += BytesPerPixel)
                {
                    o[n++] = Rgba[i + 2]; o[n++] = Rgba[i + 1]; o[n++] = Rgba[i];
                }
                return n;
            }

            // Packets never cross a row, as the TGA specification asks.
            for (int y = 0; y < Height; y++)
            {
                int row = y * Width * BytesPerPixel;
                int x = 0;
                while (x < Width)
                {
                    int i = row + x * BytesPerPixel;
                    int run = 1;
                    while (x + run < Width && run < 128 && SameColour(i, i + run * BytesPerPixel)) run++;
                    if (run >= 2)
                    {
                        o[n++] = (byte)(0x80 | (run - 1));
                        o[n++] = Rgba[i + 2]; o[n++] = Rgba[i + 1]; o[n++] = Rgba[i];
                        x += run;
                        continue;
                    }
                    // Raw packet: up to 128 pixels, ending before the next pair of equal pixels.
                    int length = 1;
                    while (x + length < Width && length < 128)
                    {
                        int j = row + (x + length) * BytesPerPixel;
                        if (x + length + 1 < Width && SameColour(j, j + BytesPerPixel)) break;
                        length++;
                    }
                    o[n++] = (byte)(length - 1);
                    for (int k = 0; k < length; k++)
                    {
                        int j = i + k * BytesPerPixel;
                        o[n++] = Rgba[j + 2]; o[n++] = Rgba[j + 1]; o[n++] = Rgba[j];
                    }
                    x += length;
                }
            }
            return n;
        }

        /// <summary>
        /// Writes the image as a 24-bit TGA file and returns the number of bytes written. The data
        /// goes to "&lt;path&gt;.part" first and is renamed when complete, so a file with the final
        /// name is never half written. An existing file of that name is replaced.
        /// </summary>
        public long WriteTga(string path, bool rle = false)
        {
            int length = Encode(rle);
            string part = path + ".part";
            using (var fs = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None))
                fs.Write(_file, 0, length);
            if (File.Exists(path)) File.Delete(path);
            File.Move(part, path);
            return length;
        }

        // ---- TGA in ------------------------------------------------------------------------------

        /// <summary>Reads width and height from a TGA file's header.</summary>
        public static void ReadTgaSize(string path, out int width, out int height)
        {
            var header = new byte[TgaHeaderSize];
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                int got = 0;
                while (got < header.Length)
                {
                    int read = fs.Read(header, got, header.Length - got);
                    if (read <= 0) break;
                    got += read;
                }
                if (got < header.Length) throw new InvalidDataException(path + ": shorter than a TGA header");
            }
            width = header[12] | (header[13] << 8);
            height = header[14] | (header[15] << 8);
        }

        /// <summary>Reads a TGA file written by WriteTga (or any 24 / 32 bit true-colour TGA) into a new image.</summary>
        public static FrameImage ReadTga(string path)
        {
            int width, height;
            ReadTgaSize(path, out width, out height);
            if (width < 1 || height < 1 || width > MaxSide || height > MaxSide)
                throw new InvalidDataException(path + ": TGA size " + width + "x" + height + " is not supported");
            var image = new FrameImage(width, height);
            image.LoadTga(path);
            return image;
        }

        /// <summary>
        /// Reads a TGA file of exactly this image's size into this image (no allocation after the
        /// first call). Accepts image types 2 and 10, 24 or 32 bits, either row order.
        /// Throws InvalidDataException for anything else.
        /// </summary>
        public void LoadTga(string path)
        {
            int length;
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (fs.Length > int.MaxValue) throw new InvalidDataException(path + ": file too large");
                length = (int)fs.Length;
                if (_file == null || _file.Length < length) _file = new byte[length];
                int got = 0;
                while (got < length)
                {
                    int read = fs.Read(_file, got, length - got);
                    if (read <= 0) break;
                    got += read;
                }
                if (got != length) throw new IOException(path + ": read " + got + " of " + length + " bytes");
            }

            byte[] d = _file;
            if (length < TgaHeaderSize) throw new InvalidDataException(path + ": shorter than a TGA header");
            int idLength = d[0], colourMapType = d[1], type = d[2];
            int width = d[12] | (d[13] << 8), height = d[14] | (d[15] << 8);
            int bits = d[16];
            bool topDown = (d[17] & 0x20) != 0;
            if (colourMapType != 0 || (type != 2 && type != 10)) throw new InvalidDataException(path + ": only true-colour TGA (type 2 or 10) is supported, got type " + type);
            if (bits != 24 && bits != 32) throw new InvalidDataException(path + ": only 24 or 32 bits per pixel is supported, got " + bits);
            if ((d[17] & 0x10) != 0) throw new InvalidDataException(path + ": right-to-left TGA is not supported");
            if (width != Width || height != Height) throw new InvalidDataException(path + ": is " + width + "x" + height + ", expected " + Width + "x" + Height);

            int step = bits / 8;
            int p = TgaHeaderSize + idLength;
            int pixels = Width * Height;
            int done = 0;
            while (done < pixels)
            {
                int count = 1;
                bool run = false;
                if (type == 10)
                {
                    if (p >= length) throw new InvalidDataException(path + ": pixel data ends early");
                    int head = d[p++];
                    run = (head & 0x80) != 0;
                    count = (head & 0x7F) + 1;
                }
                else count = pixels; // one raw block
                if (done + count > pixels) throw new InvalidDataException(path + ": more pixels than the header says");
                if (p + (run ? 1 : count) * (long)step > length) throw new InvalidDataException(path + ": pixel data ends early");
                for (int k = 0; k < count; k++)
                {
                    int index = done + k;
                    int rowInFile = index / Width, x = index - rowInFile * Width;
                    int rowBottomUp = topDown ? Height - 1 - rowInFile : rowInFile;
                    int i = (rowBottomUp * Width + x) * BytesPerPixel;
                    Rgba[i] = d[p + 2]; Rgba[i + 1] = d[p + 1]; Rgba[i + 2] = d[p]; Rgba[i + 3] = 255;
                    if (!run) p += step;
                }
                if (run) p += step;
                done += count;
            }
        }
    }
}
