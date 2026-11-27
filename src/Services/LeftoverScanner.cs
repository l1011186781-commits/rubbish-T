using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;

namespace OmniUninstaller
{
    internal class ElevatedCleanPayload
    {
        public List<LeftoverItem> Items { get; set; }
        public bool SendToRecycleBin { get; set; }
        public bool BackupRegistry { get; set; }
        public string BackupFilePath { get; set; }
        public List<string> Errors { get; set; }

        public ElevatedCleanPayload()
        {
            Items = new List<LeftoverItem>();
            Errors = new List<string>();
            BackupFilePath = "";
        }
    }

    internal static class LeftoverScanner
    {
        private static readonly HashSet<string> GenericFolderBlacklist = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Microsoft", "Windows", "Common", "Temp", "Cache", "Data", "System",
            "App", "Apps", "Program", "Programs", "Software", "Tools", "Packages",
            "Google", "Adobe", "Mozilla", "Intel", "AMD", "NVIDIA", "Oracle", "Java",
            "Python", "Node", "Local", "Roaming", "LocalLow", "Desktop", "Users",
            "Classes", "Policies", "Clients", "RegisteredApplications", "WOW6432Node",
            "Valve", "Steam", "Epic", "Tencent", "NetEase", "Autodesk"
        };

        public static List<LeftoverItem> ScanLeftovers(SoftwareItem item)
        {
            List<LeftoverItem> list = new List<LeftoverItem>();
            if (item == null)
                return list;

            HashSet<string> seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // 1. InstallLocation itself (or single exe if sitting in a shared Downloads folder)
            if (!string.IsNullOrEmpty(item.InstallLocation) &&
                Directory.Exists(item.InstallLocation) &&
                !PathHelper.IsProtectedSystemDirectory(item.InstallLocation))
            {
                if (PathHelper.IsSharedLandingDirectory(item.InstallLocation))
                {
                    if (!string.IsNullOrEmpty(item.ExecutablePath) && File.Exists(item.ExecutablePath))
                    {
                        seenPaths.Add(item.ExecutablePath);
                        LeftoverItem fileItem = new LeftoverItem();
                        fileItem.Kind = LeftoverType.File;
                        fileItem.Path = item.ExecutablePath;
                        fileItem.Reason = "位于共享下载/桌面目录的独立程序文件（仅删本程序）";
                        fileItem.SelectedByDefault = true;
                        fileItem.SizeBytes = new FileInfo(item.ExecutablePath).Length;
                        list.Add(fileItem);
                    }
                }
                else
                {
                    string norm = PathHelper.NormalizePath(item.InstallLocation);
                    seenPaths.Add(norm);
                    LeftoverItem locItem = new LeftoverItem();
                    locItem.Kind = LeftoverType.Directory;
                    locItem.Path = norm;
                    locItem.Reason = "软件主安装目录";
                    locItem.SelectedByDefault = true;
                    locItem.SizeBytes = PathHelper.CalculateDirectorySizeKB(norm, 5000) * 1024;
                    list.Add(locItem);
                }
            }

            // 2. AppData (Roaming / Local / LocalLow) & ProgramData exact matches
            List<string> candidateNames = BuildCandidateFolderNames(item);
            string localLow = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "LocalLow");
            string[] appDataRoots = new string[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                localLow,
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)
            };

            string safePublisher = IsSafeCandidateName(item.Publisher) ? item.Publisher.Trim() : "";

            foreach (string root in appDataRoots)
            {
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
                    continue;

                foreach (string cand in candidateNames)
                {
                    AddDirectoryIfExists(Path.Combine(root, cand), "应用数据/缓存目录 (" + cand + ")", seenPaths, list);

                    if (!string.IsNullOrEmpty(safePublisher) && !string.Equals(safePublisher, cand, StringComparison.OrdinalIgnoreCase))
                    {
                        AddDirectoryIfExists(Path.Combine(root, safePublisher, cand),
                            "厂商子目录缓存 (" + safePublisher + "\\" + cand + ")", seenPaths, list);
                    }
                }
            }

            // 3. Recorded shortcuts + Start Menu / Desktop shortcuts pointing to InstallLocation / Exe / broken same-name shortcut
            if (item.ShortcutPaths != null)
            {
                foreach (string lnk in item.ShortcutPaths)
                {
                    if (File.Exists(lnk) && !seenPaths.Contains(lnk))
                    {
                        seenPaths.Add(lnk);
                        LeftoverItem sItem = new LeftoverItem();
                        sItem.Kind = LeftoverType.Shortcut;
                        sItem.Path = lnk;
                        sItem.Reason = "关联快捷方式";
                        sItem.SelectedByDefault = true;
                        list.Add(sItem);
                    }
                }
            }

            string normInstall = (!string.IsNullOrEmpty(item.InstallLocation) && !PathHelper.IsProtectedSystemDirectory(item.InstallLocation))
                ? PathHelper.NormalizePath(item.InstallLocation)
                : "";
            string normExe = !string.IsNullOrEmpty(item.ExecutablePath) ? PathHelper.NormalizePath(item.ExecutablePath) : "";
            if (string.IsNullOrEmpty(normExe) && !string.IsNullOrEmpty(item.DisplayIconPath))
            {
                string iconP;
                int iconIdx;
                PathHelper.ParseDisplayIcon(item.DisplayIconPath, out iconP, out iconIdx);
                if (!string.IsNullOrEmpty(iconP))
                    normExe = PathHelper.NormalizePath(iconP);
            }

            string[] shortcutRoots = new string[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
            };
            foreach (string sr in shortcutRoots)
            {
                FindMatchingShortcuts(sr, normInstall, normExe, candidateNames, seenPaths, list, 0);
            }

            // 4. Uninstall Registry Key itself
            if (!string.IsNullOrEmpty(item.RegistryKeyPath) &&
                !item.RegistryKeyPath.Contains("AppModel\\Repository\\Packages") &&
                RegistryKeyExists(item.RegistryKeyPath))
            {
                seenPaths.Add(item.RegistryKeyPath);
                LeftoverItem rItem = new LeftoverItem();
                rItem.Kind = LeftoverType.RegistryKey;
                rItem.Path = item.RegistryKeyPath;
                rItem.Reason = "软件卸载注册表项";
                rItem.SelectedByDefault = true;
                list.Add(rItem);
            }

            // 5. MSI Installer\UserData product entry if ProductCode is known
            if (!string.IsNullOrEmpty(item.ProductCode))
            {
                string packed = PackMsiGuid(item.ProductCode);
                if (!string.IsNullOrEmpty(packed))
                    AddMatchingMsiUserDataKeys(packed, seenPaths, list);
            }

            // 6. Software\<AppName> config keys (unchecked by default for safety)
            foreach (string cand in candidateNames)
            {
                AddConfigRegistryKeyIfExists("HKEY_CURRENT_USER\\Software\\" + cand, "当前用户配置注册表", seenPaths, list);
                AddConfigRegistryKeyIfExists("HKEY_LOCAL_MACHINE\\SOFTWARE\\" + cand, "本机配置注册表", seenPaths, list);
                if (Environment.Is64BitOperatingSystem)
                    AddConfigRegistryKeyIfExists("HKEY_LOCAL_MACHINE\\SOFTWARE\\WOW6432Node\\" + cand, "32位本机配置注册表", seenPaths, list);
            }

            return list;
        }

        private static void AddDirectoryIfExists(string rawDir, string reason, HashSet<string> seenPaths, List<LeftoverItem> list)
        {
            string checkDir = PathHelper.NormalizePath(rawDir);
            if (!string.IsNullOrEmpty(checkDir) &&
                Directory.Exists(checkDir) &&
                !PathHelper.IsProtectedSystemDirectory(checkDir) &&
                !seenPaths.Contains(checkDir))
            {
                seenPaths.Add(checkDir);
                LeftoverItem dItem = new LeftoverItem();
                dItem.Kind = LeftoverType.Directory;
                dItem.Path = checkDir;
                dItem.Reason = reason;
                dItem.SelectedByDefault = false;
                dItem.SizeBytes = PathHelper.CalculateDirectorySizeKB(checkDir, 3000) * 1024;
                list.Add(dItem);
            }
        }

        private static void AddMatchingMsiUserDataKeys(string packedGuid, HashSet<string> seenPaths, List<LeftoverItem> list)
        {
            try
            {
                using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey ud = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Installer\UserData", false))
                {
                    if (ud == null) return;
                    foreach (string sid in ud.GetSubKeyNames())
                    {
                        string rel = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Installer\UserData\" + sid + @"\Products\" + packedGuid;
                        using (RegistryKey pk = hklm.OpenSubKey(rel, false))
                        {
                            if (pk != null)
                            {
                                string full = "HKEY_LOCAL_MACHINE\\" + rel;
                                if (!seenPaths.Contains(full))
                                {
                                    seenPaths.Add(full);
                                    LeftoverItem r = new LeftoverItem();
                                    r.Kind = LeftoverType.RegistryKey;
                                    r.Path = full;
                                    r.Reason = "Windows Installer MSI 产品记录";
                                    r.SelectedByDefault = true;
                                    list.Add(r);
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
            }
        }

        private static void AddConfigRegistryKeyIfExists(string fullPath, string reason, HashSet<string> seenPaths, List<LeftoverItem> list)
        {
            if (seenPaths.Contains(fullPath))
                return;
            if (RegistryKeyExists(fullPath))
            {
                seenPaths.Add(fullPath);
                LeftoverItem r = new LeftoverItem();
                r.Kind = LeftoverType.RegistryKey;
                r.Path = fullPath;
                r.Reason = reason;
                r.SelectedByDefault = false;
                list.Add(r);
            }
        }

        private static List<string> BuildCandidateFolderNames(SoftwareItem item)
        {
            List<string> names = new List<string>();
            AddCandidateIfSafe(names, item.Name);
            if (!string.IsNullOrEmpty(item.InstallLocation))
                AddCandidateIfSafe(names, Path.GetFileName(PathHelper.NormalizePath(item.InstallLocation)));
            if (!string.IsNullOrEmpty(item.ExecutablePath))
                AddCandidateIfSafe(names, Path.GetFileNameWithoutExtension(item.ExecutablePath));
            return names;
        }

        private static bool IsSafeCandidateName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return false;
            string cleaned = raw.Trim();
            if (cleaned.Length < 4 || GenericFolderBlacklist.Contains(cleaned))
                return false;
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                if (cleaned.IndexOf(c) >= 0)
                    return false;
            }
            return true;
        }

        private static void AddCandidateIfSafe(List<string> names, string raw)
        {
            if (!IsSafeCandidateName(raw))
                return;
            string cleaned = raw.Trim();
            if (!names.Contains(cleaned))
                names.Add(cleaned);
        }

        private static void FindMatchingShortcuts(
            string dir,
            string installDir,
            string exePath,
            List<string> candidateNames,
            HashSet<string> seenPaths,
            List<LeftoverItem> list,
            int depth)
        {
            if (depth > 3 || string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
                return;
            try
            {
                foreach (string lnk in Directory.GetFiles(dir, "*.lnk"))
                {
                    if (seenPaths.Contains(lnk))
                        continue;

                    string args;
                    string target = NativeMethods.ResolveShortcutTarget(lnk, out args);
                    bool matched = false;
                    string reason = "";

                    if (!string.IsNullOrEmpty(target))
                    {
                        string normTarget = PathHelper.NormalizePath(target);
                        if (!string.IsNullOrEmpty(installDir) &&
                            (normTarget.StartsWith(installDir + "\\", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(normTarget, installDir, StringComparison.OrdinalIgnoreCase)))
                        {
                            matched = true;
                            reason = "指向安装目录的快捷方式";
                        }
                        else if (!string.IsNullOrEmpty(exePath) &&
                                 string.Equals(normTarget, exePath, StringComparison.OrdinalIgnoreCase))
                        {
                            matched = true;
                            reason = "指向已失效主程序的快捷方式";
                        }
                        else if (!File.Exists(normTarget))
                        {
                            string lnkStem = Path.GetFileNameWithoutExtension(lnk);
                            foreach (string cand in candidateNames)
                            {
                                if (string.Equals(lnkStem, cand, StringComparison.OrdinalIgnoreCase))
                                {
                                    matched = true;
                                    reason = "同名失效快捷方式";
                                    break;
                                }
                            }
                        }
                    }

                    if (matched)
                    {
                        seenPaths.Add(lnk);
                        LeftoverItem sItem = new LeftoverItem();
                        sItem.Kind = LeftoverType.Shortcut;
                        sItem.Path = lnk;
                        sItem.Reason = reason;
                        sItem.SelectedByDefault = true;
                        list.Add(sItem);
                    }
                }
                foreach (string sub in Directory.GetDirectories(dir))
                {
                    FindMatchingShortcuts(sub, installDir, exePath, candidateNames, seenPaths, list, depth + 1);
                }
            }
            catch
            {
            }
        }

        public static void CleanLeftovers(
            List<LeftoverItem> items,
            bool sendToRecycleBin,
            bool backupRegistry,
            out string backupFilePath,
            out List<string> errors)
        {
            backupFilePath = "";
            errors = new List<string>();
            if (items == null || items.Count == 0)
                return;

            List<LeftoverItem> deniedItems;
            CleanLeftoversDirect(items, sendToRecycleBin, backupRegistry, out backupFilePath, out errors, out deniedItems);

            // Auto-elevate via UAC for any HKLM / protected leftover that failed with access denied
            if (deniedItems.Count > 0 && !IsRunningAsAdmin())
            {
                string elevBackup;
                List<string> elevErrors;
                if (RunElevatedCleanHelper(deniedItems, sendToRecycleBin, backupRegistry, out elevBackup, out elevErrors))
                {
                    if (string.IsNullOrEmpty(backupFilePath) && !string.IsNullOrEmpty(elevBackup))
                        backupFilePath = elevBackup;
                    errors.AddRange(elevErrors);
                }
                else
                {
                    errors.AddRange(elevErrors);
                }
            }
        }

        public static void CleanLeftoversDirect(
            List<LeftoverItem> items,
            bool sendToRecycleBin,
            bool backupRegistry,
            out string backupFilePath,
            out List<string> errors,
            out List<LeftoverItem> accessDeniedItems)
        {
            backupFilePath = "";
            errors = new List<string>();
            accessDeniedItems = new List<LeftoverItem>();

            if (items == null || items.Count == 0)
                return;

            if (backupRegistry)
            {
                List<string> regPaths = new List<string>();
                foreach (LeftoverItem it in items)
                {
                    if (it.Kind == LeftoverType.RegistryKey)
                        regPaths.Add(it.Path);
                }
                if (regPaths.Count > 0)
                    backupFilePath = BackupRegistryKeys(regPaths);
            }

            foreach (LeftoverItem it in items)
            {
                try
                {
                    if (it.Kind == LeftoverType.Directory)
                    {
                        if (PathHelper.IsProtectedSystemDirectory(it.Path))
                        {
                            errors.Add("跳过受保护目录: " + it.Path);
                            continue;
                        }
                        if (Directory.Exists(it.Path))
                        {
                            if (sendToRecycleBin)
                                FileSystem.DeleteDirectory(it.Path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                            else
                                Directory.Delete(it.Path, true);
                        }
                    }
                    else if (it.Kind == LeftoverType.File || it.Kind == LeftoverType.Shortcut)
                    {
                        if (File.Exists(it.Path))
                        {
                            if (sendToRecycleBin)
                                FileSystem.DeleteFile(it.Path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                            else
                                File.Delete(it.Path);
                        }
                    }
                    else if (it.Kind == LeftoverType.RegistryKey)
                    {
                        string err;
                        bool accessDenied;
                        if (!DeleteRegistryKey(it.Path, out err, out accessDenied))
                        {
                            if (accessDenied && !IsRunningAsAdmin())
                                accessDeniedItems.Add(it);
                            else
                                errors.Add(err);
                        }
                    }
                }
                catch (UnauthorizedAccessException)
                {
                    if (!IsRunningAsAdmin())
                        accessDeniedItems.Add(it);
                    else
                        errors.Add("无权限清理（文件可能正在被占用）: " + it.Path);
                }
                catch (Exception ex)
                {
                    errors.Add(string.Format("清理失败 [{0}]: {1}", it.Path, ex.Message));
                }
            }
        }

        private static bool RunElevatedCleanHelper(
            List<LeftoverItem> deniedItems,
            bool sendToRecycleBin,
            bool backupRegistry,
            out string backupPath,
            out List<string> errors)
        {
            backupPath = "";
            errors = new List<string>();
            string taskFile = Path.Combine(
                ScanConfig.GetDataDirectory(),
                "elevated_clean_" + Guid.NewGuid().ToString("N") + ".json");

            try
            {
                string dir = Path.GetDirectoryName(taskFile);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                ElevatedCleanPayload payload = new ElevatedCleanPayload();
                payload.Items = deniedItems;
                payload.SendToRecycleBin = sendToRecycleBin;
                payload.BackupRegistry = backupRegistry;

                JavaScriptSerializer ser = new JavaScriptSerializer();
                File.WriteAllText(taskFile, ser.Serialize(payload), Encoding.UTF8);

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = System.Windows.Forms.Application.ExecutablePath;
                psi.Arguments = "--elevated-clean \"" + taskFile + "\"";
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                psi.WindowStyle = ProcessWindowStyle.Hidden;

                using (Process proc = Process.Start(psi))
                {
                    if (proc == null)
                    {
                        errors.Add("未能启动管理员提权清理进程。");
                        return false;
                    }
                    proc.WaitForExit();
                }

                if (File.Exists(taskFile))
                {
                    ElevatedCleanPayload result = ser.Deserialize<ElevatedCleanPayload>(File.ReadAllText(taskFile, Encoding.UTF8));
                    if (result != null)
                    {
                        backupPath = result.BackupFilePath ?? "";
                        if (result.Errors != null)
                            errors.AddRange(result.Errors);
                    }
                }
                return true;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                errors.Add("已取消管理员授权，部分系统级注册表或目录未能移除。");
                return false;
            }
            catch (Exception ex)
            {
                errors.Add("提权清理出错: " + ex.Message);
                return false;
            }
            finally
            {
                try
                {
                    if (File.Exists(taskFile))
                        File.Delete(taskFile);
                }
                catch
                {
                }
            }
        }

        public static bool IsRunningAsAdmin()
        {
            try
            {
                WindowsIdentity id = WindowsIdentity.GetCurrent();
                WindowsPrincipal p = new WindowsPrincipal(id);
                return p.IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }

        private static string BackupRegistryKeys(List<string> keyPaths)
        {
            try
            {
                string backupDir = Path.Combine(
                    ScanConfig.GetDataDirectory(),
                    "Backups");
                if (!Directory.Exists(backupDir))
                    Directory.CreateDirectory(backupDir);

                string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                string outPath = Path.Combine(backupDir, "reg_backup_" + stamp + ".reg");
                if (keyPaths.Count > 0)
                {
                    for (int i = 0; i < keyPaths.Count; i++)
                    {
                        string targetPath = keyPaths.Count == 1
                            ? outPath
                            : Path.Combine(backupDir, "reg_backup_" + stamp + "_" + (i + 1) + ".reg");
                        ProcessStartInfo psi = new ProcessStartInfo();
                        psi.FileName = "reg.exe";
                        string regViewFlag = keyPaths[i].IndexOf("WOW6432Node", StringComparison.OrdinalIgnoreCase) >= 0
                            ? " /reg:64"
                            : "";
                        psi.Arguments = string.Format("export \"{0}\" \"{1}\" /y{2}", keyPaths[i], targetPath, regViewFlag);
                        psi.UseShellExecute = false;
                        psi.CreateNoWindow = true;
                        using (Process p = Process.Start(psi))
                        {
                            if (p != null)
                                p.WaitForExit(5000);
                        }
                    }
                    if (File.Exists(outPath))
                        return outPath;
                    return backupDir;
                }
            }
            catch
            {
            }
            return "";
        }

        private static bool ParseRegistryPath(string fullPath, out RegistryHive hive, out string subKey)
        {
            hive = RegistryHive.CurrentUser;
            subKey = "";
            if (string.IsNullOrEmpty(fullPath))
                return false;

            int sep = fullPath.IndexOf('\\');
            if (sep <= 0)
                return false;

            string root = fullPath.Substring(0, sep).ToUpperInvariant();
            subKey = fullPath.Substring(sep + 1);
            if (root == "HKEY_LOCAL_MACHINE" || root == "HKLM")
                hive = RegistryHive.LocalMachine;
            else if (root == "HKEY_CURRENT_USER" || root == "HKCU")
                hive = RegistryHive.CurrentUser;
            else if (root == "HKEY_USERS" || root == "HKU")
                hive = RegistryHive.Users;
            else
                return false;
            return !string.IsNullOrEmpty(subKey);
        }

        public static bool RegistryKeyExists(string fullPath)
        {
            RegistryHive hive;
            string subKey;
            if (!ParseRegistryPath(fullPath, out hive, out subKey))
                return false;

            RegistryView[] views = subKey.IndexOf("WOW6432Node", StringComparison.OrdinalIgnoreCase) >= 0
                ? new RegistryView[] { RegistryView.Registry64 }
                : new RegistryView[] { RegistryView.Registry64, RegistryView.Registry32 };

            foreach (RegistryView view in views)
            {
                try
                {
                    using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                    using (RegistryKey k = baseKey.OpenSubKey(subKey, false))
                    {
                        if (k != null)
                            return true;
                    }
                }
                catch
                {
                }
            }
            return false;
        }

        private static bool IsSafeDeletableRegistrySubKey(string subKey)
        {
            if (subKey.IndexOf("Uninstall\\", StringComparison.OrdinalIgnoreCase) >= 0 ||
                subKey.IndexOf("InstallProperties", StringComparison.OrdinalIgnoreCase) >= 0 ||
                subKey.IndexOf("Installer\\UserData\\", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            if (subKey.StartsWith("Software\\", StringComparison.OrdinalIgnoreCase))
            {
                string[] parts = subKey.Split(new char[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2)
                {
                    string leaf = parts[parts.Length - 1];
                    return IsSafeCandidateName(leaf);
                }
            }
            return false;
        }

        private static bool DeleteRegistryKey(string fullPath, out string error, out bool accessDenied)
        {
            error = "";
            accessDenied = false;
            RegistryHive hive;
            string subKey;
            if (!ParseRegistryPath(fullPath, out hive, out subKey))
            {
                error = "无效注册表路径: " + fullPath;
                return false;
            }

            if (!IsSafeDeletableRegistrySubKey(subKey))
            {
                error = "安全策略阻止删除非受控注册表路径: " + fullPath;
                return false;
            }

            RegistryView[] views = subKey.IndexOf("WOW6432Node", StringComparison.OrdinalIgnoreCase) >= 0
                ? new RegistryView[] { RegistryView.Registry64 }
                : new RegistryView[] { RegistryView.Registry64, RegistryView.Registry32 };

            bool deletedAny = false;
            Exception lastEx = null;
            foreach (RegistryView view in views)
            {
                try
                {
                    using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                    using (RegistryKey existing = baseKey.OpenSubKey(subKey, false))
                    {
                        if (existing != null)
                        {
                            baseKey.DeleteSubKeyTree(subKey, false);
                            deletedAny = true;
                        }
                    }
                }
                catch (UnauthorizedAccessException uex)
                {
                    accessDenied = true;
                    lastEx = uex;
                }
                catch (System.Security.SecurityException sex)
                {
                    accessDenied = true;
                    lastEx = sex;
                }
                catch (Exception ex)
                {
                    lastEx = ex;
                }
            }

            if (deletedAny)
                return true;
            if (lastEx != null)
                error = "删除注册表失败 [" + fullPath + "]: " + lastEx.Message;
            else
                error = "未找到可删除的注册表项: " + fullPath;
            return false;
        }

        private static string PackMsiGuid(string guid)
        {
            if (string.IsNullOrEmpty(guid))
                return "";
            string clean = guid.Trim('{', '}', ' ');
            string[] parts = clean.Split('-');
            if (parts.Length != 5)
                return "";
            try
            {
                StringBuilder sb = new StringBuilder(32);
                for (int i = parts[0].Length - 1; i >= 0; i--) sb.Append(parts[0][i]);
                for (int i = parts[1].Length - 1; i >= 0; i--) sb.Append(parts[1][i]);
                for (int i = parts[2].Length - 1; i >= 0; i--) sb.Append(parts[2][i]);
                for (int i = 0; i < parts[3].Length; i += 2) { sb.Append(parts[3][i + 1]); sb.Append(parts[3][i]); }
                for (int i = 0; i < parts[4].Length; i += 2) { sb.Append(parts[4][i + 1]); sb.Append(parts[4][i]); }
                return sb.ToString().ToUpperInvariant();
            }
            catch
            {
                return "";
            }
        }
    }
}
