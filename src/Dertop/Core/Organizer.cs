using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace Dertop.Core
{
    public sealed class Item
    {
        public Item(string path, string category, string folder = null) { Path = path; Category = category; Folder = folder; }
        public string Path { get; }
        public string Category { get; }
        /// <summary>Where it was moved to; null before that.</summary>
        public string Folder { get; }
    }

    public sealed class Stay
    {
        public Stay(string path, StayReason reason) { Path = path; Reason = reason; }
        public string Path { get; }
        public StayReason Reason { get; }
    }

    public sealed class Scan
    {
        public List<Item> Items { get; } = new List<Item>();
        public List<Stay> Stays { get; } = new List<Stay>();
    }

    public sealed class Result
    {
        public List<Item> Done { get; } = new List<Item>();
        public List<Stay> Stays { get; } = new List<Stay>();
    }

    public sealed class Organizer
    {
        private readonly string _folder, _shared, _journals;
        private string _current; // journal of the last run of this session that moved something

        private readonly bool _downloads;

        /// <summary>Set for the desktop only: where the icons stand, before a run and again after its undo.</summary>
        public Func<List<IconSpot>> ReadIcons { get; set; }
        public Action<List<IconSpot>> RestoreIcons { get; set; }

        /// <param name="shared">The desktop of all users, or null.</param>
        /// <param name="downloads">Loose .exe files are setup files here.</param>
        public Organizer(string folder, string shared, string journals, bool downloads = false)
        {
            _folder = folder;
            _shared = shared;
            _journals = journals;
            _downloads = downloads;
        }

        private static string Journals(string name) => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Dertop", name);

        public static Organizer Desktop() => new Organizer(
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
            Journals("journal"))
        {
            ReadIcons = IconLayout.Read,
            RestoreIcons = icons => IconLayout.Restore(icons)
        };

        public static Organizer Downloads() => new Organizer(DownloadsPath(), null, Journals("journal-downloads"), true);

        /// <summary>Any other folder. The desktop and the downloads folder keep their own rules and undo records.</summary>
        public static Organizer For(string folder)
        {
            if (Same(folder, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory))) return Desktop();
            if (Same(folder, DownloadsPath())) return Downloads();
            return new Organizer(folder, null, Journals("journal-" + Key(folder)));
        }

        /// <summary>A short, stable name for a folder's undo records.</summary>
        public static string Key(string folder)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(Trim(folder).ToUpperInvariant())), 0, 8).Replace("-", "");
        }

        /// <summary>Windows, programs and projects stop working when their files are sorted away.</summary>
        public static bool IsProtected(string folder)
        {
            var path = Trim(folder);
            if (Same(path, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))
                || Same(path, Path.GetPathRoot(Environment.SystemDirectory))) return true;
            foreach (var special in new[]
            {
                Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
                Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData
            })
            {
                var root = Environment.GetFolderPath(special);
                if (root != "" && (path + "\\").StartsWith(Trim(root) + "\\", StringComparison.OrdinalIgnoreCase)) return true;
            }
            return HoldsProgram(path);
        }

        public static bool HoldsProgram(string folder) =>
            new DirectoryInfo(folder).EnumerateFileSystemInfos().Any(e =>
                e.Name.Equals(".git", StringComparison.OrdinalIgnoreCase)
                || new[] { ".dll", ".sln", ".csproj" }.Contains(e.Extension.ToLowerInvariant())
                || e.Name.Equals("package.json", StringComparison.OrdinalIgnoreCase));

        private static string Trim(string path) => path.TrimEnd('\\');
        private static bool Same(string a, string b) => Trim(a).Equals(Trim(b), StringComparison.OrdinalIgnoreCase);

        private static string DownloadsPath()
        {
            SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out var path);
            return path;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        private static extern void SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out string path);

        public Scan Scan()
        {
            var scan = new Scan();
            var entries = Visible(_folder).ToList();
            var downloading = entries.Any(e => Categories.IsPartial(e.Name));
            foreach (var entry in entries)
            {
                if (entry is DirectoryInfo)
                {
                    if (!Categories.IsOurFolder(entry.Name)) scan.Stays.Add(new Stay(entry.FullName, StayReason.Folder));
                }
                // A browser may keep an empty file under the final name until its download ends.
                else if (downloading && ((FileInfo)entry).Length == 0)
                    scan.Stays.Add(new Stay(entry.FullName, StayReason.Downloading));
                // A loose .exe in the downloads folder is almost always a setup file. Not this app, though.
                else if (_downloads && Categories.IsExe(entry.Name) && !IsThisApp(entry.FullName))
                    scan.Items.Add(new Item(entry.FullName, Categories.Installers));
                else if (Categories.IsProgram(entry.Name)) scan.Stays.Add(new Stay(entry.FullName, StayReason.Program));
                else if (Categories.IsPartial(entry.Name)) scan.Stays.Add(new Stay(entry.FullName, StayReason.Downloading));
                else scan.Items.Add(new Item(entry.FullName, Categories.Of(entry.Name)));
            }
            foreach (var entry in Visible(_shared))
            {
                if (entry is FileInfo && Categories.Of(entry.Name) == Categories.Shortcuts)
                    scan.Items.Add(new Item(entry.FullName, Categories.Shortcuts));
                else scan.Stays.Add(new Stay(entry.FullName, StayReason.Shared));
            }
            return scan;
        }

        private static bool IsThisApp(string path) =>
            path.Equals(System.Reflection.Assembly.GetExecutingAssembly().Location, StringComparison.OrdinalIgnoreCase);

        public string CategoryOf(string path) =>
            _downloads && Categories.IsExe(path) ? Categories.Installers : Categories.Of(path);

        private static IEnumerable<FileSystemInfo> Visible(string folder) =>
            Directory.Exists(folder)
                ? new DirectoryInfo(folder).GetFileSystemInfos()
                    .Where(e => (e.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0)
                : Enumerable.Empty<FileSystemInfo>();

        /// <param name="continueLast">Adds to the last run, so one undo puts both back.</param>
        public Result Organize(Action<int, int, string> progress = null, bool continueLast = false)
        {
            var last = continueLast && File.Exists(_current) ? _current : null;
            var scan = Scan();
            var result = new Result();
            result.Stays.AddRange(scan.Stays);
            if (scan.Items.Count == 0) return result;

            var folders = new Dictionary<string, string>();
            using (var journal = last == null ? Journal.Create(_journals) : Journal.Continue(last))
            {
                _current = journal.Path;
                if (last == null && ReadIcons != null)
                    foreach (var icon in ReadIcons()) journal.Icon(icon);
                for (var i = 0; i < scan.Items.Count; i++)
                {
                    var item = scan.Items[i];
                    progress?.Invoke(i, scan.Items.Count, item.Category);
                    if (!folders.TryGetValue(item.Category, out var folder))
                        folders[item.Category] = folder = OpenFolder(item.Category, journal);

                    var target = FileMover.FreePath(Path.Combine(folder, Path.GetFileName(item.Path)));
                    journal.Move(item.Path, target);
                    var problem = FileMover.Move(item.Path, target);
                    if (problem == null) result.Done.Add(new Item(item.Path, item.Category, folder));
                    else
                    {
                        journal.Failed(item.Path, target);
                        result.Stays.Add(new Stay(item.Path, problem.Value));
                    }
                }
                progress?.Invoke(scan.Items.Count, scan.Items.Count, null);
            }
            // Nothing moved: drop the folders and the journal this run created.
            if (result.Done.Count == 0 && last == null) Undo();
            return result;
        }

        private string OpenFolder(string category, Journal journal)
        {
            var path = Path.Combine(_folder, category);
            if (Directory.Exists(path)) return path;
            // After a change of language, keep using the folder that is already there.
            var other = Path.Combine(_folder, Categories.OtherName(category));
            if (Directory.Exists(other)) return other;
            path = FileMover.FreePath(path); // a file may already have this name
            journal.Folder(path);
            Directory.CreateDirectory(path);
            return path;
        }

        public bool CanUndo => Journal.Latest(_journals) != null;

        /// <summary>The files that undo would put back.</summary>
        public List<Item> LastRun()
        {
            var path = Journal.Latest(_journals);
            if (path == null) return new List<Item>();
            Journal.Read(path, out _, out var moves, out _);
            return moves.Where(m => File.Exists(m.Value)).Select(m => new Item(m.Value, CategoryOf(m.Value))).ToList();
        }

        /// <summary>Puts the last run back. Can be repeated: files that are already back are skipped.</summary>
        public Result Undo(Action<int, int, string> progress = null)
        {
            var result = new Result();
            var path = Journal.Latest(_journals);
            if (path == null) return result;
            Journal.Read(path, out var folders, out var moves, out var icons);

            var retry = false; // only for problems that can go away; the rest must not block older runs
            for (var i = moves.Count - 1; i >= 0; i--)
            {
                string original = moves[i].Key, current = moves[i].Value;
                progress?.Invoke(moves.Count - 1 - i, moves.Count, null);
                if (!File.Exists(current))
                {
                    if (!File.Exists(original)) result.Stays.Add(new Stay(current, StayReason.Missing));
                    continue;
                }
                var problem = FileMover.Move(current, FileMover.FreePath(original));
                if (problem == null) result.Done.Add(new Item(original, CategoryOf(original)));
                else
                {
                    retry |= problem != StayReason.NoPermission;
                    result.Stays.Add(new Stay(current, problem.Value));
                }
            }
            if (retry) return result; // keep the journal so the user can try again

            foreach (var folder in folders)
            {
                try
                {
                    if (!Directory.Exists(folder) || Directory.EnumerateFileSystemEntries(folder).Any()) continue;
                    File.SetAttributes(folder, FileAttributes.Directory); // OneDrive marks folders read-only
                    Directory.Delete(folder);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    // In use: an empty folder left behind is harmless, every file is already back.
                }
            }
            File.Delete(path);
            if (icons.Count > 0 && result.Done.Count > 0) RestoreIcons?.Invoke(icons);
            return result;
        }
    }
}
