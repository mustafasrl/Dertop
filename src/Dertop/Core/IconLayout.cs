using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Dertop.Core
{
    public sealed class IconSpot
    {
        public IconSpot(string path, int x, int y) { Path = path; X = x; Y = y; }
        public string Path { get; }
        public int X { get; }
        public int Y { get; }
    }

    /// <summary>
    /// Reads and restores where the icons stand on the desktop, through the view that Explorer shows.
    /// Only a comfort: when Explorer does not answer, the files are still moved and put back.
    /// </summary>
    public static class IconLayout
    {
        private const uint AutoArrange = 0x1, PositionItem = 0x80, ForParsing = 0x8000;

        public static List<IconSpot> Read()
        {
            var spots = new List<IconSpot>();
            OnShellThread(() =>
            {
                var view = DesktopView(out var folder);
                ForEach(view, folder, (path, pidl) =>
                {
                    view.GetItemPosition(pidl, out var p);
                    spots.Add(new IconSpot(path, p.X, p.Y));
                });
            });
            return spots;
        }

        /// <param name="wait">How long Explorer may take to show files that have just come back, in ms.</param>
        public static void Restore(IReadOnlyList<IconSpot> spots, int wait = 3000)
        {
            // Icons of files that are gone for good must not hold up the others.
            var wanted = spots.Where(s => s.Path.StartsWith("::") || System.IO.File.Exists(s.Path) || System.IO.Directory.Exists(s.Path))
                .ToDictionary(s => s.Path, StringComparer.OrdinalIgnoreCase);
            if (wanted.Count == 0) return;
            OnShellThread(() =>
            {
                var view = DesktopView(out var folder);
                for (var waited = 0; waited < wait; waited += 100)
                {
                    var shown = 0;
                    ForEach(view, folder, (path, pidl) => { if (wanted.ContainsKey(path)) shown++; });
                    if (shown == wanted.Count) break;
                    Thread.Sleep(100);
                }

                // With auto arrange on, Explorer ignores positions; the order survives when it is turned on again.
                view.GetCurrentFolderFlags(out var flags);
                var arranged = (flags & AutoArrange) != 0;
                if (arranged) view.SetCurrentFolderFlags(AutoArrange, 0);
                try
                {
                    // All at once: one by one, an icon could be pushed aside by one that has not left yet.
                    var pidls = new List<IntPtr>();
                    var points = new List<Point>();
                    try
                    {
                        view.ItemCount(2, out var count);
                        for (var i = 0; i < count; i++)
                        {
                            view.Item(i, out var pidl);
                            if (wanted.TryGetValue(NameOf(folder, pidl), out var spot))
                            {
                                pidls.Add(pidl);
                                points.Add(new Point { X = spot.X, Y = spot.Y });
                            }
                            else Marshal.FreeCoTaskMem(pidl);
                        }
                        if (pidls.Count > 0)
                            view.SelectAndPositionItems((uint)pidls.Count, pidls.ToArray(), points.ToArray(), PositionItem);
                    }
                    finally { foreach (var p in pidls) Marshal.FreeCoTaskMem(p); }
                }
                finally { if (arranged) view.SetCurrentFolderFlags(AutoArrange, AutoArrange); }
            });
        }

        private static void OnShellThread(Action work)
        {
            var thread = new Thread(() =>
            {
                try { work(); }
                catch (Exception e) when (e is COMException || e is InvalidCastException || e is NullReferenceException || e is UnauthorizedAccessException)
                {
                    // Explorer is restarting or replaced by another shell: leave the icons alone.
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
        }

        private static void ForEach(IFolderView2 view, IShellFolder folder, Action<string, IntPtr> visit)
        {
            view.ItemCount(2, out var count); // 2: all items
            for (var i = 0; i < count; i++)
            {
                view.Item(i, out var pidl);
                try { visit(NameOf(folder, pidl), pidl); }
                finally { Marshal.FreeCoTaskMem(pidl); }
            }
        }

        private static string NameOf(IShellFolder folder, IntPtr pidl)
        {
            var buffer = Marshal.AllocCoTaskMem(272); // STRRET
            try
            {
                folder.GetDisplayNameOf(pidl, ForParsing, buffer);
                StrRetToBSTR(buffer, pidl, out var name);
                return name;
            }
            finally { Marshal.FreeCoTaskMem(buffer); }
        }

        private static IFolderView2 DesktopView(out IShellFolder folder)
        {
            var windows = (IShellWindows)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39")));
            object desktop = 0, none = null;
            var window = windows.FindWindowSW(ref desktop, ref none, 8, out _, 1);
            var service = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837");
            var browserId = typeof(IShellBrowser).GUID;
            ((IServiceProvider)window).QueryService(ref service, ref browserId, out var browser);
            ((IShellBrowser)browser).QueryActiveShellView(out var view);
            var folderId = typeof(IShellFolder).GUID;
            var result = (IFolderView2)view;
            result.GetFolder(ref folderId, out var f);
            folder = (IShellFolder)f;
            return result;
        }

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        private static extern void StrRetToBSTR(IntPtr strret, IntPtr pidl, [MarshalAs(UnmanagedType.BStr)] out string name);

        [StructLayout(LayoutKind.Sequential)]
        private struct Point { public int X, Y; }

        // Members named _n are never called; they only keep the others at their place in the table.

        [ComImport, Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        private interface IShellWindows
        {
            void _1(); void _2(); void _3(); void _4(); void _5(); void _6(); void _7(); void _8();
            [return: MarshalAs(UnmanagedType.IDispatch)]
            object FindWindowSW([MarshalAs(UnmanagedType.Struct)] ref object location, [MarshalAs(UnmanagedType.Struct)] ref object root,
                int kind, out int window, int options);
        }

        [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IServiceProvider
        {
            void QueryService(ref Guid service, ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object result);
        }

        [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellBrowser
        {
            void _1(); void _2(); void _3(); void _4(); void _5(); void _6(); void _7(); void _8(); void _9(); void _10(); void _11(); void _12();
            void QueryActiveShellView([MarshalAs(UnmanagedType.IUnknown)] out object view);
        }

        [ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellFolder
        {
            void _1(); void _2(); void _3(); void _4(); void _5(); void _6(); void _7(); void _8();
            void GetDisplayNameOf(IntPtr pidl, uint flags, IntPtr name);
        }

        [ComImport, Guid("1AF3A467-214F-4298-908E-06B03E0B39F9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFolderView2
        {
            void _1(); void _2();
            void GetFolder(ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object folder);
            void Item(int index, out IntPtr pidl);
            void ItemCount(uint flags, out int count);
            void _6(); void _7(); void _8();
            void GetItemPosition(IntPtr pidl, out Point position);
            void _10(); void _11(); void _12(); void _13();
            void SelectAndPositionItems(uint count, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] pidls,
                [MarshalAs(UnmanagedType.LPArray)] Point[] points, uint flags);
            void _15(); void _16(); void _17(); void _18(); void _19(); void _20(); void _21();
            void SetCurrentFolderFlags(uint mask, uint flags);
            void GetCurrentFolderFlags(out uint flags);
        }
    }
}
