using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Dertop.Core
{
    public static class Categories
    {
        /// <summary>Screen texts and folder names follow the Windows display language.</summary>
        public static bool Turkish = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr";

        private static readonly List<string> TurkishNames = new List<string>(), EnglishNames = new List<string>();

        private static readonly Dictionary<string, int> ByExtension =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        // Files next to these may depend on them (or the other way round), so they stay.
        private static readonly HashSet<string> Programs = new HashSet<string>(
            "exe com bat cmd ps1 vbs jar dll ini".Split(' '), StringComparer.OrdinalIgnoreCase);

        private static readonly HashSet<string> Partials = new HashSet<string>(
            "crdownload part partial tmp download opdownload".Split(' '), StringComparer.OrdinalIgnoreCase);

        public static IReadOnlyList<string> All => Turkish ? TurkishNames : EnglishNames;
        public static string Shortcuts => Named("Shortcuts");
        public static string Installers => Named("Installers");
        private static string Named(string english) => All[EnglishNames.IndexOf(english)];

        /// <summary>The same folder's name in the other language.</summary>
        public static string OtherName(string name) =>
            Turkish ? EnglishNames[TurkishNames.IndexOf(name)] : TurkishNames[EnglishNames.IndexOf(name)];

        /// <summary>True for our folders in either language.</summary>
        public static bool IsOurFolder(string name) => TurkishNames.Contains(name) || EnglishNames.Contains(name);

        static Categories()
        {
            void Add(string turkish, string english, string extensions)
            {
                foreach (var e in extensions.Split(' ')) ByExtension.Add(e, TurkishNames.Count);
                TurkishNames.Add(turkish);
                EnglishNames.Add(english);
            }
            Add("Resimler", "Pictures", "jpg jpeg jfif png gif bmp webp heic heif avif tif tiff svg ico psd raw cr2 nef arw dng");
            Add("PDF", "PDF", "pdf");
            Add("Belgeler", "Documents", "doc docx docm dot dotx odt rtf txt md xls xlsx xlsm xlsb ods csv tsv ppt pptx pptm pps ppsx odp epub mobi one");
            Add("Videolar", "Videos", "mp4 mkv avi mov wmv webm m4v mpg mpeg flv 3gp m2ts srt vtt ass");
            Add("Sesler", "Audio", "mp3 wav flac m4a aac ogg opus wma aiff mid midi");
            Add("Arşivler", "Archives", "zip rar 7z tar gz tgz bz2 xz zst cab");
            Add("Kısayollar", "Shortcuts", "lnk url appref-ms");
            Add("Kurulumlar", "Installers", "msi msix msixbundle appx appxbundle appinstaller iso img");
            TurkishNames.Add("Diğer");
            EnglishNames.Add("Other");
        }

        private static string Extension(string path) => Path.GetExtension(path).TrimStart('.');

        public static string Of(string path) =>
            ByExtension.TryGetValue(Extension(path), out var i) ? All[i] : All.Last();

        public static bool IsProgram(string path) => Programs.Contains(Extension(path));
        public static bool IsExe(string path) => Extension(path).Equals("exe", StringComparison.OrdinalIgnoreCase);
        public static bool IsPartial(string path) => Partials.Contains(Extension(path));
    }
}
