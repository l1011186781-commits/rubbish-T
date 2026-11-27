using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace OmniUninstaller
{
    internal static class RegistryScanner
    {
        private const string UninstallSubKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        private const string InstallerUserDataSubKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Installer\UserData";

        public static List<SoftwareItem> Scan(ScanConfig config)
        {
            Task<List<SoftwareItem>> tHklm64 = Task<List<SoftwareItem>>.Factory.StartNew(delegate
            {
                Dictionary<string, SoftwareItem> localById = new Dictionary<string, SoftwareItem>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, SoftwareItem> localByCode = new Dictionary<string, SoftwareItem>(StringComparer.OrdinalIgnoreCase);
                ScanUninstallHive(RegistryHive.LocalMachine, RegistryView.Registry64, "HKLM-64", "", localById, localByCode, config);
                return new List<SoftwareItem>(localById.Values);
            });

            Task<List<SoftwareItem>> tHklm32 = Task<List<SoftwareItem>>.Factory.StartNew(delegate
            {
                Dictionary<string, SoftwareItem> localById = new Dictionary<string, SoftwareItem>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, SoftwareItem> localByCode = new Dictionary<string, SoftwareItem>(StringComparer.OrdinalIgnoreCase);
                ScanUninstallHive(RegistryHive.LocalMachine, RegistryView.Registry32, "HKLM-32", "", localById, localByCode, config);
                return new List<SoftwareItem>(localById.Values);
            });

            Task<List<SoftwareItem>> tHkcuAndU = Task<List<SoftwareItem>>.Factory.StartNew(delegate
            {
                Dictionary<string, SoftwareItem> localById = new Dictionary<string, SoftwareItem>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, SoftwareItem> localByCode = new Dictionary<string, SoftwareItem>(StringComparer.OrdinalIgnoreCase);
                ScanUninstallHive(RegistryHive.CurrentUser, RegistryView.Registry64, "HKCU-64", "", localById, localByCode, config);
                ScanUninstallHive(RegistryHive.CurrentUser, RegistryView.Registry32, "HKCU-32", "", localById, localByCode, config);
                ScanOtherUserHives(localById, localByCode, config);
                return new List<SoftwareItem>(localById.Values);
            });

            Task<List<SoftwareItem>> tMsi = Task<List<SoftwareItem>>.Factory.StartNew(delegate
            {
                Dictionary<string, SoftwareItem> localById = new Dictionary<string, SoftwareItem>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, SoftwareItem> localByCode = new Dictionary<string, SoftwareItem>(StringComparer.OrdinalIgnoreCase);
                ScanInstallerUserData(localById, localByCode, config);
                ScanMsiApiProducts(localById, localByCode, config);
                return new List<SoftwareItem>(localById.Values);
            });

            Task.WaitAll(tHklm64, tHklm32, tHkcuAndU, tMsi);

            Dictionary<string, SoftwareItem> byId = new Dictionary<string, SoftwareItem>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, SoftwareItem> byProductCode = new Dictionary<string, SoftwareItem>(StringComparer.OrdinalIgnoreCase);

            foreach (SoftwareItem item in tHklm64.Result) MergeOrAdd(item, byId, byProductCode);
            foreach (SoftwareItem item in tHklm32.Result) MergeOrAdd(item, byId, byProductCode);
            foreach (SoftwareItem item in tHkcuAndU.Result) MergeOrAdd(item, byId, byProductCode);
            foreach (SoftwareItem item in tMsi.Result) MergeOrAdd(item, byId, byProductCode);

            return new List<SoftwareItem>(byId.Values);
        }

        private static void ScanUninstallHive(
            RegistryHive hive,
            RegistryView view,
            string hiveLabel,
            string userSidPrefix,
            Dictionary<string, SoftwareItem> byId,
            Dictionary<string, SoftwareItem> byProductCode,
            ScanConfig config)
        {
            string subKeyPath = string.IsNullOrEmpty(userSidPrefix)
                ? UninstallSubKey
                : (userSidPrefix + "\\" + UninstallSubKey);

            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey uninstallKey = baseKey.OpenSubKey(subKeyPath, false))
                {
                    if (uninstallKey == null)
                        return;

                    string[] subNames = uninstallKey.GetSubKeyNames();
                    foreach (string subName in subNames)
                    {
                        try
                        {
                            using (RegistryKey sub = uninstallKey.OpenSubKey(subName, false))
                            {
                                if (sub == null)
                                    continue;

                                SoftwareItem item = BuildItemFromUninstallKey(sub, subName, hive, view, hiveLabel, subKeyPath + "\\" + subName);
                                if (item == null)
                                    continue;

                                if (item.IsHiddenOrSystem && !config.IncludeHiddenAndSystem)
                                    continue;

                                MergeOrAdd(item, byId, byProductCode);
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

        private static void ScanOtherUserHives(
            Dictionary<string, SoftwareItem> byId,
            Dictionary<string, SoftwareItem> byProductCode,
            ScanConfig config)
        {
            string currentSid = "";
            try
            {
                WindowsIdentity id = WindowsIdentity.GetCurrent();
                if (id != null && id.User != null)
                    currentSid = id.User.Value;
            }
            catch
            {
            }

            try
            {
                using (RegistryKey hku = RegistryKey.OpenBaseKey(RegistryHive.Users, RegistryView.Registry64))
                {
                    foreach (string sid in hku.GetSubKeyNames())
                    {
                        if (string.Equals(sid, ".DEFAULT", StringComparison.OrdinalIgnoreCase) ||
                            sid.EndsWith("_Classes", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(sid, currentSid, StringComparison.OrdinalIgnoreCase) ||
                            sid.Length < 10)
                            continue;

                        ScanUninstallHive(RegistryHive.Users, RegistryView.Registry64, "HKU(" + sid + ")-64", sid, byId, byProductCode, config);
                        ScanUninstallHive(RegistryHive.Users, RegistryView.Registry32, "HKU(" + sid + ")-32", sid, byId, byProductCode, config);
                    }
                }
            }
            catch
            {
            }
        }

        private static SoftwareItem BuildItemFromUninstallKey(
            RegistryKey sub,
            string subName,
            RegistryHive hive,
            RegistryView view,
            string hiveLabel,
            string fullSubKeyPath)
        {
            string displayName = GetRegString(sub, "DisplayName");
            string uninstallStr = GetRegString(sub, "UninstallString");
            string quietUninstallStr = GetRegString(sub, "QuietUninstallString");
            string modifyPath = GetRegString(sub, "ModifyPath");
            string installLoc = GetRegString(sub, "InstallLocation");
            string displayIcon = GetRegString(sub, "DisplayIcon");
            string publisher = GetRegString(sub, "Publisher");
            string version = GetRegString(sub, "DisplayVersion");
            string installDate = PathHelper.FormatInstallDate(GetRegString(sub, "InstallDate"));
            string urlInfo = GetRegString(sub, "URLInfoAbout");
            if (string.IsNullOrEmpty(urlInfo))
                urlInfo = GetRegString(sub, "HelpLink");

            int sysComp = GetRegInt(sub, "SystemComponent");
            int noRemove = GetRegInt(sub, "NoRemove");
            int windowsInstaller = GetRegInt(sub, "WindowsInstaller");
            string parentKey = GetRegString(sub, "ParentKeyName");
            string parentDisplay = GetRegString(sub, "ParentDisplayName");
            string releaseType = GetRegString(sub, "ReleaseType");

            // Completely empty stub with zero useful fields -> ignore
            if (string.IsNullOrEmpty(displayName) &&
                string.IsNullOrEmpty(uninstallStr) &&
                string.IsNullOrEmpty(quietUninstallStr) &&
                string.IsNullOrEmpty(installLoc))
            {
                return null;
            }

            List<string> hiddenReasons = new List<string>();
            if (sysComp == 1)
                hiddenReasons.Add("SystemComponent=1");
            if (!string.IsNullOrEmpty(parentKey) || !string.IsNullOrEmpty(parentDisplay))
                hiddenReasons.Add("子组件/补丁 (" + (!string.IsNullOrEmpty(parentDisplay) ? parentDisplay : parentKey) + ")");
            if (!string.IsNullOrEmpty(releaseType))
                hiddenReasons.Add("更新类型: " + releaseType);
            if (noRemove == 1)
                hiddenReasons.Add("NoRemove=1");
            if (string.IsNullOrEmpty(uninstallStr) && string.IsNullOrEmpty(quietUninstallStr))
                hiddenReasons.Add("无卸载命令");
            if (string.IsNullOrEmpty(displayName))
                hiddenReasons.Add("缺少 DisplayName");

            if (string.IsNullOrEmpty(displayName))
            {
                if (!string.IsNullOrEmpty(installLoc))
                    displayName = Path.GetFileName(PathHelper.NormalizePath(installLoc)) + " [" + subName + "]";
                else
                    displayName = subName;
            }

            if (windowsInstaller == 1 && string.IsNullOrEmpty(uninstallStr) && IsGuidLike(subName))
            {
                uninstallStr = "MsiExec.exe /X" + subName;
            }

            string inferredLocation = PathHelper.InferInstallLocation(installLoc,
                !string.IsNullOrEmpty(uninstallStr) ? uninstallStr : quietUninstallStr,
                displayIcon);

            long sizeKb = GetRegLong(sub, "EstimatedSize");

            string rootName = hive == RegistryHive.LocalMachine ? "HKEY_LOCAL_MACHINE"
                : (hive == RegistryHive.CurrentUser ? "HKEY_CURRENT_USER" : "HKEY_USERS");
            string viewSuffix = view == RegistryView.Registry32 ? " [WOW6432]" : "";
            string physicalSubKey = fullSubKeyPath;
            if (hive == RegistryHive.LocalMachine &&
                view == RegistryView.Registry32 &&
                Environment.Is64BitOperatingSystem &&
                physicalSubKey.StartsWith("SOFTWARE\\", StringComparison.OrdinalIgnoreCase) &&
                physicalSubKey.IndexOf("WOW6432Node\\", StringComparison.OrdinalIgnoreCase) < 0)
            {
                physicalSubKey = "SOFTWARE\\WOW6432Node\\" + physicalSubKey.Substring("SOFTWARE\\".Length);
            }

            SoftwareItem item = new SoftwareItem();
            item.Id = "REG|" + hiveLabel + "|" + subName;
            item.Name = displayName.Trim();
            item.Publisher = publisher.Trim();
            item.Version = version.Trim();
            item.InstallDate = installDate;
            item.EstimatedSizeKB = sizeKb;
            item.IsHiddenOrSystem = hiddenReasons.Count > 0;
            item.HiddenReason = string.Join("; ", hiddenReasons.ToArray());
            item.Source = item.IsHiddenOrSystem ? SoftwareSource.HiddenOrSystem : SoftwareSource.DesktopRegistry;
            item.SourceDetail = item.IsHiddenOrSystem
                ? (hiveLabel + " · " + item.HiddenReason)
                : hiveLabel;
            item.InstallLocation = inferredLocation;
            item.RegistryKeyPath = rootName + "\\" + physicalSubKey;
            item.RegistryHiveLabel = hiveLabel + viewSuffix;
            item.UninstallCommand = uninstallStr;
            item.QuietUninstallCommand = quietUninstallStr;
            item.ModifyCommand = modifyPath;
            item.DisplayIconPath = displayIcon;
            item.UrlInfoAbout = urlInfo;

            string primaryCmd = !string.IsNullOrEmpty(uninstallStr) ? uninstallStr : quietUninstallStr;
            string exe = PathHelper.ExtractExecutablePath(primaryCmd);
            if (!string.IsNullOrEmpty(exe) && !PathHelper.IsGenericSystemLauncher(exe))
                item.ExecutablePath = exe;

            if (IsGuidLike(subName))
                item.ProductCode = subName;

            CheckOrphanedStatus(item);
            return item;
        }

        private static void ScanInstallerUserData(
            Dictionary<string, SoftwareItem> byId,
            Dictionary<string, SoftwareItem> byProductCode,
            ScanConfig config)
        {
            try
            {
                using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey userData = hklm.OpenSubKey(InstallerUserDataSubKey, false))
                {
                    if (userData == null)
                        return;

                    foreach (string sid in userData.GetSubKeyNames())
                    {
                        try
                        {
                            using (RegistryKey products = userData.OpenSubKey(sid + "\\Products", false))
                            {
                                if (products == null)
                                    continue;

                                foreach (string packedGuid in products.GetSubKeyNames())
                                {
                                    try
                                    {
                                        using (RegistryKey props = products.OpenSubKey(packedGuid + "\\InstallProperties", false))
                                        {
                                            if (props == null)
                                                continue;

                                            string productCode = UnpackMsiGuid(packedGuid);
                                            if (!string.IsNullOrEmpty(productCode) && byProductCode.ContainsKey(productCode))
                                            {
                                                SoftwareItem existing = byProductCode[productCode];
                                                if (string.IsNullOrEmpty(existing.InstallLocation))
                                                    existing.InstallLocation = PathHelper.NormalizePath(GetRegString(props, "InstallLocation"));
                                                if (existing.EstimatedSizeKB <= 0)
                                                    existing.EstimatedSizeKB = GetRegLong(props, "EstimatedSize");
                                                continue;
                                            }

                                            string name = GetRegString(props, "DisplayName");
                                            if (string.IsNullOrEmpty(name))
                                                continue;

                                            int sysComp = GetRegInt(props, "SystemComponent");
                                            string uninstall = GetRegString(props, "UninstallString");
                                            if (string.IsNullOrEmpty(uninstall) && !string.IsNullOrEmpty(productCode))
                                                uninstall = "MsiExec.exe /X" + productCode;

                                            SoftwareItem item = new SoftwareItem();
                                            item.Id = "MSIREG|" + sid + "|" + packedGuid;
                                            item.Name = name.Trim();
                                            item.Publisher = GetRegString(props, "Publisher").Trim();
                                            item.Version = GetRegString(props, "DisplayVersion").Trim();
                                            item.InstallDate = PathHelper.FormatInstallDate(GetRegString(props, "InstallDate"));
                                            item.EstimatedSizeKB = GetRegLong(props, "EstimatedSize");
                                            item.ProductCode = productCode;
                                            item.DisplayIconPath = GetRegString(props, "DisplayIcon");
                                            item.InstallLocation = PathHelper.InferInstallLocation(
                                                GetRegString(props, "InstallLocation"), uninstall, item.DisplayIconPath);
                                            item.UninstallCommand = uninstall;
                                            item.ModifyCommand = GetRegString(props, "ModifyPath");
                                            item.RegistryKeyPath = "HKEY_LOCAL_MACHINE\\" + InstallerUserDataSubKey + "\\" + sid + "\\Products\\" + packedGuid + "\\InstallProperties";
                                            item.RegistryHiveLabel = "MSI-UserData";
                                            item.IsHiddenOrSystem = sysComp == 1;
                                            item.HiddenReason = sysComp == 1 ? "MSI SystemComponent=1" : "仅存在于 MSI 数据库";
                                            item.Source = sysComp == 1 ? SoftwareSource.HiddenOrSystem : SoftwareSource.MsiDatabase;
                                            item.SourceDetail = sysComp == 1 ? "MSI · SystemComponent=1" : "Windows Installer 数据库";

                                            if (item.IsHiddenOrSystem && !config.IncludeHiddenAndSystem)
                                                continue;

                                            CheckOrphanedStatus(item);
                                            MergeOrAdd(item, byId, byProductCode);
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
            }
            catch
            {
            }
        }

        private static void ScanMsiApiProducts(
            Dictionary<string, SoftwareItem> byId,
            Dictionary<string, SoftwareItem> byProductCode,
            ScanConfig config)
        {
            try
            {
                StringBuilder prodBuf = new StringBuilder(64);
                StringBuilder sidBuf = new StringBuilder(128);
                int index = 0;

                while (true)
                {
                    prodBuf.Length = 0;
                    sidBuf.Length = 0;
                    int ctx;
                    int sidLen = sidBuf.Capacity;
                    int res = NativeMethods.MsiEnumProductsEx(
                        null, null, NativeMethods.MSIINSTALLCONTEXT_ALL, index,
                        prodBuf, out ctx, sidBuf, ref sidLen);
                    if (res != 0)
                        break;

                    index++;
                    string productCode = prodBuf.ToString();
                    if (string.IsNullOrEmpty(productCode) || byProductCode.ContainsKey(productCode))
                        continue;

                    string sid = sidBuf.Length > 0 ? sidBuf.ToString() : null;
                    string name = GetMsiProp(productCode, sid, ctx, "InstalledProductName");
                    if (string.IsNullOrEmpty(name))
                        name = GetMsiProp(productCode, sid, ctx, "ProductName");
                    if (string.IsNullOrEmpty(name))
                        continue;

                    SoftwareItem item = new SoftwareItem();
                    item.Id = "MSIAPI|" + productCode;
                    item.Name = name.Trim();
                    item.Publisher = GetMsiProp(productCode, sid, ctx, "Publisher").Trim();
                    item.Version = GetMsiProp(productCode, sid, ctx, "VersionString").Trim();
                    item.InstallDate = PathHelper.FormatInstallDate(GetMsiProp(productCode, sid, ctx, "InstallDate"));
                    item.InstallLocation = PathHelper.NormalizePath(GetMsiProp(productCode, sid, ctx, "InstallLocation"));
                    item.DisplayIconPath = GetMsiProp(productCode, sid, ctx, "ProductIcon");
                    item.ProductCode = productCode;
                    item.UninstallCommand = "MsiExec.exe /X" + productCode;
                    item.Source = SoftwareSource.MsiDatabase;
                    item.SourceDetail = "MSI API 补充枚举";
                    item.RegistryHiveLabel = "MSI-API";
                    CheckOrphanedStatus(item);
                    MergeOrAdd(item, byId, byProductCode);
                }
            }
            catch
            {
            }
        }

        private static string GetMsiProp(string productCode, string sid, int ctx, string propName)
        {
            try
            {
                StringBuilder sb = new StringBuilder(512);
                int len = sb.Capacity;
                int res = NativeMethods.MsiGetProductInfoEx(productCode, sid, ctx, propName, sb, ref len);
                if (res == 0)
                    return sb.ToString();
            }
            catch
            {
            }
            return "";
        }

        private static void MergeOrAdd(
            SoftwareItem item,
            Dictionary<string, SoftwareItem> byId,
            Dictionary<string, SoftwareItem> byProductCode)
        {
            if (!string.IsNullOrEmpty(item.ProductCode))
            {
                SoftwareItem existing;
                if (byProductCode.TryGetValue(item.ProductCode, out existing))
                {
                    if (!existing.ExtraSources.Contains(item.SourceDetail))
                        existing.ExtraSources.Add(item.SourceDetail);
                    if (string.IsNullOrEmpty(existing.InstallLocation) && !string.IsNullOrEmpty(item.InstallLocation))
                        existing.InstallLocation = item.InstallLocation;
                    if (existing.EstimatedSizeKB <= 0 && item.EstimatedSizeKB > 0)
                        existing.EstimatedSizeKB = item.EstimatedSizeKB;
                    if (string.IsNullOrEmpty(existing.QuietUninstallCommand) && !string.IsNullOrEmpty(item.QuietUninstallCommand))
                        existing.QuietUninstallCommand = item.QuietUninstallCommand;
                    return;
                }
                byProductCode[item.ProductCode] = item;
            }

            // Dedup identical HKLM-64 / HKLM-32 / HKCU entries only when exact same Name + Version + UninstallCommand
            foreach (SoftwareItem exist in byId.Values)
            {
                if (string.Equals(exist.Name, item.Name, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(exist.Version, item.Version, StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrEmpty(exist.UninstallCommand) &&
                    string.Equals(exist.UninstallCommand, item.UninstallCommand, StringComparison.OrdinalIgnoreCase))
                {
                    if (!exist.ExtraSources.Contains(item.SourceDetail))
                        exist.ExtraSources.Add(item.SourceDetail);
                    if (exist.IsHiddenOrSystem && !item.IsHiddenOrSystem)
                    {
                        exist.IsHiddenOrSystem = false;
                        exist.Source = item.Source;
                        exist.SourceDetail = item.SourceDetail;
                    }
                    return;
                }
            }

            byId[item.Id] = item;
        }

        private static void CheckOrphanedStatus(SoftwareItem item)
        {
            if (!string.IsNullOrEmpty(item.InstallLocation))
            {
                if (!Directory.Exists(item.InstallLocation))
                {
                    item.IsOrphaned = true;
                    item.OrphanReason = "安装目录已不存在";
                    return;
                }
                try
                {
                    if (!PathHelper.IsProtectedSystemDirectory(item.InstallLocation))
                    {
                        bool anyEntry = false;
                        foreach (string e in Directory.EnumerateFileSystemEntries(item.InstallLocation))
                        {
                            anyEntry = true;
                            break;
                        }
                        if (!anyEntry)
                        {
                            item.IsOrphaned = true;
                            item.OrphanReason = "安装目录为空目录";
                            return;
                        }
                    }
                }
                catch
                {
                }
            }

            string cmd = !string.IsNullOrEmpty(item.UninstallCommand) ? item.UninstallCommand : item.QuietUninstallCommand;
            string exe = PathHelper.ExtractExecutablePath(cmd);
            if (!string.IsNullOrEmpty(exe) && !PathHelper.IsGenericSystemLauncher(exe))
            {
                string normExe = PathHelper.NormalizePath(exe);
                if (normExe.Length > 3 && normExe[1] == ':' && !File.Exists(normExe))
                {
                    item.IsOrphaned = true;
                    item.OrphanReason = "卸载程序文件缺失: " + Path.GetFileName(normExe);
                    return;
                }
            }

            if (!string.IsNullOrEmpty(item.DisplayIconPath))
            {
                string iconP;
                int iconIdx;
                PathHelper.ParseDisplayIcon(item.DisplayIconPath, out iconP, out iconIdx);
                if (!string.IsNullOrEmpty(iconP) && iconP.Length > 3 && iconP[1] == ':' && !File.Exists(iconP) &&
                    string.IsNullOrEmpty(item.InstallLocation))
                {
                    item.IsOrphaned = true;
                    item.OrphanReason = "程序主文件已不存在";
                }
            }
        }

        private static bool IsGuidLike(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Length != 38)
                return false;
            return text[0] == '{' && text[37] == '}';
        }

        private static string UnpackMsiGuid(string packed)
        {
            if (string.IsNullOrEmpty(packed) || packed.Length != 32)
                return "";
            try
            {
                // Reverse first 8, next 4, next 4, then swap pairs in remaining 16
                char[] c = packed.ToCharArray();
                StringBuilder sb = new StringBuilder(38);
                sb.Append('{');
                for (int i = 7; i >= 0; i--) sb.Append(c[i]);
                sb.Append('-');
                for (int i = 11; i >= 8; i--) sb.Append(c[i]);
                sb.Append('-');
                for (int i = 15; i >= 12; i--) sb.Append(c[i]);
                sb.Append('-');
                for (int i = 16; i < 20; i += 2) { sb.Append(c[i + 1]); sb.Append(c[i]); }
                sb.Append('-');
                for (int i = 20; i < 32; i += 2) { sb.Append(c[i + 1]); sb.Append(c[i]); }
                sb.Append('}');
                return sb.ToString().ToUpperInvariant();
            }
            catch
            {
                return "";
            }
        }

        private static string GetRegString(RegistryKey key, string valueName)
        {
            try
            {
                object val = key.GetValue(valueName);
                return val != null ? val.ToString() : "";
            }
            catch
            {
                return "";
            }
        }

        private static int GetRegInt(RegistryKey key, string valueName)
        {
            try
            {
                object val = key.GetValue(valueName);
                if (val == null) return 0;
                return Convert.ToInt32(val);
            }
            catch
            {
                return 0;
            }
        }

        private static long GetRegLong(RegistryKey key, string valueName)
        {
            try
            {
                object val = key.GetValue(valueName);
                if (val == null) return 0;
                return Convert.ToInt64(val);
            }
            catch
            {
                return 0;
            }
        }
    }
}
