using System.IO;
using System.Runtime.InteropServices;

namespace Dertop.Core
{
    public enum StayReason { Folder, Program, Downloading, Shared, InUse, NoPermission, Missing, Failed }

    internal static class FileMover
    {
        private const uint WriteThrough = 0x8;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "MoveFileExW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool MoveFileEx(string from, string to, uint flags);

        /// <summary>
        /// Renames within one volume. Unlike File.Move it never falls back to copy + delete,
        /// and it never replaces an existing file. Returns null on success.
        /// </summary>
        public static StayReason? Move(string from, string to)
        {
            if (MoveFileEx(from, to, WriteThrough)) return null;
            switch (Marshal.GetLastWin32Error())
            {
                case 2: case 3: return StayReason.Missing;
                case 5: return StayReason.NoPermission;
                case 32: case 33: return StayReason.InUse;
                default: return StayReason.Failed;
            }
        }

        /// <summary>"a.pdf", then "a (2).pdf", "a (3).pdf"...</summary>
        public static string FreePath(string path)
        {
            var dir = Path.GetDirectoryName(path);
            var name = Path.GetFileNameWithoutExtension(path);
            var ext = Path.GetExtension(path);
            for (var n = 2; File.Exists(path) || Directory.Exists(path); n++)
                path = Path.Combine(dir, $"{name} ({n}){ext}");
            return path;
        }
    }
}
