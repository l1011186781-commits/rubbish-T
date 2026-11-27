using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace OmniUninstaller
{
    internal static class NativeMethods
    {
        // --- DWM Acrylic & Dark Window Frame ---
        private enum AccentState
        {
            ACCENT_DISABLED = 0,
            ACCENT_ENABLE_GRADIENT = 1,
            ACCENT_ENABLE_TRANSPARENTGRADIENT = 2,
            ACCENT_ENABLE_BLURBEHIND = 3,
            ACCENT_ENABLE_ACRYLICBLURBEHIND = 4,
            ACCENT_INVALID_STATE = 5
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct AccentPolicy
        {
            public AccentState AccentState;
            public int AccentFlags;
            public uint GradientColor;
            public int AnimationId;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WindowCompositionAttributeData
        {
            public int Attribute;
            public IntPtr Data;
            public int SizeOfData;
        }

        [DllImport("user32.dll")]
        private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private const int WCA_ACCENT_POLICY = 19;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWCP_ROUND = 2;

        [StructLayout(LayoutKind.Sequential)]
        public struct MARGINS
        {
            public int LeftWidth;
            public int RightWidth;
            public int TopHeight;
            public int BottomHeight;
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmExtendFrameIntoClientArea(IntPtr hWnd, ref MARGINS pMarInset);

        [DllImport("user32.dll")]
        public static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        public const int WM_NCLBUTTONDOWN = 0x00A1;
        public const int HTCAPTION = 2;

        public static void ApplyModernFramelessDwm(IntPtr hwnd, bool darkMode)
        {
            if (hwnd == IntPtr.Zero)
                return;

            try
            {
                int dark = darkMode ? 1 : 0;
                if (DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int)) != 0)
                    DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref dark, sizeof(int));

                int corner = DWMWCP_ROUND;
                DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));

                // 1px DWM shadow margin restores crisp drop shadow on borderless sizable WinForms windows
                MARGINS m = new MARGINS { LeftWidth = 1, RightWidth = 1, TopHeight = 1, BottomHeight = 1 };
                DwmExtendFrameIntoClientArea(hwnd, ref m);
            }
            catch
            {
            }
        }

        public static void BeginWindowDrag(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero)
                return;
            try
            {
                ReleaseCapture();
                SendMessage(hwnd, WM_NCLBUTTONDOWN, new IntPtr(HTCAPTION), IntPtr.Zero);
            }
            catch
            {
            }
        }

        public static bool EnableWindowAcrylic(IntPtr hwnd, byte alpha, byte r, byte g, byte b)
        {
            if (hwnd == IntPtr.Zero)
                return false;

            try
            {
                int dark = 1;
                if (DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int)) != 0)
                    DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref dark, sizeof(int));

                int corner = DWMWCP_ROUND;
                DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));
            }
            catch
            {
            }

            try
            {
                // GradientColor uses AABBGGRR byte order
                uint abgr = ((uint)alpha << 24) | ((uint)b << 16) | ((uint)g << 8) | r;
                AccentPolicy accent = new AccentPolicy();
                accent.AccentState = AccentState.ACCENT_ENABLE_ACRYLICBLURBEHIND;
                accent.AccentFlags = 2;
                accent.GradientColor = abgr;

                int size = Marshal.SizeOf(accent);
                IntPtr ptr = Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.StructureToPtr(accent, ptr, false);
                    WindowCompositionAttributeData data = new WindowCompositionAttributeData();
                    data.Attribute = WCA_ACCENT_POLICY;
                    data.SizeOfData = size;
                    data.Data = ptr;
                    return SetWindowCompositionAttribute(hwnd, ref data) != 0;
                }
                finally
                {
                    Marshal.FreeHGlobal(ptr);
                }
            }
            catch
            {
                return false;
            }
        }

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int SHLoadIndirectString(
            string pszSource,
            StringBuilder pszOutBuf,
            int cchOutBuf,
            IntPtr ppvReserved);

        public static string ResolveIndirectString(string source)
        {
            if (string.IsNullOrEmpty(source))
                return source;
            if (!source.StartsWith("@{", StringComparison.Ordinal) &&
                !source.StartsWith("@", StringComparison.Ordinal))
                return source;

            try
            {
                StringBuilder sb = new StringBuilder(512);
                int hr = SHLoadIndirectString(source, sb, sb.Capacity, IntPtr.Zero);
                if (hr == 0 && sb.Length > 0)
                    return sb.ToString();
            }
            catch
            {
            }
            return source;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SHGetFileInfo(
            string pszPath,
            uint dwFileAttributes,
            ref SHFILEINFO psfi,
            uint cbSizeFileInfo,
            uint uFlags);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int ExtractIconEx(
            string lpszFile,
            int nIconIndex,
            IntPtr[] phiconLarge,
            IntPtr[] phiconSmall,
            int nIcons);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            public string szTypeName;
        }

        private const uint SHGFI_ICON = 0x000000100;
        private const uint SHGFI_SMALLICON = 0x000000001;
        private const uint SHGFI_USEFILEATTRIBUTES = 0x000000010;

        public static Icon TryExtractSmallIcon(string path, int iconIndex)
        {
            if (string.IsNullOrEmpty(path))
                return null;
            try
            {
                if (iconIndex != 0)
                {
                    IntPtr[] smallIcons = new IntPtr[1];
                    int count = ExtractIconEx(path, iconIndex, null, smallIcons, 1);
                    if (count > 0 && smallIcons[0] != IntPtr.Zero)
                    {
                        try
                        {
                            using (Icon tmp = Icon.FromHandle(smallIcons[0]))
                            {
                                return (Icon)tmp.Clone();
                            }
                        }
                        finally
                        {
                            DestroyIcon(smallIcons[0]);
                        }
                    }
                }

                SHFILEINFO shfi = new SHFILEINFO();
                IntPtr res = SHGetFileInfo(path, 0, ref shfi, (uint)Marshal.SizeOf(typeof(SHFILEINFO)),
                    SHGFI_ICON | SHGFI_SMALLICON);
                if (res != IntPtr.Zero && shfi.hIcon != IntPtr.Zero)
                {
                    try
                    {
                        using (Icon tmp = Icon.FromHandle(shfi.hIcon))
                        {
                            return (Icon)tmp.Clone();
                        }
                    }
                    finally
                    {
                        DestroyIcon(shfi.hIcon);
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        // --- MSI Enumeration via msi.dll ---
        public const int MSIINSTALLCONTEXT_USERMANAGED = 1;
        public const int MSIINSTALLCONTEXT_USERUNMANAGED = 2;
        public const int MSIINSTALLCONTEXT_MACHINE = 4;
        public const int MSIINSTALLCONTEXT_ALL = 7;

        [DllImport("msi.dll", CharSet = CharSet.Unicode)]
        public static extern int MsiEnumProductsEx(
            string szProductCode,
            string szUserSid,
            int dwContext,
            int dwIndex,
            StringBuilder szInstalledProductCode,
            out int pdwInstalledContext,
            StringBuilder szSid,
            ref int pcchSid);

        [DllImport("msi.dll", CharSet = CharSet.Unicode)]
        public static extern int MsiGetProductInfoEx(
            string szProductCode,
            string szUserSid,
            int dwContext,
            string szProperty,
            StringBuilder szValue,
            ref int pcchValue);

        // --- Shell Link (.lnk) COM Interop ---
        [ComImport]
        [Guid("00021401-0000-0000-C000-000000000046")]
        private class ShellLink
        {
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("000214F9-0000-0000-C000-000000000046")]
        private interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, IntPtr pfd, int fFlags);
            void GetIDList(out IntPtr ppidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            void GetHotkey(out short pwHotkey);
            void SetHotkey(short wHotkey);
            void GetShowCmd(out int piShowCmd);
            void SetShowCmd(int iShowCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, int dwReserved);
            void Resolve(IntPtr hwnd, int fFlags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }

        [ComImport]
        [Guid("0000010b-0000-0000-C000-000000000046")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPersistFile
        {
            void GetClassID(out Guid pClassID);
            [PreserveSig]
            int IsDirty();
            void Load([In, MarshalAs(UnmanagedType.LPWStr)] string pszFileName, uint dwMode);
            void Save([In, MarshalAs(UnmanagedType.LPWStr)] string pszFileName, [In, MarshalAs(UnmanagedType.Bool)] bool fRemember);
            void SaveCompleted([In, MarshalAs(UnmanagedType.LPWStr)] string pszFileName);
            void GetCurFile([In, MarshalAs(UnmanagedType.LPWStr)] string ppszFileName);
        }

        public static string ResolveShortcutTarget(string lnkPath, out string arguments)
        {
            arguments = "";
            if (string.IsNullOrEmpty(lnkPath) || !System.IO.File.Exists(lnkPath))
                return null;

            IShellLinkW link = null;
            try
            {
                link = (IShellLinkW)new ShellLink();
                IPersistFile file = (IPersistFile)link;
                file.Load(lnkPath, 0);
                StringBuilder sbPath = new StringBuilder(520);
                link.GetPath(sbPath, sbPath.Capacity, IntPtr.Zero, 0);
                StringBuilder sbArgs = new StringBuilder(520);
                link.GetArguments(sbArgs, sbArgs.Capacity);
                arguments = sbArgs.ToString();
                string target = sbPath.ToString();
                if (!string.IsNullOrEmpty(target))
                    target = Environment.ExpandEnvironmentVariables(target);
                return target;
            }
            catch
            {
                return null;
            }
                finally
                {
                    if (link != null)
                    {
                        try { Marshal.FinalReleaseComObject(link); } catch { }
                    }
                }
        }

        // --- Recycle Bin Query & Empty ---
        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        private struct SHQUERYRBINFO
        {
            public int cbSize;
            public long i64Size;
            public long i64NumItems;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHQueryRecycleBin(string pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHEmptyRecycleBin(IntPtr hwnd, string pszRootPath, uint dwFlags);

        private const uint SHERB_NOCONFIRMATION = 0x00000001;
        private const uint SHERB_NOPROGRESSUI = 0x00000002;
        private const uint SHERB_NOSOUND = 0x00000004;

        public static bool TryQueryRecycleBin(out long sizeBytes, out long itemCount)
        {
            sizeBytes = 0;
            itemCount = 0;
            try
            {
                SHQUERYRBINFO info = new SHQUERYRBINFO();
                info.cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO));
                int hr = SHQueryRecycleBin(null, ref info);
                if (hr == 0)
                {
                    sizeBytes = Math.Max(0, info.i64Size);
                    itemCount = Math.Max(0, info.i64NumItems);
                    return true;
                }
            }
            catch
            {
            }
            return false;
        }

        public static bool TryEmptyRecycleBin(IntPtr hwnd, out int hresult)
        {
            hresult = -1;
            try
            {
                hresult = SHEmptyRecycleBin(hwnd, null, SHERB_NOCONFIRMATION | SHERB_NOPROGRESSUI | SHERB_NOSOUND);
                return hresult == 0;
            }
            catch
            {
                return false;
            }
        }
    }
}
