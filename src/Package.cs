using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace BlackBox
{
    /// <summary>
    /// What goes into one zip. Filled on the main thread with things already in hand (texts, snapshots, paths) and
    /// written on any thread. A file that fails costs only itself: the reason is written in its place.
    /// </summary>
    internal sealed class Package
    {
        private const long LongestLog = 16L * 1024L * 1024L;

        private readonly List<KeyValuePair<string, Action<Stream>>> _files = new List<KeyValuePair<string, Action<Stream>>>();
        private readonly HashSet<string> _names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly string _profile;

        internal Package(string profile)
        {
            _profile = profile;
        }

        internal void AddText(string name, string text) => AddLines(name, (text ?? "").Split('\n'), trailing: false);

        internal void AddLines(string name, IEnumerable<string> lines) => AddLines(name, lines, trailing: true);

        private void AddLines(string name, IEnumerable<string> lines, bool trailing)
        {
            Add(name, stream =>
            {
                using (var writer = Writer(stream))
                {
                    bool first = true;
                    foreach (string line in lines)
                    {
                        if (!first)
                            writer.Write('\n');
                        first = false;
                        writer.Write(Scrubber.Clean(line, _profile));
                    }
                    if (trailing && !first)
                        writer.Write('\n');
                }
            });
        }

        internal void AddBytes(string name, byte[] data) => Add(name, stream => stream.Write(data, 0, data.Length));

        /// <summary>Bytes held gzipped, unzipped into their place.</summary>
        internal void AddGzip(string name, byte[] gzip) => AddGzip(name, () => gzip);

        /// <summary>The same, asked for when the zip is written, on that thread.</summary>
        internal void AddGzip(string name, Func<byte[]> gzip) => Add(name, stream =>
        {
            using (var source = new GZipStream(new MemoryStream(gzip()), CompressionMode.Decompress))
                source.CopyTo(stream);
        });

        /// <summary>A file as it is; left out when it doesn't exist.</summary>
        internal void AddCopy(string name, string path)
        {
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
                Add(name, stream =>
                {
                    using (var source = Open(path))
                        source.CopyTo(stream);
                });
        }

        /// <summary>A log file, scrubbed, and only its end when it is very long; left out when it doesn't exist.</summary>
        internal void AddLog(string name, string path)
        {
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
                AddLines(name, Tail(path));
        }

        /// <summary>Everything in another zip, under a folder. Scrubbed already, when it was written.</summary>
        internal void AddZip(string folder, string path)
        {
            using (var file = Open(path))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Read))
                foreach (var entry in zip.Entries)
                {
                    if (entry.FullName.EndsWith("/"))
                        continue;
                    string name = entry.FullName;
                    Add(folder + "/" + name, stream =>
                    {
                        using (var file2 = Open(path))
                        using (var again = new ZipArchive(file2, ZipArchiveMode.Read))
                        using (var source = again.GetEntry(name).Open())
                            source.CopyTo(stream);
                    });
                }
        }

        private void Add(string name, Action<Stream> write)
        {
            string unique = name;
            for (int i = 2; !_names.Add(unique); i++)
                unique = Path.ChangeExtension(name, null) + "-" + i + Path.GetExtension(name);
            _files.Add(new KeyValuePair<string, Action<Stream>>(unique, write));
        }

        /// <summary>Writes the zip, beside its place first so that a half-written one is never taken for whole.</summary>
        internal void Write(string path)
        {
            string temp = path + ".tmp";
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            try
            {
                using (var zip = new ZipArchive(File.Create(temp), ZipArchiveMode.Create))
                    foreach (var file in _files)
                    {
                        string failure = null;
                        using (var stream = zip.CreateEntry(file.Key, CompressionLevel.Fastest).Open())
                            try { file.Value(stream); }
                            catch (Exception e) { failure = e.ToString(); }
                        if (failure != null)
                            using (var writer = Writer(zip.CreateEntry(file.Key + ".error.txt").Open()))
                                writer.Write(Scrubber.Clean(failure, _profile));
                    }
                if (File.Exists(path))
                    File.Delete(path);
                File.Move(temp, path);
            }
            catch
            {
                try { File.Delete(temp); } catch { }
                throw;
            }
        }

        private static StreamWriter Writer(Stream stream) => new StreamWriter(stream, new UTF8Encoding(false));

        // The game and BepInEx hold their logs open.
        internal static FileStream Open(string path) => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

        private static IEnumerable<string> Tail(string path)
        {
            using (var stream = Open(path))
            {
                long skip = Math.Max(0, stream.Length - LongestLog);
                stream.Seek(skip, SeekOrigin.Begin);
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    if (skip > 0)
                    {
                        reader.ReadLine();
                        yield return "[... first " + skip / 1024 + " KB left out ...]";
                    }
                    for (string line = reader.ReadLine(); line != null; line = reader.ReadLine())
                        yield return line;
                }
            }
        }
    }
}
