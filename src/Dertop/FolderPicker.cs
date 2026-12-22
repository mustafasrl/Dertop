using System;
using System.Runtime.InteropServices;

namespace Dertop
{
    /// <summary>The Windows folder dialog; .NET Framework only wraps the old tree view.</summary>
    internal static class FolderPicker
    {
        /// <summary>Returns null when cancelled.</summary>
        public static string Show(IntPtr owner, string title)
        {
            var dialog = (IFileDialog)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")));
            dialog.SetOptions(0x20 | 0x40 | 0x800); // pick folders, file system only, must exist
            dialog.SetTitle(title);
            if (dialog.Show(owner) != 0) return null;
            dialog.GetResult(out var item);
            item.GetDisplayName(0x80058000, out var path);
            return path;
        }

        // Members named _n are never called; they only keep the others at their place in the table.

        [ComImport, Guid("42F85136-DB7E-439C-85F1-E4075D135FC8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileDialog
        {
            [PreserveSig] int Show(IntPtr owner);
            void _2(); void _3(); void _4(); void _5(); void _6();
            void SetOptions(uint options);
            void _8(); void _9(); void _10(); void _11(); void _12(); void _13(); void _14();
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            void _16(); void _17();
            void GetResult(out IShellItem item);
        }

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            void _1(); void _2();
            void GetDisplayName(uint kind, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        }
    }
}
