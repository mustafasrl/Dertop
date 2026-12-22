using System;
using System.IO;
using Dertop.Core;

namespace Dertop
{
    internal static class Lang
    {
        private static string File
        {
            get
            {
                var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
#if DEBUG
                root = Environment.GetEnvironmentVariable("DERTOP_TEST_ROOT") ?? root;
#endif
                return Path.Combine(root, "Dertop", "language.txt");
            }
        }

        /// <summary>The language chosen in the window wins over the Windows language.</summary>
        public static void Load()
        {
            try { if (System.IO.File.Exists(File)) Categories.Turkish = System.IO.File.ReadAllText(File).Trim() == "tr"; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } // the Windows language stays
        }

        public static void Switch()
        {
            Categories.Turkish = !Categories.Turkish;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(File));
                System.IO.File.WriteAllText(File, Categories.Turkish ? "tr" : "en");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } // lasts until the window closes
        }

        public static string T(string turkish, string english) => Categories.Turkish ? turkish : english;

        /// <summary>English only: "1 file", "2 files".</summary>
        public static string Files(int n) => n == 1 ? "1 file" : $"{n} files";
        public static string Items(int n) => n == 1 ? "1 item" : $"{n} items";
    }
}
