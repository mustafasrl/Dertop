using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Dertop.Core
{
    /// <summary>
    /// One file per run. Every line reaches the disk before the step it describes,
    /// so a run that was cut short can still be undone. Windows file names cannot contain tabs.
    /// </summary>
    internal sealed class Journal : IDisposable
    {
        private readonly FileStream _stream;

        private Journal(FileStream stream) => _stream = stream;

        public string Path => _stream.Name;

        public static Journal Create(string folder)
        {
            Directory.CreateDirectory(folder);
            var path = FileMover.FreePath(System.IO.Path.Combine(folder, DateTime.UtcNow.Ticks.ToString("D19") + ".log"));
            return new Journal(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read));
        }

        public static Journal Continue(string path) =>
            new Journal(new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read));

        public static string Latest(string folder) =>
            Directory.Exists(folder)
                ? Directory.GetFiles(folder, "*.log").OrderBy(f => f, StringComparer.Ordinal).LastOrDefault()
                : null;

        public void Icon(IconSpot s) => Write("ICON", s.Path, s.X.ToString(CultureInfo.InvariantCulture), s.Y.ToString(CultureInfo.InvariantCulture));
        public void Folder(string path) => Write("DIR", path);
        public void Move(string from, string to) => Write("MOVE", from, to);
        public void Failed(string from, string to) => Write("FAIL", from, to);

        private void Write(params string[] parts)
        {
            var bytes = Encoding.UTF8.GetBytes(string.Join("\t", parts) + "\n");
            _stream.Write(bytes, 0, bytes.Length);
            if (parts[0] != "ICON") _stream.Flush(true); // reaches the disk with the first move
        }

        public static void Read(string path, out List<string> folders, out List<KeyValuePair<string, string>> moves, out List<IconSpot> icons)
        {
            icons = new List<IconSpot>();
            folders = new List<string>();
            moves = new List<KeyValuePair<string, string>>();
            var text = File.ReadAllText(path, Encoding.UTF8);
            // A last line without its line end was cut off: the step after it never started.
            foreach (var line in text.Substring(0, text.LastIndexOf('\n') + 1).Split('\n'))
            {
                var p = line.Split('\t');
                if (p[0] == "ICON") icons.Add(new IconSpot(p[1], int.Parse(p[2], CultureInfo.InvariantCulture), int.Parse(p[3], CultureInfo.InvariantCulture)));
                else if (p[0] == "DIR") folders.Add(p[1]);
                else if (p[0] == "MOVE") moves.Add(new KeyValuePair<string, string>(p[1], p[2]));
                else if (p[0] == "FAIL") moves.Remove(new KeyValuePair<string, string>(p[1], p[2]));
            }
        }

        public void Dispose() => _stream.Dispose();
    }
}
