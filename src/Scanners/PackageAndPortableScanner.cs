using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Xml;
using Microsoft.Win32;

namespace OmniUninstaller
{
    internal static class PackageAndPortableScanner
    {
        private static readonly HashSet<string> SystemFolderSkipNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "WindowsApps", "ModifiableWindowsApps", "Common Files", "Windows Defender",
            "Windows Defender Advanced Threat Protection", "Windows Mail", "Windows Media Player",
            "Windows Multimedia Platform", "Windows NT", "Windows Photo Viewer", "Windows Portable Devices",
            "Windows Security", "WindowsPowerShell", "Internet Explorer", "MSBuild",
            "Reference Assemblies", "Uninstall Information", "PackageManagement", "dotnet",
            "Microsoft", "Microsoft.NET", "Microsoft Update Health Tools", "PCHealthCheck",
            "Windows Kits", "IIS", "IIS Express", "Application Verifier",
            "InstallShield Installation Information", "MicrosoftEdge"
        };

        private static readonly HashSet<string> GenericProductNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "7-Zip", "The OpenSSL Toolkit", "Shockwave Flash",
            "TODO: <Product name>", "Microsoft® Windows® Operating System",
            "Microsoft(R) Windows(R) Operating System", "Electron", "NW.js"
        };

        private static readonly string[] UninstallerFileNames = new string[]
        {
            "uninstall.exe", "unins000.exe", "unins001.exe", "uninst.exe",
            "uninstaller.exe", "setup_uninstall.exe", "remove.exe"
        };

        public static List<SoftwareItem> Scan(ScanConfig config, List<SoftwareItem> alreadyFound)
        {
            List<SoftwareItem> results = new List<SoftwareItem>();
            HashSet<string> knownDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> knownNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (SoftwareItem item in alreadyFound)
            {
                if (!string.IsNullOrEmpty(item.Name))
                    knownNames.Add(NormalizeName(item.Name));
                RegisterKnownPath(knownDirs, item.InstallLocation);
                RegisterKnownPath(knownDirs, PathHelper.ExtractExecutablePath(item.UninstallCommand));
                RegisterKnownPath(knownDirs, item.ExecutablePath);
                string iconP;
                int iconIdx;
                PathHelper.ParseDisplayIcon(item.DisplayIconPath, out iconP, out iconIdx);
                RegisterKnownPath(knownDirs, iconP);
            }

            // 1. Package Managers & Game Launchers concurrently
            List<Task<KeyValuePair<List<SoftwareItem>, HashSet<string>>>> pkgTasks = new List<Task<KeyValuePair<List<SoftwareItem>, HashSet<string>>>>();
            pkgTasks.Add(Task<KeyValuePair<List<SoftwareItem>, HashSet<string>>>.Factory.StartNew(delegate
            {
                List<SoftwareItem> l = new List<SoftwareItem>();
                HashSet<string> d = new HashSet<string>(knownDirs, StringComparer.OrdinalIgnoreCase);
                ScanScoop(l, d, new HashSet<string>(knownNames, StringComparer.OrdinalIgnoreCase));
                return new KeyValuePair<List<SoftwareItem>, HashSet<string>>(l, d);
            }));
            pkgTasks.Add(Task<KeyValuePair<List<SoftwareItem>, HashSet<string>>>.Factory.StartNew(delegate
            {
                List<SoftwareItem> l = new List<SoftwareItem>();
                HashSet<string> d = new HashSet<string>(knownDirs, StringComparer.OrdinalIgnoreCase);
                ScanChocolatey(l, d, new HashSet<string>(knownNames, StringComparer.OrdinalIgnoreCase));
                return new KeyValuePair<List<SoftwareItem>, HashSet<string>>(l, d);
            }));
            pkgTasks.Add(Task<KeyValuePair<List<SoftwareItem>, HashSet<string>>>.Factory.StartNew(delegate
            {
                List<SoftwareItem> l = new List<SoftwareItem>();
                HashSet<string> d = new HashSet<string>(knownDirs, StringComparer.OrdinalIgnoreCase);
                ScanSteam(l, d, new HashSet<string>(knownNames, StringComparer.OrdinalIgnoreCase));
                return new KeyValuePair<List<SoftwareItem>, HashSet<string>>(l, d);
            }));
            pkgTasks.Add(Task<KeyValuePair<List<SoftwareItem>, HashSet<string>>>.Factory.StartNew(delegate
            {
                List<SoftwareItem> l = new List<SoftwareItem>();
                HashSet<string> d = new HashSet<string>(knownDirs, StringComparer.OrdinalIgnoreCase);
                ScanEpicGames(l, d, new HashSet<string>(knownNames, StringComparer.OrdinalIgnoreCase));
                return new KeyValuePair<List<SoftwareItem>, HashSet<string>>(l, d);
            }));
            if (config.ScanWinGet)
            {
                pkgTasks.Add(Task<KeyValuePair<List<SoftwareItem>, HashSet<string>>>.Factory.StartNew(delegate
                {
                    List<SoftwareItem> l = new List<SoftwareItem>();
                    HashSet<string> d = new HashSet<string>(knownDirs, StringComparer.OrdinalIgnoreCase);
                    ScanWinGet(l, d, new HashSet<string>(knownNames, StringComparer.OrdinalIgnoreCase));
                    return new KeyValuePair<List<SoftwareItem>, HashSet<string>>(l, d);
                }));
            }

            Task.WaitAll(pkgTasks.ToArray());
            foreach (Task<KeyValuePair<List<SoftwareItem>, HashSet<string>>> t in pkgTasks)
            {
                foreach (string kd in t.Result.Value)
                    knownDirs.Add(kd);
                foreach (SoftwareItem it in t.Result.Key)
                {
                    if (!string.IsNullOrEmpty(it.Name))
                    {
                        string norm = NormalizeName(it.Name);
                        if (knownNames.Contains(norm) && !it.Id.StartsWith("SCOOP|", StringComparison.Ordinal))
                            continue;
                        knownNames.Add(norm);
                    }
                    RegisterKnownPath(knownDirs, it.InstallLocation);
                    results.Add(it);
                }
            }

            // 2. Portable / Unregistered Software via Shortcuts + Directories
            if (config.ScanPortableApps)
            {
                Dictionary<string, SoftwareItem> portableByDir = new Dictionary<string, SoftwareItem>(StringComparer.OrdinalIgnoreCase);
                ScanShortcuts(portableByDir, knownDirs);
                foreach (string discoveredDir in portableByDir.Keys)
                    knownDirs.Add(discoveredDir);
                ScanDirectories(portableByDir, knownDirs, config);
                results.AddRange(portableByDir.Values);
            }

            return results;
        }

        private static void RegisterKnownPath(HashSet<string> knownDirs, string path)
        {
            if (string.IsNullOrEmpty(path))
                return;
            string norm = PathHelper.NormalizePath(path);
            if (string.IsNullOrEmpty(norm))
                return;
            if (File.Exists(norm))
                norm = PathHelper.NormalizePath(Path.GetDirectoryName(norm));
            if (!string.IsNullOrEmpty(norm) && !PathHelper.IsProtectedSystemDirectory(norm))
                knownDirs.Add(norm);
        }

        private static bool IsPathCovered(HashSet<string> knownDirs, string dirPath)
        {
            string norm = PathHelper.NormalizePath(dirPath);
            if (string.IsNullOrEmpty(norm) || PathHelper.IsProtectedSystemDirectory(norm))
                return true;
            if (knownDirs.Contains(norm))
                return true;

            foreach (string known in knownDirs)
            {
                if (norm.StartsWith(known + "\\", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static bool IsAncestorOfKnown(HashSet<string> knownDirs, string dirPath)
        {
            string norm = PathHelper.NormalizePath(dirPath);
            if (string.IsNullOrEmpty(norm))
                return false;
            foreach (string known in knownDirs)
            {
                if (known.StartsWith(norm + "\\", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static void ScanScoop(List<SoftwareItem> results, HashSet<string> knownDirs, HashSet<string> knownNames)
        {
            string[] scoopRoots = new string[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "scoop", "apps"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "scoop", "apps")
            };

            JavaScriptSerializer ser = new JavaScriptSerializer();
            foreach (string root in scoopRoots)
            {
                if (!Directory.Exists(root))
                    continue;
                try
                {
                    foreach (string appDir in Directory.GetDirectories(root))
                    {
                        string appName = Path.GetFileName(appDir);
                        if (string.Equals(appName, "scoop", StringComparison.OrdinalIgnoreCase))
                            continue;

                        string currentDir = Path.Combine(appDir, "current");
                        if (!Directory.Exists(currentDir))
                            currentDir = appDir;

                        string version = "";
                        string homepage = "";
                        string manifestPath = Path.Combine(currentDir, "manifest.json");
                        if (File.Exists(manifestPath))
                        {
                            try
                            {
                                Dictionary<string, object> doc = ser.DeserializeObject(File.ReadAllText(manifestPath, Encoding.UTF8)) as Dictionary<string, object>;
                                if (doc != null)
                                {
                                    if (doc.ContainsKey("version") && doc["version"] != null)
                                        version = doc["version"].ToString();
                                    if (doc.ContainsKey("homepage") && doc["homepage"] != null)
                                        homepage = doc["homepage"].ToString();
                                }
                            }
                            catch
                            {
                            }
                        }

                        SoftwareItem item = new SoftwareItem();
                        item.Id = "SCOOP|" + appDir;
                        item.Name = appName;
                        item.Version = version;
                        item.UrlInfoAbout = homepage;
                        item.InstallLocation = PathHelper.NormalizePath(appDir);
                        item.Source = SoftwareSource.PackageManager;
                        item.SourceDetail = "Scoop 包管理器";
                        item.UninstallCommand = "cmd.exe /c scoop uninstall " + appName;
                        item.ExecutablePath = FindBestExecutableInDir(currentDir, appName);
                        item.DisplayIconPath = item.ExecutablePath;
                        item.InstallDate = Directory.GetCreationTime(appDir).ToString("yyyy-MM-dd");

                        results.Add(item);
                        RegisterKnownPath(knownDirs, appDir);
                        knownNames.Add(NormalizeName(appName));
                    }
                }
                catch
                {
                }
            }
        }

        private static void ScanChocolatey(List<SoftwareItem> results, HashSet<string> knownDirs, HashSet<string> knownNames)
        {
            string chocoLib = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "chocolatey", "lib");
            if (!Directory.Exists(chocoLib))
                return;

            try
            {
                foreach (string pkgDir in Directory.GetDirectories(chocoLib))
                {
                    string pkgId = Path.GetFileName(pkgDir);
                    string title = pkgId;
                    string version = "";
                    string authors = "";

                    try
                    {
                        string[] nuspecs = Directory.GetFiles(pkgDir, "*.nuspec");
                        if (nuspecs.Length > 0)
                        {
                            XmlDocument doc = new XmlDocument();
                            doc.XmlResolver = null;
                            doc.Load(nuspecs[0]);
                            XmlNodeList titleNodes = doc.GetElementsByTagName("title");
                            if (titleNodes.Count > 0 && !string.IsNullOrWhiteSpace(titleNodes[0].InnerText))
                                title = titleNodes[0].InnerText.Trim();
                            XmlNodeList verNodes = doc.GetElementsByTagName("version");
                            if (verNodes.Count > 0)
                                version = verNodes[0].InnerText.Trim();
                            XmlNodeList authNodes = doc.GetElementsByTagName("authors");
                            if (authNodes.Count > 0)
                                authors = authNodes[0].InnerText.Trim();
                        }
                    }
                    catch
                    {
                    }

                    if (knownNames.Contains(NormalizeName(title)) || knownNames.Contains(NormalizeName(pkgId)))
                        continue;

                    SoftwareItem item = new SoftwareItem();
                    item.Id = "CHOCO|" + pkgId;
                    item.Name = title;
                    item.Publisher = authors;
                    item.Version = version;
                    item.InstallLocation = PathHelper.NormalizePath(pkgDir);
                    item.Source = SoftwareSource.PackageManager;
                    item.SourceDetail = "Chocolatey 包管理器";
                    item.UninstallCommand = "cmd.exe /c choco uninstall " + pkgId + " -y";
                    item.InstallDate = Directory.GetCreationTime(pkgDir).ToString("yyyy-MM-dd");
                    results.Add(item);
                    RegisterKnownPath(knownDirs, pkgDir);
                    knownNames.Add(NormalizeName(title));
                }
            }
            catch
            {
            }
        }

        private static void ScanSteam(List<SoftwareItem> results, HashSet<string> knownDirs, HashSet<string> knownNames)
        {
            string steamPath = "";
            try
            {
                using (RegistryKey hkcu = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64))
                using (RegistryKey k = hkcu.OpenSubKey(@"Software\Valve\Steam", false))
                {
                    if (k != null && k.GetValue("SteamPath") != null)
                        steamPath = k.GetValue("SteamPath").ToString().Replace('/', '\\');
                }
                if (string.IsNullOrEmpty(steamPath))
                {
                    using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32))
                    using (RegistryKey k = hklm.OpenSubKey(@"SOFTWARE\Valve\Steam", false))
                    {
                        if (k != null && k.GetValue("InstallPath") != null)
                            steamPath = k.GetValue("InstallPath").ToString();
                    }
                }
            }
            catch
            {
            }

            if (string.IsNullOrEmpty(steamPath) || !Directory.Exists(steamPath))
                return;

            List<string> libraries = new List<string>();
            libraries.Add(steamPath);
            string libVdf = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
            if (File.Exists(libVdf))
            {
                try
                {
                    string vdfText = File.ReadAllText(libVdf, Encoding.UTF8);
                    foreach (Match m in Regex.Matches(vdfText, "\"path\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase))
                    {
                        string p = m.Groups[1].Value.Replace("\\\\", "\\");
                        if (Directory.Exists(p) && !libraries.Contains(p))
                            libraries.Add(p);
                    }
                }
                catch
                {
                }
            }

            foreach (string lib in libraries)
            {
                string steamapps = Path.Combine(lib, "steamapps");
                if (!Directory.Exists(steamapps))
                    continue;
                try
                {
                    foreach (string acf in Directory.GetFiles(steamapps, "appmanifest_*.acf"))
                    {
                        try
                        {
                            string text = File.ReadAllText(acf, Encoding.UTF8);
                            string appId = MatchVdfValue(text, "appid");
                            string name = MatchVdfValue(text, "name");
                            string installDirName = MatchVdfValue(text, "installdir");
                            string sizeStr = MatchVdfValue(text, "SizeOnDisk");

                            if (string.IsNullOrEmpty(appId) || string.IsNullOrEmpty(name))
                                continue;
                            if (name.IndexOf("Steamworks Common Redistributables", StringComparison.OrdinalIgnoreCase) >= 0)
                                continue;

                            string gameDir = !string.IsNullOrEmpty(installDirName)
                                ? Path.Combine(steamapps, "common", installDirName)
                                : "";
                            if (!string.IsNullOrEmpty(gameDir))
                                RegisterKnownPath(knownDirs, gameDir);

                            if (knownNames.Contains(NormalizeName(name)))
                                continue;

                            long sizeBytes = 0;
                            long.TryParse(sizeStr, out sizeBytes);

                            SoftwareItem item = new SoftwareItem();
                            item.Id = "STEAM|" + appId;
                            item.Name = name;
                            item.Publisher = "Steam";
                            item.InstallLocation = PathHelper.NormalizePath(gameDir);
                            item.EstimatedSizeKB = sizeBytes / 1024;
                            item.Source = SoftwareSource.PackageManager;
                            item.SourceDetail = "Steam 游戏平台 (AppID " + appId + ")";
                            item.UninstallCommand = "steam://uninstall/" + appId;
                            item.ExecutablePath = FindBestExecutableInDir(gameDir, name);
                            item.DisplayIconPath = item.ExecutablePath;
                            item.InstallDate = File.GetCreationTime(acf).ToString("yyyy-MM-dd");
                            results.Add(item);
                            knownNames.Add(NormalizeName(name));
                        }
                        catch
                        {
                        }
                    }
                }
                catch
                {
                }
            }
        }

        private static string MatchVdfValue(string text, string key)
        {
            Match m = Regex.Match(text, "\"" + Regex.Escape(key) + "\"\\s+\"([^\"]*)\"", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : "";
        }

        private static void ScanEpicGames(List<SoftwareItem> results, HashSet<string> knownDirs, HashSet<string> knownNames)
        {
            string manifestsDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "Epic", "EpicGamesLauncher", "Data", "Manifests");
            if (!Directory.Exists(manifestsDir))
                return;

            JavaScriptSerializer ser = new JavaScriptSerializer();
            try
            {
                foreach (string file in Directory.GetFiles(manifestsDir, "*.item"))
                {
                    try
                    {
                        Dictionary<string, object> obj = ser.DeserializeObject(File.ReadAllText(file, Encoding.UTF8)) as Dictionary<string, object>;
                        if (obj == null)
                            continue;
                        string name = obj.ContainsKey("DisplayName") && obj["DisplayName"] != null ? obj["DisplayName"].ToString() : "";
                        string loc = obj.ContainsKey("InstallLocation") && obj["InstallLocation"] != null ? obj["InstallLocation"].ToString() : "";
                        string version = obj.ContainsKey("AppVersionString") && obj["AppVersionString"] != null ? obj["AppVersionString"].ToString() : "";
                        string appName = obj.ContainsKey("AppName") && obj["AppName"] != null ? obj["AppName"].ToString() : "";

                        if (string.IsNullOrEmpty(name))
                            continue;
                        if (!string.IsNullOrEmpty(loc))
                            RegisterKnownPath(knownDirs, loc);
                        if (knownNames.Contains(NormalizeName(name)))
                            continue;

                        SoftwareItem item = new SoftwareItem();
                        item.Id = "EPIC|" + appName;
                        item.Name = name;
                        item.Publisher = "Epic Games";
                        item.Version = version;
                        item.InstallLocation = PathHelper.NormalizePath(loc);
                        item.Source = SoftwareSource.PackageManager;
                        item.SourceDetail = "Epic Games 平台";
                        item.ExecutablePath = FindBestExecutableInDir(loc, name);
                        item.DisplayIconPath = item.ExecutablePath;
                        results.Add(item);
                        knownNames.Add(NormalizeName(name));
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }
        }

        private static void ScanWinGet(List<SoftwareItem> results, HashSet<string> knownDirs, HashSet<string> knownNames)
        {
            string wingetPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Microsoft", "WindowsApps", "winget.exe");
            if (!File.Exists(wingetPath))
                return;

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = wingetPath;
                psi.Arguments = "list --disable-interactivity --accept-source-agreements";
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.StandardOutputEncoding = Encoding.UTF8;

                using (Process p = Process.Start(psi))
                {
                    if (p == null) return;
                    string output = p.StandardOutput.ReadToEnd();
                    if (!p.WaitForExit(8000))
                    {
                        try { p.Kill(); } catch { }
                        return;
                    }

                    string[] lines = output.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    int headerIdx = -1;
                    int idCol = -1;
                    int verCol = -1;
                    for (int i = 0; i < lines.Length; i++)
                    {
                        if (lines[i].StartsWith("---", StringComparison.Ordinal))
                        {
                            headerIdx = i;
                            if (i > 0)
                            {
                                idCol = lines[i - 1].IndexOf("Id", StringComparison.OrdinalIgnoreCase);
                                verCol = lines[i - 1].IndexOf("Version", StringComparison.OrdinalIgnoreCase);
                            }
                            break;
                        }
                    }

                    if (headerIdx < 0 || idCol <= 0)
                        return;

                    for (int i = headerIdx + 1; i < lines.Length; i++)
                    {
                        string line = lines[i];
                        if (line.Length <= idCol)
                            continue;

                        string name = line.Substring(0, idCol).Trim();
                        string rest = line.Substring(idCol).Trim();
                        string[] parts = Regex.Split(rest, "\\s{2,}");
                        if (parts.Length == 0) continue;
                        string pkgId = parts[0].Trim();
                        string ver = parts.Length > 1 ? parts[1].Trim() : "";

                        if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(pkgId))
                            continue;
                        if (pkgId.StartsWith("ARP\\", StringComparison.OrdinalIgnoreCase) ||
                            pkgId.StartsWith("MSIX\\", StringComparison.OrdinalIgnoreCase))
                            continue;
                        if (knownNames.Contains(NormalizeName(name)))
                            continue;

                        SoftwareItem item = new SoftwareItem();
                        item.Id = "WINGET|" + pkgId;
                        item.Name = name;
                        item.Version = ver;
                        item.PackageFullName = pkgId;
                        item.Source = SoftwareSource.PackageManager;
                        item.SourceDetail = "WinGet 包管理器 (" + pkgId + ")";
                        item.UninstallCommand = string.Format("\"{0}\" uninstall --id \"{1}\" --exact", wingetPath, pkgId);
                        results.Add(item);
                        knownNames.Add(NormalizeName(name));
                    }
                }
            }
            catch
            {
            }
        }

        private static void ScanShortcuts(Dictionary<string, SoftwareItem> portableByDir, HashSet<string> knownDirs)
        {
            string[] shortcutRoots = new string[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
            };

            foreach (string root in shortcutRoots)
            {
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
                    continue;
                ScanShortcutDirRecursive(root, portableByDir, knownDirs, 0);
            }
        }

        private static void ScanShortcutDirRecursive(string dir, Dictionary<string, SoftwareItem> portableByDir, HashSet<string> knownDirs, int depth)
        {
            if (depth > 4)
                return;

            try
            {
                foreach (string lnk in Directory.GetFiles(dir, "*.lnk"))
                {
                    string lnkName = Path.GetFileNameWithoutExtension(lnk);
                    if (IsUninstallerFileName(lnkName + ".exe") ||
                        lnkName.IndexOf("uninstall", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        lnkName.IndexOf("卸载", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        lnkName.IndexOf("帮助", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        lnkName.IndexOf("readme", StringComparison.OrdinalIgnoreCase) >= 0)
                        continue;

                    string args;
                    string target = NativeMethods.ResolveShortcutTarget(lnk, out args);
                    if (string.IsNullOrEmpty(target) || !File.Exists(target))
                        continue;
                    if (!target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (PathHelper.IsGenericSystemLauncher(target))
                        continue;
                    if (IsWindowsAccessoryPath(target))
                        continue;

                    string appDir = PathHelper.NormalizePath(Path.GetDirectoryName(target));
                    if (string.IsNullOrEmpty(appDir) || IsPathCovered(knownDirs, appDir))
                        continue;

                    // Climb out of nested arch/bin/cef folders so the real app root folder is registered
                    for (int climb = 0; climb < 2; climb++)
                    {
                        string dirName = Path.GetFileName(appDir);
                        if (IsSubfolderContainerName(dirName) &&
                            !PathHelper.IsProtectedSystemDirectory(Path.GetDirectoryName(appDir)))
                        {
                            string parent = PathHelper.NormalizePath(Path.GetDirectoryName(appDir));
                            if (!PathHelper.IsSharedLandingDirectory(parent) && !IsPathCovered(knownDirs, parent))
                                appDir = parent;
                            else
                                break;
                        }
                        else
                        {
                            break;
                        }
                    }

                    SoftwareItem existing;
                    if (portableByDir.TryGetValue(appDir, out existing))
                    {
                        if (!existing.ShortcutPaths.Contains(lnk))
                            existing.ShortcutPaths.Add(lnk);
                        continue;
                    }

                    string cleanLnkName = CleanShortcutTitle(lnkName);
                    SoftwareItem item = CreatePortableItem(appDir, target, cleanLnkName, "快捷方式发现 (未注册软件)");
                    if (item != null)
                    {
                        item.ShortcutPaths.Add(lnk);
                        portableByDir[appDir] = item;
                    }
                }

                foreach (string sub in Directory.GetDirectories(dir))
                {
                    ScanShortcutDirRecursive(sub, portableByDir, knownDirs, depth + 1);
                }
            }
            catch
            {
            }
        }

        private static void ScanDirectories(Dictionary<string, SoftwareItem> portableByDir, HashSet<string> knownDirs, ScanConfig config)
        {
            List<string> rootsToScan = new List<string>();
            AddIfExists(rootsToScan, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
            AddIfExists(rootsToScan, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
            AddIfExists(rootsToScan, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"));

            // Common non-system drive software roots
            try
            {
                foreach (DriveInfo drive in DriveInfo.GetDrives())
                {
                    if (drive.DriveType != DriveType.Fixed || !drive.IsReady)
                        continue;
                    string root = drive.RootDirectory.FullName;
                    string[] commonSubdirs = new string[]
                    {
                        "Program Files", "Program Files (x86)", "Software", "Soft",
                        "Programs", "Apps", "Tools", "Green", "GreenSoft", "Portable", "App"
                    };
                    foreach (string sub in commonSubdirs)
                        AddIfExists(rootsToScan, Path.Combine(root, sub));
                }
            }
            catch
            {
            }

            if (config.CustomFolders != null)
            {
                foreach (string custom in config.CustomFolders)
                    AddIfExists(rootsToScan, custom);
            }

            foreach (string root in rootsToScan)
            {
                try
                {
                    foreach (string dir in Directory.GetDirectories(root))
                    {
                        string folderName = Path.GetFileName(dir);
                        if (string.IsNullOrEmpty(folderName) ||
                            folderName.StartsWith(".", StringComparison.Ordinal) ||
                            SystemFolderSkipNames.Contains(folderName))
                            continue;

                        try
                        {
                            FileAttributes attrs = File.GetAttributes(dir);
                            if ((attrs & FileAttributes.Hidden) != 0 || (attrs & FileAttributes.System) != 0)
                                continue;
                        }
                        catch
                        {
                        }

                        string normDir = PathHelper.NormalizePath(dir);
                        if (IsPathCovered(knownDirs, normDir) || portableByDir.ContainsKey(normDir))
                            continue;

                        bool isVendorContainer = IsAncestorOfKnown(knownDirs, normDir);
                        string mainExe = isVendorContainer ? "" : FindBestExecutableInDir(normDir, folderName);
                        if (!string.IsNullOrEmpty(mainExe))
                        {
                            SoftwareItem item = CreatePortableItem(normDir, mainExe, folderName, "目录扫描 (未注册/绿色软件)");
                            if (item != null)
                                portableByDir[normDir] = item;
                        }
                        else
                        {
                            // Check 1 level deeper for vendor container folders (e.g. "CD Projekt Red\REDlauncher")
                            try
                            {
                                string[] childDirs = Directory.GetDirectories(normDir);
                                if (childDirs.Length > 0 && childDirs.Length <= 12)
                                {
                                    foreach (string child in childDirs)
                                    {
                                        string normChild = PathHelper.NormalizePath(child);
                                        if (IsPathCovered(knownDirs, normChild) || portableByDir.ContainsKey(normChild))
                                            continue;
                                        string childName = Path.GetFileName(normChild);
                                        string childExe = FindBestExecutableInDir(normChild, childName);
                                        if (!string.IsNullOrEmpty(childExe))
                                        {
                                            SoftwareItem item = CreatePortableItem(normChild, childExe, childName, "目录扫描 (未注册/绿色软件)");
                                            if (item != null)
                                                portableByDir[normChild] = item;
                                        }
                                    }
                                }
                            }
                            catch
                            {
                            }
                        }
                    }
                }
                catch
                {
                }
            }
        }

        private static SoftwareItem CreatePortableItem(string appDir, string exePath, string fallbackName, string detail)
        {
            try
            {
                string name = fallbackName;
                string publisher = "";
                string version = "";

                if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
                {
                    try
                    {
                        FileVersionInfo fvi = FileVersionInfo.GetVersionInfo(exePath);
                        if (!string.IsNullOrWhiteSpace(fvi.ProductName) &&
                            !GenericProductNames.Contains(fvi.ProductName.Trim()))
                        {
                            name = fvi.ProductName.Trim();
                        }
                        else if (!string.IsNullOrWhiteSpace(fvi.FileDescription) &&
                                 !GenericProductNames.Contains(fvi.FileDescription.Trim()))
                        {
                            name = fvi.FileDescription.Trim();
                        }
                        if (!string.IsNullOrWhiteSpace(fvi.CompanyName))
                            publisher = fvi.CompanyName.Trim();
                        if (!string.IsNullOrWhiteSpace(fvi.ProductVersion))
                            version = fvi.ProductVersion.Trim();
                        else if (!string.IsNullOrWhiteSpace(fvi.FileVersion))
                            version = fvi.FileVersion.Trim();
                    }
                    catch
                    {
                    }
                }

                if (string.IsNullOrWhiteSpace(name) || IsSubfolderContainerName(name))
                {
                    string folder = Path.GetFileName(appDir);
                    if (IsSubfolderContainerName(folder))
                    {
                        string p = Path.GetDirectoryName(appDir);
                        name = !string.IsNullOrEmpty(p) ? Path.GetFileName(p) : folder;
                    }
                    else
                    {
                        name = folder;
                    }
                }

                string uninstaller = FindUninstallerInDir(appDir);

                SoftwareItem item = new SoftwareItem();
                item.Id = "PORTABLE|" + appDir;
                item.Name = name;
                item.Publisher = publisher;
                item.Version = version;
                item.InstallLocation = appDir;
                item.ExecutablePath = exePath;
                item.DisplayIconPath = exePath;
                item.Source = SoftwareSource.PortableApp;
                item.SourceDetail = !string.IsNullOrEmpty(uninstaller) ? (detail + " · 含自带卸载程序") : detail;
                item.UninstallCommand = !string.IsNullOrEmpty(uninstaller) ? ("\"" + uninstaller + "\"") : "";
                item.InstallDate = Directory.GetCreationTime(appDir).ToString("yyyy-MM-dd");
                return item;
            }
            catch
            {
                return null;
            }
        }

        private static string FindUninstallerInDir(string dir)
        {
            try
            {
                foreach (string name in UninstallerFileNames)
                {
                    string p = Path.Combine(dir, name);
                    if (File.Exists(p))
                        return p;
                }
            }
            catch
            {
            }
            return "";
        }

        private static string FindBestExecutableInDir(string dir, string preferredName)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
                return "";
            try
            {
                string[] exes = Directory.GetFiles(dir, "*.exe");
                if (exes.Length == 0)
                {
                    string binDir = Path.Combine(dir, "bin");
                    if (Directory.Exists(binDir))
                        exes = Directory.GetFiles(binDir, "*.exe");
                }
                if (exes.Length == 0)
                    return "";

                string best = "";
                int bestScore = int.MinValue;
                string normPref = NormalizeName(preferredName);

                foreach (string exe in exes)
                {
                    string fname = Path.GetFileName(exe);
                    string stem = NormalizeName(Path.GetFileNameWithoutExtension(exe));
                    if (IsUninstallerFileName(fname))
                        continue;

                    int score = 0;
                    if (!string.IsNullOrEmpty(normPref) && stem == normPref)
                        score += 100;
                    else if (!string.IsNullOrEmpty(normPref) && (stem.Contains(normPref) || normPref.Contains(stem)))
                        score += 40;

                    if (fname.IndexOf("update", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        fname.IndexOf("crash", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        fname.IndexOf("helper", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        fname.IndexOf("elevate", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        fname.IndexOf("daemon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        fname.IndexOf("bugreport", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        string.Equals(fname, "7z.exe", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(fname, "7za.exe", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(fname, "openssl.exe", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(fname, "curl.exe", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(fname, "ffmpeg.exe", StringComparison.OrdinalIgnoreCase))
                    {
                        score -= 60;
                    }

                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = exe;
                    }
                }
                return best;
            }
            catch
            {
                return "";
            }
        }

        private static bool IsSubfolderContainerName(string dirName)
        {
            if (string.IsNullOrEmpty(dirName))
                return false;
            return string.Equals(dirName, "bin", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(dirName, "app", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(dirName, "x64", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(dirName, "x86", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(dirName, "win32", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(dirName, "win64", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(dirName, "64bit", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(dirName, "32bit", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(dirName, "cef", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsWindowsAccessoryPath(string target)
        {
            return target.IndexOf("\\Windows NT\\", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   target.IndexOf("\\Windows Media Player\\", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   target.IndexOf("\\Internet Explorer\\", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   target.IndexOf("\\Common Files\\Microsoft Shared\\", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string CleanShortcutTitle(string title)
        {
            if (string.IsNullOrWhiteSpace(title))
                return "";
            string s = Regex.Replace(title.Trim(), @"\s*-\s*(快捷方式|Shortcut)(\s*\(\d+\))?$", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\.exe$", "", RegexOptions.IgnoreCase);
            return s.Trim();
        }

        private static bool IsUninstallerFileName(string fileName)
        {
            string lower = fileName.ToLowerInvariant();
            return lower.StartsWith("unins", StringComparison.Ordinal) ||
                   lower.StartsWith("uninst", StringComparison.Ordinal) ||
                   lower.Contains("uninstall");
        }

        private static void AddIfExists(List<string> list, string path)
        {
            if (string.IsNullOrEmpty(path))
                return;
            string norm = PathHelper.NormalizePath(path);
            if (!string.IsNullOrEmpty(norm) && Directory.Exists(norm) && !list.Contains(norm))
                list.Add(norm);
        }

        private static string NormalizeName(string s)
        {
            if (string.IsNullOrEmpty(s))
                return "";
            StringBuilder sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (char.IsLetterOrDigit(c))
                    sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }
    }
}
