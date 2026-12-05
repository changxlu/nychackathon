// Pure C#. No UnityEngine references. Follows a session .jsonl while TelemetryHub's SessionWriter is still
// writing it (unity/docs/feedback.md, "Core/SessionTail.cs"). Read-only: never writes to the session file.
// Training only, not for clinical use.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SurgSim.Feedback
{
    /// <summary>
    /// Incremental line reader for a file another process or thread is appending to. The writer
    /// (SurgSim.Core.SessionWriter) holds the file with FileAccess.Write, FileShare.Read and flushes after every
    /// line; this side opens it with FileAccess.Read, FileShare.ReadWrite | FileShare.Delete.
    /// Lines are split on raw '\n' bytes (0x0A never occurs inside a UTF-8 multi-byte sequence) and decoded through
    /// one persistent Decoder, so a character split across two reads is kept. Invalid UTF-8 becomes U+FFFD.
    /// A call with no new data allocates nothing. Not thread-safe: call it from one thread. Never throws.
    /// </summary>
    public sealed class SessionTail : IDisposable
    {
        public const int MaxLineBytes = 65536;

        private const int ChunkBytes = 16384;
        private const byte Newline = (byte)'\n';

        private readonly byte[] _bytes = new byte[ChunkBytes];
        private readonly char[] _chars = new char[ChunkBytes * 2 + 16];
        private readonly StringBuilder _line = new StringBuilder(256);
        private readonly Queue<string> _pending = new Queue<string>();
        private readonly Decoder _decoder = new UTF8Encoding(false, false).GetDecoder();

        private FileStream _stream;
        private FileInfo _info;
        private long _pos;              // byte offset of the next unread byte
        private long _lineStart;        // byte offset where the current (unfinished) line began
        private int _lineBytes;         // bytes of the current line seen so far, excluding the '\n'
        private bool _dropping;         // current line is too long (or a skipped partial line): discard to '\n'
        private bool _headerPending;    // fromStart false: the first line still has to be delivered
        private long _skipTo;           // fromStart false: file length at open time

        /// <summary>
        /// fromStart true: read from byte 0. fromStart false: the first line (the header) comes on the first read,
        /// then reading continues from the end of the file as it was at open time. IsOpen is false if the open
        /// failed. Never throws.
        /// </summary>
        public SessionTail(string path, bool fromStart)
        {
            Path = path;
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                _info = new FileInfo(path);
                _stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete, 1);
                long length = _stream.Length;
                if (!fromStart && length > 0)
                {
                    _headerPending = true;
                    _skipTo = length;
                }
            }
            catch (Exception)
            {
                Close();
            }
        }

        public string Path { get; }

        public bool IsOpen
        {
            get { return _stream != null; }
        }

        /// <summary>
        /// Appends the complete lines (without "\n", trailing "\r" trimmed, empty lines skipped) written since the
        /// last call and keeps an unfinished last line for the next call. Returns the number appended, at most
        /// maxLines; the rest comes on the next call. A line longer than MaxLineBytes is dropped. If the file is now
        /// shorter than the read position, reading starts again from byte 0. If the file vanished or a read failed,
        /// IsOpen becomes false (lines already read are still handed out). Never throws.
        /// </summary>
        public int ReadNewLines(List<string> output, int maxLines = 2000)
        {
            if (output == null || maxLines <= 0) return 0;
            int added = Drain(output, maxLines);
            if (added >= maxLines || _stream == null) return added;

            try
            {
                _info.Refresh();
                if (!_info.Exists)
                {
                    Close();
                    return added;
                }

                long length = _stream.Length;
                if (length < _pos) Restart();

                while (added < maxLines && _pos < length)
                {
                    _stream.Position = _pos;
                    long left = length - _pos;
                    int want = left < ChunkBytes ? (int)left : ChunkBytes;
                    int n = _stream.Read(_bytes, 0, want);
                    if (n <= 0) break;
                    Process(n);
                    added += Drain(output, maxLines - added);
                }
            }
            catch (Exception)
            {
                Close();
            }
            return added;
        }

        public void Dispose()
        {
            Close();
            _pending.Clear();
        }

        // Splits _bytes[0..n) at '\n'. Advances _pos past the chunk, or jumps for the fromStart=false skip.
        private void Process(int n)
        {
            long basePos = _pos;
            int segStart = 0;
            for (int i = 0; i < n; i++)
            {
                if (_bytes[i] != Newline) continue;
                Append(segStart, i - segStart, true);
                long next = basePos + i + 1;
                EndLine(next);
                segStart = i + 1;

                if (_headerPending)
                {
                    _headerPending = false;
                    if (next < _skipTo && _skipTo <= _stream.Length)
                    {
                        JumpTo(_skipTo);
                        return;
                    }
                }
            }
            Append(segStart, n - segStart, false);
            _pos = basePos + n;
        }

        private void Append(int start, int count, bool lineEnds)
        {
            if (_dropping || (count <= 0 && !lineEnds)) return;
            if (count > MaxLineBytes - _lineBytes)
            {
                _dropping = true;
                _line.Length = 0;
                _lineBytes = 0;
                _decoder.Reset();
                return;
            }
            _lineBytes += count;
            int chars = _decoder.GetChars(_bytes, start, count, _chars, 0, lineEnds);
            if (chars > 0) _line.Append(_chars, 0, chars);
        }

        private void EndLine(long nextLineStart)
        {
            if (_dropping)
            {
                _dropping = false;
            }
            else
            {
                int len = _line.Length;
                if (len > 0 && _line[len - 1] == '\r') len--;
                int from = 0;
                if (_lineStart == 0 && len > 0 && _line[0] == (char)0xFEFF) from = 1;   // UTF-8 BOM at file start
                if (len > from) _pending.Enqueue(_line.ToString(from, len - from));
            }
            _line.Length = 0;
            _lineBytes = 0;
            _decoder.Reset();
            _lineStart = nextLineStart;
        }

        // Continue at target. If the byte before it is not '\n', target is mid-line: discard up to the next '\n'.
        private void JumpTo(long target)
        {
            _stream.Position = target - 1;
            int before = _stream.ReadByte();
            _pos = target;
            _lineStart = target;
            _line.Length = 0;
            _lineBytes = 0;
            _decoder.Reset();
            _dropping = before >= 0 && before != Newline;
        }

        private void Restart()
        {
            _pos = 0;
            _lineStart = 0;
            _line.Length = 0;
            _lineBytes = 0;
            _dropping = false;
            _headerPending = false;
            _decoder.Reset();
        }

        private int Drain(List<string> output, int max)
        {
            int k = 0;
            while (k < max && _pending.Count > 0)
            {
                output.Add(_pending.Dequeue());
                k++;
            }
            return k;
        }

        private void Close()
        {
            FileStream s = _stream;
            _stream = null;
            if (s == null) return;
            try
            {
                s.Dispose();
            }
            catch (Exception)
            {
                // Closing a read-only handle has nothing to lose.
            }
        }
    }
}
