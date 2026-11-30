using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace OmniUninstaller
{
    internal static class PathHelper
    {
        private const int FindExInfoBasic = 1;
        private const int FindExSearchNameMatch = 0;
        private const int FIND_FIRST_EX_LARGE_FETCH = 2;
        private const int FILE_ATTRIBUTE_DIRECTORY = 0x10;
        private const int FILE_ATTRIBUTE_REPARSE_POINT = 0x400;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WIN32_FIND_DATA
        {
            public uint dwFileAttributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftCreationTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftLastAccessTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftLastWriteTime;
            public uint nFileSizeHigh;
            public uint nFileSizeLow;
            public uint dwReserved0;
            public uint dwReserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string cFileName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)]
            public string cAlternateFileName;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr FindFirstFileEx(
            string lpFileName,
            int fInfoLevelId,
            out WIN32_FIND_DATA lpFindFileData,
            int fSearchOp,
            IntPtr lpSearchFilter,
            int dwAdditionalFlags);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool FindNextFile(IntPtr hFindFile, out WIN32_FIND_DATA lpFindFileData);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FindClose(IntPtr hFindFile);

        private static readonly HashSet<string> ProtectedPaths = BuildProtectedPaths();

        private static HashSet<string> BuildProtectedPaths()
        {
            HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string[] envs = new string[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                Environment.GetFolderPath(Environment.SpecialFolder.System),
                Environment.GetFolderPath(Environment.SpecialFolder.SystemX86),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)
            };
            foreach (string p in envs)
            {
                string norm = NormalizePath(p);
                if (!string.IsNullOrEmpty(norm))
                    set.Add(norm);
            }
            string localPrograms = NormalizePath(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"));
            if (!string.IsNullOrEmpty(localPrograms))
                set.Add(localPrograms);
            string windowsApps = NormalizePath(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps"));
            if (!string.IsNullOrEmpty(windowsApps))
                set.Add(windowsApps);
            return set;
        }

        public static string NormalizePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return "";
            try
            {
                string cleaned = path.Trim().Trim('"', '\'');
                cleaned = Environment.ExpandEnvironmentVariables(cleaned);
                if (cleaned.Length >= 3 && cleaned.EndsWith("\\") && cleaned[1] == ':' && cleaned.Length > 3)
                    cleaned = cleaned.TrimEnd('\\');
                return Path.GetFullPath(cleaned).TrimEnd('\\');
            }
            catch
            {
                return path.Trim().Trim('"', '\'').TrimEnd('\\');
            }
        }

        public static bool IsProtectedSystemDirectory(string path)
        {
            string norm = NormalizePath(path);
            if (string.IsNullOrEmpty(norm))
                return true;
            if (norm.Length <= 3 && norm.Length >= 2 && norm[1] == ':')
                return true;
            if (ProtectedPaths.Contains(norm))
                return true;

            string winDir = NormalizePath(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            if (!string.IsNullOrEmpty(winDir))
            {
                if (string.Equals(norm, winDir, StringComparison.OrdinalIgnoreCase) ||
                    norm.StartsWith(winDir + "\\", StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            string downloads = NormalizePath(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));
            if (!string.IsNullOrEmpty(downloads) && string.Equals(norm, downloads, StringComparison.OrdinalIgnoreCase))
                return true;

            return false;
        }

        public static bool IsSharedLandingDirectory(string path)
        {
            if (IsProtectedSystemDirectory(path))
                return true;
            string name = Path.GetFileName(NormalizePath(path));
            if (string.IsNullOrEmpty(name))
                return true;
            return string.Equals(name, "Downloads", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "下载", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "下载位置", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "Desktop", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "桌面", StringComparison.OrdinalIgnoreCase);
        }

        public static string ExtractExecutablePath(string commandLine)
        {
            string exe;
            string args;
            if (SplitCommandLine(commandLine, out exe, out args))
                return exe;
            return "";
        }

        public static bool SplitCommandLine(string commandLine, out string exePath, out string arguments)
        {
            exePath = "";
            arguments = "";
            if (string.IsNullOrWhiteSpace(commandLine))
                return false;

            string s = Environment.ExpandEnvironmentVariables(commandLine.Trim());

            // Quoted path at start
            if (s.StartsWith("\"", StringComparison.Ordinal))
            {
                int endQuote = s.IndexOf('"', 1);
                if (endQuote > 1)
                {
                    exePath = s.Substring(1, endQuote - 1).Trim();
                    arguments = s.Substring(endQuote + 1).Trim();
                    return !string.IsNullOrEmpty(exePath);
                }
            }

            // Unquoted: try matching an existing file path across space boundaries
            int idx = 0;
            while (idx < s.Length)
            {
                int spaceIdx = s.IndexOf(' ', idx);
                if (spaceIdx < 0)
                {
                    exePath = s;
                    arguments = "";
                    return true;
                }

                string candidate = s.Substring(0, spaceIdx);
                if (candidate.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                    candidate.EndsWith(".bat", StringComparison.OrdinalIgnoreCase) ||
                    candidate.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) ||
                    candidate.EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
                {
                    if (File.Exists(candidate) || !candidate.Contains("\\"))
                    {
                        exePath = candidate;
                        arguments = s.Substring(spaceIdx + 1).Trim();
                        return true;
                    }
                }
                idx = spaceIdx + 1;
            }

            int firstSpace = s.IndexOf(' ');
            if (firstSpace > 0)
            {
                exePath = s.Substring(0, firstSpace);
                arguments = s.Substring(firstSpace + 1).Trim();
            }
            else
            {
                exePath = s;
            }
            return !string.IsNullOrEmpty(exePath);
        }

        public static void ParseDisplayIcon(string displayIcon, out string iconPath, out int iconIndex)
        {
            iconPath = "";
            iconIndex = 0;
            if (string.IsNullOrWhiteSpace(displayIcon))
                return;

            string raw = Environment.ExpandEnvironmentVariables(displayIcon.Trim());
            int lastComma = raw.LastIndexOf(',');
            if (lastComma > 0)
            {
                string maybeIdx = raw.Substring(lastComma + 1).Trim();
                int parsedIdx;
                if (int.TryParse(maybeIdx, out parsedIdx))
                {
                    iconIndex = parsedIdx;
                    raw = raw.Substring(0, lastComma).Trim();
                }
            }
            iconPath = raw.Trim('"', '\'');
        }

        public static string InferInstallLocation(string installLocation, string uninstallCommand, string displayIcon)
        {
            string normLoc = NormalizePath(installLocation);
            if (!string.IsNullOrEmpty(normLoc) && Directory.Exists(normLoc) && !IsProtectedSystemDirectory(normLoc))
                return normLoc;

            string exe = ExtractExecutablePath(uninstallCommand);
            if (!string.IsNullOrEmpty(exe) && !IsGenericSystemLauncher(exe))
            {
                string fullExe = NormalizePath(exe);
                if (File.Exists(fullExe))
                {
                    string dir = Path.GetDirectoryName(fullExe);
                    if (!string.IsNullOrEmpty(dir) && !IsProtectedSystemDirectory(dir))
                        return NormalizePath(dir);
                }
            }

            string iconPath;
            int iconIdx;
            ParseDisplayIcon(displayIcon, out iconPath, out iconIdx);
            if (!string.IsNullOrEmpty(iconPath) && !IsGenericSystemLauncher(iconPath))
            {
                string fullIcon = NormalizePath(iconPath);
                if (File.Exists(fullIcon))
                {
                    string dir = Path.GetDirectoryName(fullIcon);
                    if (!string.IsNullOrEmpty(dir) && !IsProtectedSystemDirectory(dir))
                        return NormalizePath(dir);
                }
            }
            return normLoc;
        }

        public static bool IsGenericSystemLauncher(string exePath)
        {
            if (string.IsNullOrEmpty(exePath))
                return true;
            string name = Path.GetFileName(exePath).ToLowerInvariant();
            return name == "msiexec.exe" || name == "rundll32.exe" ||
                   name == "cmd.exe" || name == "powershell.exe" ||
                   name == "pwsh.exe" || name == "wscript.exe" ||
                   name == "cscript.exe" || name == "explorer.exe" ||
                   name == "control.exe" || name == "winget.exe";
        }

        public static string FormatInstallDate(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return "";
            string t = raw.Trim();
            if (t.Length == 8)
            {
                int y, m, d;
                if (int.TryParse(t.Substring(0, 4), out y) &&
                    int.TryParse(t.Substring(4, 2), out m) &&
                    int.TryParse(t.Substring(6, 2), out d) &&
                    y >= 1990 && y <= 2100 && m >= 1 && m <= 12 && d >= 1 && d <= 31)
                {
                    return string.Format("{0:D4}-{1:D2}-{2:D2}", y, m, d);
                }
            }
            DateTime dt;
            if (DateTime.TryParse(t, out dt))
                return dt.ToString("yyyy-MM-dd");
            return t;
        }

        public static bool IsWhitelistedWindowsCacheDirectory(string path)
        {
            string norm = NormalizePath(path);
            if (string.IsNullOrEmpty(norm))
                return false;

            string winDir = NormalizePath(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            string sysDrive = !string.IsNullOrEmpty(winDir) ? Path.GetPathRoot(winDir).TrimEnd('\\') : "C:";
            string[] allowed = new string[]
            {
                Path.Combine(winDir, "Temp"),
                Path.Combine(winDir, "SoftwareDistribution\\Download"),
                Path.Combine(winDir, "SoftwareDistribution\\DeliveryOptimization"),
                Path.Combine(winDir, "Minidump"),
                Path.Combine(winDir, "LiveKernelReports"),
                Path.Combine(winDir, "Prefetch"),
                Path.Combine(winDir, "Logs\\CBS"),
                Path.Combine(winDir, "Logs\\DISM"),
                Path.Combine(winDir, "ServiceProfiles\\NetworkService\\AppData\\Local\\Microsoft\\Windows\\DeliveryOptimization\\Cache"),
                Path.Combine(sysDrive + "\\", "Windows.old"),
                Path.Combine(sysDrive + "\\", "$Windows.~BT"),
                Path.Combine(sysDrive + "\\", "$Windows.~WS")
            };
            foreach (string a in allowed)
            {
                string na = NormalizePath(a);
                if (string.Equals(norm, na, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public static long CalculateDirectorySizeKB(string dirPath, int maxFiles)
        {
            if (string.IsNullOrEmpty(dirPath) || !Directory.Exists(dirPath) || IsProtectedSystemDirectory(dirPath))
                return 0;

            int fileCount;
            int subDirCount;
            long totalBytes;
            DateTime latestWriteUtc;
            CalculateDirectoryStatsRaw(dirPath, maxFiles, out fileCount, out subDirCount, out totalBytes, out latestWriteUtc);
            return totalBytes / 1024;
        }

        public static bool IsReparsePoint(string path)
        {
            if (string.IsNullOrEmpty(path))
                return false;
            try
            {
                FileAttributes attr = File.GetAttributes(path);
                return (attr & FileAttributes.ReparsePoint) != 0;
            }
            catch
            {
                return true;
            }
        }

        public static bool IsWhitelisted(string path, List<string> whitelist)
        {
            if (string.IsNullOrEmpty(path) || whitelist == null || whitelist.Count == 0)
                return false;
            string norm = NormalizePath(path);
            if (string.IsNullOrEmpty(norm))
                return false;
            for (int i = 0; i < whitelist.Count; i++)
            {
                string w = NormalizePath(whitelist[i]);
                if (string.IsNullOrEmpty(w))
                    continue;
                if (string.Equals(norm, w, StringComparison.OrdinalIgnoreCase) ||
                    norm.StartsWith(w + "\\", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public static void CalculateDirectoryStatsRaw(
            string dirPath,
            int maxFiles,
            out int fileCount,
            out int subDirCount,
            out long totalBytes,
            out DateTime latestWriteUtc)
        {
            bool denied;
            bool reparse;
            CalculateDirectoryStatsSafe(dirPath, maxFiles, out fileCount, out subDirCount, out totalBytes, out latestWriteUtc, out denied, out reparse);
        }

        public static void CalculateDirectoryStatsSafe(
            string dirPath,
            int maxFiles,
            out int fileCount,
            out int subDirCount,
            out long totalBytes,
            out DateTime latestWriteUtc,
            out bool hadAccessDenied,
            out bool hadReparsePoint)
        {
            fileCount = 0;
            subDirCount = 0;
            totalBytes = 0;
            latestWriteUtc = DateTime.MinValue;
            hadAccessDenied = false;
            hadReparsePoint = false;
            if (string.IsNullOrEmpty(dirPath) || !Directory.Exists(dirPath))
                return;

            try
            {
                if ((File.GetAttributes(dirPath) & FileAttributes.ReparsePoint) != 0)
                {
                    hadReparsePoint = true;
                    return;
                }
            }
            catch
            {
                hadAccessDenied = true;
                return;
            }

            Stack<string> stack = new Stack<string>(32);
            stack.Push(dirPath);
            IntPtr invalidHandle = new IntPtr(-1);

            while (stack.Count > 0)
            {
                string current = stack.Pop();
                string pattern = current.EndsWith("\\", StringComparison.Ordinal) ? (current + "*") : (current + "\\*");
                WIN32_FIND_DATA findData;
                IntPtr handle = FindFirstFileEx(
                    pattern,
                    FindExInfoBasic,
                    out findData,
                    FindExSearchNameMatch,
                    IntPtr.Zero,
                    FIND_FIRST_EX_LARGE_FETCH);

                if (handle == invalidHandle || handle == IntPtr.Zero)
                {
                    hadAccessDenied = true;
                    continue;
                }

                try
                {
                    do
                    {
                        string name = findData.cFileName;
                        if (name == "." || name == "..")
                            continue;

                        long ft = (((long)findData.ftLastWriteTime.dwHighDateTime) << 32) | (uint)findData.ftLastWriteTime.dwLowDateTime;
                        if (ft > 0)
                        {
                            try
                            {
                                DateTime w = DateTime.FromFileTimeUtc(ft);
                                if (w > latestWriteUtc) latestWriteUtc = w;
                            }
                            catch { }
                        }

                        if ((findData.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) != 0)
                        {
                            subDirCount++;
                            if ((findData.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) != 0)
                                hadReparsePoint = true;
                            else
                                stack.Push(current.EndsWith("\\", StringComparison.Ordinal) ? (current + name) : (current + "\\" + name));
                        }
                        else
                        {
                            ulong size = ((ulong)findData.nFileSizeHigh << 32) | findData.nFileSizeLow;
                            totalBytes += (long)size;
                            fileCount++;
                            if (fileCount >= maxFiles)
                                return;
                        }
                    }
                    while (FindNextFile(handle, out findData));
                }
                finally
                {
                    FindClose(handle);
                }
            }
        }
    }
}
