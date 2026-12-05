// Pure C#. No UnityEngine references. Writes sessions/<session_id>.jsonl (AGENTS.md 2.2, 2.4).
using System;
using System.IO;
using System.Text;

namespace SurgSim.Core
{
    /// <summary>
    /// JSON Lines writer: UTF-8 without BOM, "\n" line ends, flushed after every line, thread-safe.
    /// An existing file with the same session ID is overwritten. WriteLine after Dispose is a no-op.
    /// IO errors while writing propagate to the caller (a silently truncated session is not scoreable).
    /// </summary>
    public sealed class SessionWriter : IDisposable
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
        private readonly object _lock = new object();
        private FileStream _stream;

        public SessionWriter(string directory, string sessionId)
        {
            if (directory == null) throw new ArgumentNullException("directory");
            if (string.IsNullOrEmpty(sessionId)) throw new ArgumentException("sessionId is empty", "sessionId");
            if (sessionId.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0 ||
                sessionId.IndexOf('/') >= 0 || sessionId.IndexOf('\\') >= 0 || sessionId == "." || sessionId == "..")
                throw new ArgumentException("sessionId is not a valid file name: " + sessionId, "sessionId");

            Directory.CreateDirectory(directory);
            Path = System.IO.Path.Combine(directory, sessionId + ".jsonl");
            _stream = new FileStream(Path, FileMode.Create, FileAccess.Write, FileShare.Read, 4096);
        }

        public string Path { get; private set; }

        public void WriteLine(string line)
        {
            if (line == null) return;
            byte[] bytes = Utf8NoBom.GetBytes(line + "\n");
            lock (_lock)
            {
                if (_stream == null) return;
                _stream.Write(bytes, 0, bytes.Length);
                _stream.Flush();
            }
        }

        public void Dispose()
        {
            lock (_lock)
            {
                if (_stream == null) return;
                try { _stream.Flush(); } catch (IOException) { }
                _stream.Dispose();
                _stream = null;
            }
        }
    }
}
