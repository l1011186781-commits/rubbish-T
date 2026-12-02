using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace OmniUninstaller
{
    public enum SoftwareSource
    {
        DesktopRegistry,
        HiddenOrSystem,
        MsiDatabase,
        StoreAppx,
        PackageManager,
        PortableApp
    }

    public class SoftwareItem
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Publisher { get; set; }
        public string Version { get; set; }
        public string InstallDate { get; set; }
        public long EstimatedSizeKB { get; set; }
        public SoftwareSource Source { get; set; }
        public string SourceDetail { get; set; }
        public string InstallLocation { get; set; }
        public string RegistryKeyPath { get; set; }
        public string RegistryHiveLabel { get; set; }
        public string UninstallCommand { get; set; }
        public string QuietUninstallCommand { get; set; }
        public string ModifyCommand { get; set; }
        public string DisplayIconPath { get; set; }
        public string ExecutablePath { get; set; }
        public string PackageFullName { get; set; }
        public string ProductCode { get; set; }
        public string HiddenReason { get; set; }
        public bool IsHiddenOrSystem { get; set; }
        public bool IsOrphaned { get; set; }
        public string OrphanReason { get; set; }
        public string UrlInfoAbout { get; set; }
        public List<string> ExtraSources { get; set; }
        public List<string> ShortcutPaths { get; set; }

        private string _cachedSearchText;

        public SoftwareItem()
        {
            Name = "";
            Publisher = "";
            Version = "";
            InstallDate = "";
            SourceDetail = "";
            InstallLocation = "";
            RegistryKeyPath = "";
            RegistryHiveLabel = "";
            UninstallCommand = "";
            QuietUninstallCommand = "";
            ModifyCommand = "";
            DisplayIconPath = "";
            ExecutablePath = "";
            PackageFullName = "";
            ProductCode = "";
            HiddenReason = "";
            OrphanReason = "";
            UrlInfoAbout = "";
            ExtraSources = new List<string>();
            ShortcutPaths = new List<string>();
        }

        public string GetSourceCategoryLabel()
        {
            switch (Source)
            {
                case SoftwareSource.DesktopRegistry:
                    return "桌面程序";
                case SoftwareSource.HiddenOrSystem:
                    return "隐藏/系统组件";
                case SoftwareSource.MsiDatabase:
                    return "MSI 数据库";
                case SoftwareSource.StoreAppx:
                    return "商店/MSIX";
                case SoftwareSource.PackageManager:
                    return "包管理器/平台";
                case SoftwareSource.PortableApp:
                    return "绿色/未注册软件";
                default:
                    return "其他";
            }
        }

        public string GetFormattedSize()
        {
            if (EstimatedSizeKB <= 0)
                return "-";
            if (EstimatedSizeKB < 1024)
                return string.Format("{0} KB", EstimatedSizeKB);
            double mb = EstimatedSizeKB / 1024.0;
            if (mb < 1024.0)
                return string.Format("{0:F1} MB", mb);
            double gb = mb / 1024.0;
            return string.Format("{0:F2} GB", gb);
        }

        public string GetSearchBlob()
        {
            if (_cachedSearchText == null)
            {
                _cachedSearchText = (
                    (Name ?? "") + "\n" +
                    (Publisher ?? "") + "\n" +
                    (Version ?? "") + "\n" +
                    (SourceDetail ?? "") + "\n" +
                    (InstallLocation ?? "") + "\n" +
                    (RegistryKeyPath ?? "") + "\n" +
                    (PackageFullName ?? "") + "\n" +
                    (HiddenReason ?? "") + "\n" +
                    (ProductCode ?? "")
                ).ToLowerInvariant();
            }
            return _cachedSearchText;
        }

        public void InvalidateSearchCache()
        {
            _cachedSearchText = null;
        }
    }

    public enum LeftoverType
    {
        Directory,
        File,
        Shortcut,
        RegistryKey,
        RegistryValue
    }

    public class LeftoverItem
    {
        public LeftoverType Kind { get; set; }
        public string Path { get; set; }
        public string ValueName { get; set; }
        public string Reason { get; set; }
        public bool SelectedByDefault { get; set; }
        public long SizeBytes { get; set; }

        public LeftoverItem()
        {
            Path = "";
            ValueName = "";
            Reason = "";
        }

        public string GetKindLabel()
        {
            switch (Kind)
            {
                case LeftoverType.Directory:
                    return "残留目录";
                case LeftoverType.File:
                    return "残留文件";
                case LeftoverType.Shortcut:
                    return "失效快捷方式";
                case LeftoverType.RegistryKey:
                    return "注册表项";
                case LeftoverType.RegistryValue:
                    return "注册表键值";
                default:
                    return "其他";
            }
        }
    }

    public class ScanConfig
    {
        public bool IncludeHiddenAndSystem { get; set; }
        public bool IncludeStoreSystemApps { get; set; }
        public bool ScanPortableApps { get; set; }
        public bool ScanWinGet { get; set; }
        public bool ComputeMissingSizes { get; set; }
        public bool JunkIncludeDownloadsInstallers { get; set; }
        public bool JunkScanEmptyAndOrphanFolders { get; set; }
        public bool JunkScanOrphanRegistry { get; set; }
        public int ConfigVersion { get; set; }
        public int JunkLargeFileThresholdMB { get; set; }
        public List<string> CustomFolders { get; set; }
        public List<string> JunkWhitelist { get; set; }

        public ScanConfig()
        {
            IncludeHiddenAndSystem = true;
            IncludeStoreSystemApps = true;
            ScanPortableApps = true;
            ScanWinGet = true;
            ComputeMissingSizes = true;
            JunkIncludeDownloadsInstallers = true;
            JunkScanEmptyAndOrphanFolders = true;
            JunkScanOrphanRegistry = true;
            ConfigVersion = 2;
            JunkLargeFileThresholdMB = 50;
            CustomFolders = new List<string>();
            JunkWhitelist = new List<string>();
        }

        public static string GetDataDirectory()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "RubbishT");
        }

        private static string GetLegacyDataDirectory()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "OmniUninstaller");
        }

        public static string GetConfigFilePath()
        {
            return Path.Combine(GetDataDirectory(), "config.json");
        }

        public static ScanConfig Load()
        {
            try
            {
                string path = GetConfigFilePath();
                if (!File.Exists(path))
                {
                    string legacy = Path.Combine(GetLegacyDataDirectory(), "config.json");
                    if (File.Exists(legacy))
                        path = legacy;
                }
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path, System.Text.Encoding.UTF8);
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    ScanConfig cfg = ser.Deserialize<ScanConfig>(json);
                    if (cfg != null)
                    {
                        if (cfg.CustomFolders == null)
                            cfg.CustomFolders = new List<string>();
                        if (cfg.JunkWhitelist == null)
                            cfg.JunkWhitelist = new List<string>();
                        if (cfg.JunkLargeFileThresholdMB <= 0)
                            cfg.JunkLargeFileThresholdMB = 50;
                        if (cfg.ConfigVersion < 2)
                        {
                            cfg.ConfigVersion = 2;
                            cfg.JunkScanOrphanRegistry = true;
                        }
                        return cfg;
                    }
                }
            }
            catch
            {
            }
            return new ScanConfig();
        }

        public void Save()
        {
            try
            {
                string path = GetConfigFilePath();
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                File.WriteAllText(path, ser.Serialize(this), System.Text.Encoding.UTF8);
            }
            catch
            {
            }
        }
    }

    public class WindowStateConfig
    {
        public int X { get; set; }
        public int Y { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public bool IsMaximized { get; set; }
        public int SplitterDistance { get; set; }
        public bool HasSavedBounds { get; set; }
        public bool DarkMode { get; set; }
        public bool SidebarCollapsed { get; set; }
        public int UiSchemaVersion { get; set; }

        public WindowStateConfig()
        {
            Width = 1440;
            Height = 900;
            SplitterDistance = 380;
            HasSavedBounds = false;
            DarkMode = true; // Fluent dark tech default (#0D1117)
            SidebarCollapsed = false;
            UiSchemaVersion = 3;
        }

        public static string GetWindowStatePath()
        {
            return Path.Combine(ScanConfig.GetDataDirectory(), "window.json");
        }

        public static WindowStateConfig Load()
        {
            try
            {
                string path = GetWindowStatePath();
                if (!File.Exists(path))
                {
                    string legacy = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "OmniUninstaller", "window.json");
                    if (File.Exists(legacy))
                        path = legacy;
                }
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path, System.Text.Encoding.UTF8);
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    WindowStateConfig cfg = ser.Deserialize<WindowStateConfig>(json);
                    if (cfg != null && cfg.Width >= 600 && cfg.Height >= 400)
                    {
                        if (cfg.UiSchemaVersion < 3)
                        {
                            cfg.UiSchemaVersion = 3;
                            cfg.DarkMode = true;
                            cfg.Width = 1440;
                            cfg.Height = 900;
                            cfg.HasSavedBounds = false;
                            cfg.SidebarCollapsed = false;
                        }
                        return cfg;
                    }
                }
            }
            catch
            {
            }
            return new WindowStateConfig();
        }

        public void Save()
        {
            try
            {
                string path = GetWindowStatePath();
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                File.WriteAllText(path, ser.Serialize(this), System.Text.Encoding.UTF8);
            }
            catch
            {
            }
        }
    }

    public class ScanSummary
    {
        public int TotalCount { get; set; }
        public int DesktopCount { get; set; }
        public int HiddenSystemCount { get; set; }
        public int MsiDatabaseCount { get; set; }
        public int StoreCount { get; set; }
        public int PackageManagerCount { get; set; }
        public int PortableCount { get; set; }
        public int OrphanedCount { get; set; }
        public long ElapsedMs { get; set; }
    }

    public enum JunkCategory
    {
        WindowsCache,
        AppAndBrowserCache,
        UselessFolders,
        RegistryJunk,
        LargeJunkStorage
    }

    public enum JunkRiskLevel
    {
        Safe,
        Review,
        Caution
    }

    public class JunkItem
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Path { get; set; }
        public List<string> AdditionalPaths { get; set; }
        public bool IsDirectory { get; set; }
        public bool IsRegistry { get; set; }
        public string RegistryValueName { get; set; }
        public bool IsRecycleBin { get; set; }
        public bool WildcardMatch { get; set; }
        public string FilePattern { get; set; }
        public JunkCategory Category { get; set; }
        public JunkRiskLevel Risk { get; set; }
        public long SizeBytes { get; set; }
        public int FileCount { get; set; }
        public string LastModified { get; set; }
        public string Description { get; set; }
        public string CleanImpact { get; set; }
        public string WorryFreeHint { get; set; }
        public bool Checked { get; set; }
        public bool RequiresAdmin { get; set; }
        public bool ExcludeFromGrandTotal { get; set; }

        private string _cachedSearchText;

        public JunkItem()
        {
            Id = "";
            Name = "";
            Path = "";
            AdditionalPaths = new List<string>();
            RegistryValueName = "";
            FilePattern = "";
            LastModified = "";
            Description = "";
            CleanImpact = "";
            WorryFreeHint = "";
        }

        public string GetCategoryLabel()
        {
            switch (Category)
            {
                case JunkCategory.WindowsCache: return "Windows 缓存";
                case JunkCategory.AppAndBrowserCache: return "应用与浏览器缓存";
                case JunkCategory.UselessFolders: return "无用文件夹/空目录";
                case JunkCategory.RegistryJunk: return "注册表孤儿残留";
                case JunkCategory.LargeJunkStorage: return "大体积无用存储";
                default: return "其他垃圾";
            }
        }

        public string GetRiskLabel()
        {
            switch (Risk)
            {
                case JunkRiskLevel.Safe: return "安全可删";
                case JunkRiskLevel.Review: return "建议核对";
                case JunkRiskLevel.Caution: return "谨慎处理";
                default: return "建议核对";
            }
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes <= 0)
                return "0 B";
            if (bytes < 1024)
                return string.Format("{0} B", bytes);
            double kb = bytes / 1024.0;
            if (kb < 1024.0)
                return string.Format("{0:F0} KB", kb);
            double mb = kb / 1024.0;
            if (mb < 1024.0)
                return string.Format("{0:F1} MB", mb);
            double gb = mb / 1024.0;
            return string.Format("{0:F2} GB", gb);
        }

        public string GetFormattedSize()
        {
            if (IsRegistry)
                return string.Format("{0} 项注册表", Math.Max(1, FileCount));
            if (SizeBytes <= 0 && IsDirectory && FileCount == 0)
                return "0 KB (空)";
            return FormatBytes(SizeBytes);
        }

        public string GetSearchBlob()
        {
            if (_cachedSearchText == null)
            {
                _cachedSearchText = (
                    (Name ?? "") + "\n" +
                    (Path ?? "") + "\n" +
                    (RegistryValueName ?? "") + "\n" +
                    (AdditionalPaths != null ? string.Join("\n", AdditionalPaths.ToArray()) : "") + "\n" +
                    GetCategoryLabel() + "\n" +
                    GetRiskLabel() + "\n" +
                    (Description ?? "") + "\n" +
                    (CleanImpact ?? "")
                ).ToLowerInvariant();
            }
            return _cachedSearchText;
        }
    }

    public class JunkScanSummary
    {
        public int TotalCount { get; set; }
        public long TotalBytes { get; set; }
        public int WindowsCacheCount { get; set; }
        public long WindowsCacheBytes { get; set; }
        public int AppCacheCount { get; set; }
        public long AppCacheBytes { get; set; }
        public int UselessFolderCount { get; set; }
        public long UselessFolderBytes { get; set; }
        public int RegistryJunkCount { get; set; }
        public int LargeStorageCount { get; set; }
        public long LargeStorageBytes { get; set; }
        public long ElapsedMs { get; set; }
    }

    public class JunkCleanResult
    {
        public int DeletedItemsCount { get; set; }
        public int DeletedFilesCount { get; set; }
        public long FreedBytes { get; set; }
        public int SkippedLockedCount { get; set; }
        public List<string> Errors { get; set; }

        public JunkCleanResult()
        {
            Errors = new List<string>();
        }
    }

    public enum SafetyVerdict
    {
        WorryFree,
        ConfirmFirst,
        DoNotRemove
    }

    public class ItemAdvisory
    {
        public SafetyVerdict Verdict { get; set; }
        public string VerdictTitle { get; set; }
        public string ItemType { get; set; }
        public string Consequence { get; set; }
        public string Recommendation { get; set; }
    }

    public static class SafetyAdvisor
    {
        public static ItemAdvisory EvaluateSoftware(SoftwareItem item)
        {
            ItemAdvisory adv = new ItemAdvisory();
            if (item == null)
                return adv;

            if (item.IsOrphaned)
            {
                adv.Verdict = SafetyVerdict.WorryFree;
                adv.VerdictTitle = "可以无虑卸载/清理";
                adv.ItemType = "已失效的软件残留条目（主程序或卸载器已丢失）";
                adv.Consequence = "清理只会删除无效的注册表卸载记录及空留路径（删除前自动备份 .reg），不会影响其他正常软件。";
                adv.Recommendation = "建议直接清理：可放心消除列表中的无效/标红残余。";
                return adv;
            }

            string name = (item.Name ?? "").ToLowerInvariant();
            string pub = (item.Publisher ?? "").ToLowerInvariant();
            string hidden = (item.HiddenReason ?? "").ToLowerInvariant();

            bool isRuntime = name.Contains("visual c++") || name.Contains("redistributable") ||
                             name.Contains(".net ") || name.Contains("dotnet") || name.Contains("windows desktop runtime") ||
                             name.Contains("directx") || name.Contains("webview2") || name.Contains("openal") ||
                             name.Contains("vulkan") || name.Contains("physx") || name.Contains("vcredist") ||
                             name.Contains("universal crt") || name.Contains("windows app runtime");

            bool isDriver = name.Contains("driver") || name.Contains("驱动") || name.Contains("chipset") ||
                            name.Contains("realtek") || name.Contains("audio") || name.Contains("ethernet") ||
                            name.Contains("bluetooth") || name.Contains("wlan") || name.Contains("wi-fi") ||
                            (pub.Contains("nvidia") && (name.Contains("graphics") || name.Contains("audio") || name.Contains("physx"))) ||
                            (pub.Contains("intel") && (name.Contains("graphics") || name.Contains("management engine") || name.Contains("chipset"))) ||
                            (pub.Contains("advanced micro") && (name.Contains("driver") || name.Contains("chipset")));

            bool isPatchOrCore = name.StartsWith("kb") || name.StartsWith("update for") || name.StartsWith("security update") ||
                                 hidden.Contains("systemcomponent") || hidden.Contains("更新/补丁");

            if (isRuntime || isDriver || isPatchOrCore || item.Source == SoftwareSource.HiddenOrSystem || item.IsHiddenOrSystem)
            {
                adv.Verdict = SafetyVerdict.DoNotRemove;
                adv.VerdictTitle = "不建议随意卸载（系统/运行依赖）";
                if (isDriver)
                {
                    adv.ItemType = "硬件驱动程序与主板/显卡底层支撑组件";
                    adv.Consequence = "卸载后可能导致屏幕分辨率异常、外设失灵、没有声音或断网，且系统功能受损。";
                }
                else if (isRuntime)
                {
                    adv.ItemType = "公共系统运行库（多款游戏、办公与设计软件的共用底座）";
                    adv.Consequence = "卸载后极易导致 Adobe、Steam 游戏、微信或工具软件启动报错“找不到 VCRUNTIME/DLL”。";
                }
                else
                {
                    adv.ItemType = "Windows 系统组件、安全补丁或被厂商标记隐藏的依赖模块";
                    adv.Consequence = "强行移除可能破坏相关联主程序或造成系统组件功能缺损，通常无需手动卸载。";
                }
                adv.Recommendation = "请勿随意删除，除非明确知道它是已废旧版本且故障排查需要重装。";
                return adv;
            }

            if (item.Source == SoftwareSource.StoreAppx)
            {
                string detail = (item.SourceDetail ?? "").ToLowerInvariant();
                bool isBuiltIn = detail.Contains("systemapps") || name.Contains("microsoft store") ||
                                 name.Contains("winget") || name.Contains("终端") || name.Contains("terminal") ||
                                 name.Contains("xbox");
                if (isBuiltIn)
                {
                    adv.Verdict = SafetyVerdict.ConfirmFirst;
                    adv.VerdictTitle = "系统内置应用 · 卸载前请确认";
                    adv.ItemType = "Windows 自带商店或系统级现代应用（UWP / MSIX）";
                    adv.Consequence = "卸载后部分 Windows 自带工具或系统关联入口将消失，多数可通过 Microsoft Store 找回。";
                    adv.Recommendation = "若平时常用系统自带功能建议保留；如确不需要可确认后卸载。";
                }
                else
                {
                    adv.Verdict = SafetyVerdict.WorryFree;
                    adv.VerdictTitle = "可以无虑卸载";
                    adv.ItemType = "Microsoft Store 商店安装的独立第三方应用";
                    adv.Consequence = "通过系统沙盒卸载会连带清除其沙盒数据且无残留，不影响其他软件或系统稳定。";
                    adv.Recommendation = "可无虑卸载：需要时随时可在应用商店重新安装。";
                }
                return adv;
            }

            if (item.Source == SoftwareSource.PackageManager)
            {
                adv.Verdict = SafetyVerdict.ConfirmFirst;
                adv.VerdictTitle = "卸载前请核对存档与环境";
                adv.ItemType = "包管理器工具 / 游戏平台已安装项目（" + (string.IsNullOrEmpty(item.SourceDetail) ? "平台管理" : item.SourceDetail) + "）";
                adv.Consequence = "移除主程序后游戏或命令行工具将不可用，本地模组或未开启云同步的存档需留意提前备份。";
                adv.Recommendation = "如确定不再游玩或使用该工具，备份存档后即可放心卸载。";
                return adv;
            }

            if (item.Source == SoftwareSource.PortableApp)
            {
                adv.Verdict = SafetyVerdict.WorryFree;
                adv.VerdictTitle = "可以无虑移除";
                adv.ItemType = "绿色免安装 / 便携独立软件";
                adv.Consequence = "不涉及系统核心服务与注册表，清理时会将程序目录（位于共享下载目录时仅删单文件）移入回收站。";
                adv.Recommendation = "可无虑清理：只需瞄一眼目录内是否存有个人导出文档或作品即可。";
                return adv;
            }

            adv.Verdict = SafetyVerdict.WorryFree;
            adv.VerdictTitle = "可以无虑卸载";
            adv.ItemType = "常规用户级桌面应用程序";
            adv.Consequence = "调用官方卸载流程仅移除本软件本体，不会破坏 Windows 系统稳定；部分软件可能保留个人配置待向导二次清理。";
            adv.Recommendation = "如已不再使用该软件，可安心点击“卸载程序”或“强力清理”移除。";
            return adv;
        }

        public static ItemAdvisory EvaluateJunk(JunkItem item)
        {
            ItemAdvisory adv = new ItemAdvisory();
            if (item == null)
                return adv;

            adv.ItemType = string.IsNullOrEmpty(item.Description) ? item.GetCategoryLabel() : item.Description;
            adv.Consequence = string.IsNullOrEmpty(item.CleanImpact) ? "清理后可释放对应磁盘空间。" : item.CleanImpact;

            if (item.Risk == JunkRiskLevel.Safe)
            {
                adv.Verdict = SafetyVerdict.WorryFree;
                adv.VerdictTitle = "可以无虑直接删除";
                adv.Recommendation = !string.IsNullOrEmpty(item.WorryFreeHint)
                    ? item.WorryFreeHint
                    : "完全安全：属于临时/纯缓存或空目录，删后不影响程序功能与个人数据，系统按需重建。";
            }
            else if (item.Risk == JunkRiskLevel.Review)
            {
                adv.Verdict = SafetyVerdict.ConfirmFirst;
                adv.VerdictTitle = "建议核对用途后再删";
                adv.Recommendation = !string.IsNullOrEmpty(item.WorryFreeHint)
                    ? item.WorryFreeHint
                    : "默认不自动勾选：建议先点击“打开目录”核对是否含需要留存的历史图片或残留数据。";
            }
            else
            {
                adv.Verdict = SafetyVerdict.DoNotRemove;
                adv.VerdictTitle = "请谨慎评估，确认无用再删";
                adv.Recommendation = !string.IsNullOrEmpty(item.WorryFreeHint)
                    ? item.WorryFreeHint
                    : "默认禁止自动勾选：可能包含旧版系统备份或个人接收安装包/文档，删前请务必确认。";
            }
            return adv;
        }
    }
}
