using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace OmniUninstaller
{
    internal static class JunkScanner
    {
        private static readonly HashSet<string> ProtectedAppFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Microsoft", "Microsoft.NET", "Windows", "WindowsApps", "ModifiableWindowsApps",
            "Common Files", "Uninstall Information", "Reference Assemblies", "MSBuild",
            "Windows Defender", "Windows Defender Advanced Threat Protection", "Windows Mail",
            "Windows Media Player", "Windows Multimedia Platform", "Windows NT",
            "Windows Photo Viewer", "Windows Portable Devices", "WindowsPowerShell", "PowerShell",
            "Internet Explorer", "dotnet", "Package Cache", "Packages", "USOShared", "USMT",
            "Intel", "AMD", "NVIDIA", "NVIDIA Corporation", "Realtek", "Vulkan", "DirectX",
            "D3DSCache", "CrashDumps", "Temp", "Temporary Internet Files", "ElevatedDiagnostics",
            "ConnectedDevicesPlatform", "IsolatedStorage", "Publishers", "Low", "History",
            "INetCache", "INetCookies", "PackageManagement", "RubbishT", "OmniUninstaller",
            "System Volume Information", "$RECYCLE.BIN", "Recovery", "PerfLogs", "Config.Msi",
            "Users", "Program Files", "Program Files (x86)", "ProgramData", "boot", "EFI"
        };

        private static readonly HashSet<string> ProtectedAppDataFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Microsoft", "Windows", "WindowsApps", "Packages", "ConnectedDevicesPlatform",
            "CrashDumps", "D3DSCache", "Temp", "Low", "Publishers", "ElevatedDiagnostics",
            "IsolatedStorage", "VirtualStore", "PeerDistRepub", "PlaceholderTileLogoFolder",
            "Google", "Mozilla", "Apple", "Adobe", "NVIDIA", "NVIDIA Corporation", "AMD", "Intel",
            "Realtek", "Qualcomm", "Logitech", "Razer", "Corsair", "Valve", "Steam",
            "Programs", "npm", "npm-cache", "pip", "NuGet", "pnpm", "yarn", "Cargo", "rustup",
            "JetBrains", "Python", "Oracle", "Java", "dotnet", "Git", "GitHub CLI",
            "SquirrelTemp", "squirrel-temp", "IconCache.db", "Assembly", "Identities",
            "RubbishT", "OmniUninstaller", "Tencent", "DingTalk", "Feishu", "Kingsoft", "WPS",
            "Baidu", "Netease", "OpenAI", "Anthropic", "Claude", "Antigravity"
        };

        private static readonly HashSet<string> ProtectedRegistryVendors = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Microsoft", "Policies", "Classes", "RegisteredApplications", "Clients", "ODBC",
            "AppDataLow", "Sysinternals", "Wine", "Google", "Mozilla", "Apple", "Adobe",
            "NVIDIA Corporation", "NVIDIA", "AMD", "ATI Technologies", "Intel", "Realtek",
            "Qualcomm", "Logitech", "Valve", "Steam", "Oracle", "JavaSoft", "Python",
            "LLVM", "CMake", "Git", "JetBrains", "RubbishT", "OmniUninstaller",
            "7-Zip", "WinRAR", "Tencent", "Kingsoft", "DirectX", "Khronos"
        };

        private static readonly string[] SafeAppCacheSubdirs = new string[]
        {
            "Cache",
            "Code Cache",
            "GPUCache",
            "DawnCache",
            "DawnGraphiteCache",
            "DawnWebGPUCache",
            "ShaderCache",
            "WebCache",
            "CachedData",
            "CachedExtensionVSIXs",
            "Service Worker\\CacheStorage",
            "Crashpad",
            "Crashpad\\reports",
            "CrashReports",
            "logs",
            "Logs"
        };

        public static List<JunkItem> ScanAll(
            ScanConfig config,
            List<SoftwareItem> installedApps,
            Action<string> progressCallback,
            out JunkScanSummary summary)
        {
            Stopwatch sw = Stopwatch.StartNew();
            if (config == null)
                config = new ScanConfig();

            if ((installedApps == null || installedApps.Count == 0) &&
                (config.JunkScanEmptyAndOrphanFolders || config.JunkScanOrphanRegistry))
            {
                if (progressCallback != null)
                    progressCallback("正在索引已安装软件清单以精准识别孤儿残留...");
                long unusedMs;
                installedApps = MasterScanner.ScanFastCore(config, null, out unusedMs);
            }

            List<string> installedRoots = null;
            HashSet<string> installedTokens = null;
            if (config.JunkScanEmptyAndOrphanFolders || config.JunkScanOrphanRegistry)
            {
                BuildInstalledFootprint(installedApps, out installedRoots, out installedTokens);
            }

            long lastNotifyMs = -1000;
            Action<string> throttledNotify = delegate(string msg)
            {
                if (progressCallback == null) return;
                long nowMs = sw.ElapsedMilliseconds;
                if (nowMs - lastNotifyMs >= 90)
                {
                    lastNotifyMs = nowMs;
                    progressCallback(msg);
                }
            };
            throttledNotify("正在并发扫描系统缓存、应用缓存、孤儿目录与无效注册表...");

            Task<List<JunkItem>> tWin = Task<List<JunkItem>>.Factory.StartNew(delegate
            {
                return ScanWindowsCaches();
            });
            Task<List<JunkItem>> tApp = Task<List<JunkItem>>.Factory.StartNew(delegate
            {
                return ScanAppAndBrowserCaches();
            });
            Task<List<JunkItem>> tFolders = Task<List<JunkItem>>.Factory.StartNew(delegate
            {
                return config.JunkScanEmptyAndOrphanFolders
                    ? ScanUselessAndOrphanFolders(config, installedRoots, installedTokens)
                    : new List<JunkItem>();
            });
            Task<List<JunkItem>> tReg = Task<List<JunkItem>>.Factory.StartNew(delegate
            {
                return config.JunkScanOrphanRegistry
                    ? ScanOrphanRegistryJunk(config, installedTokens)
                    : new List<JunkItem>();
            });
            Task<List<JunkItem>> tLarge = Task<List<JunkItem>>.Factory.StartNew(delegate
            {
                return ScanLargeJunkFiles(config);
            });

            Task.WaitAll(tWin, tApp, tFolders, tReg, tLarge);
            throttledNotify("正在汇总与去重扫描结果...");

            List<JunkItem> merged = new List<JunkItem>(
                tWin.Result.Count + tApp.Result.Count + tFolders.Result.Count + tReg.Result.Count + tLarge.Result.Count);
            Dictionary<string, JunkItem> dedup = new Dictionary<string, JunkItem>(StringComparer.OrdinalIgnoreCase);

            MergeList(tWin.Result, dedup, merged, config.JunkWhitelist);
            MergeList(tApp.Result, dedup, merged, config.JunkWhitelist);
            MergeList(tFolders.Result, dedup, merged, config.JunkWhitelist);
            MergeList(tReg.Result, dedup, merged, config.JunkWhitelist);
            MergeList(tLarge.Result, dedup, merged, config.JunkWhitelist);

            merged.Sort(delegate(JunkItem a, JunkItem b)
            {
                int cmp = b.SizeBytes.CompareTo(a.SizeBytes);
                if (cmp != 0) return cmp;
                if (a.IsRegistry != b.IsRegistry) return a.IsRegistry ? 1 : -1;
                return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            });

            sw.Stop();
            summary = BuildSummary(merged, sw.ElapsedMilliseconds);
            return merged;
        }

        private static void MergeList(List<JunkItem> source, Dictionary<string, JunkItem> dedup, List<JunkItem> target, List<string> whitelist)
        {
            if (source == null) return;
            foreach (JunkItem it in source)
            {
                if (!it.IsRecycleBin && !it.IsRegistry && PathHelper.IsWhitelisted(it.Path, whitelist))
                    continue;
                if (!it.IsRegistry && it.AdditionalPaths != null && it.AdditionalPaths.Count > 0 && whitelist != null && whitelist.Count > 0)
                {
                    for (int i = it.AdditionalPaths.Count - 1; i >= 0; i--)
                    {
                        if (PathHelper.IsWhitelisted(it.AdditionalPaths[i], whitelist))
                            it.AdditionalPaths.RemoveAt(i);
                    }
                }
                string key = it.IsRegistry
                    ? ("REG|" + (it.Path ?? "") + "|" + (it.RegistryValueName ?? ""))
                    : ((it.Path ?? "") + "|" + (it.FilePattern ?? ""));
                if (dedup.ContainsKey(key))
                    continue;
                if (string.IsNullOrEmpty(it.Id))
                    it.Id = Guid.NewGuid().ToString("N");
                dedup[key] = it;
                target.Add(it);
            }
        }

        public static JunkScanSummary BuildSummary(List<JunkItem> items, long elapsedMs)
        {
            JunkScanSummary s = new JunkScanSummary();
            s.ElapsedMs = elapsedMs;
            if (items == null) return s;

            s.TotalCount = items.Count;
            foreach (JunkItem it in items)
            {
                if (!it.ExcludeFromGrandTotal)
                    s.TotalBytes += it.SizeBytes;
                switch (it.Category)
                {
                    case JunkCategory.WindowsCache:
                        s.WindowsCacheCount++;
                        s.WindowsCacheBytes += it.SizeBytes;
                        break;
                    case JunkCategory.AppAndBrowserCache:
                        s.AppCacheCount++;
                        s.AppCacheBytes += it.SizeBytes;
                        break;
                    case JunkCategory.UselessFolders:
                        s.UselessFolderCount++;
                        s.UselessFolderBytes += it.SizeBytes;
                        break;
                    case JunkCategory.RegistryJunk:
                        s.RegistryJunkCount++;
                        break;
                    case JunkCategory.LargeJunkStorage:
                        s.LargeStorageCount++;
                        s.LargeStorageBytes += it.SizeBytes;
                        break;
                }
            }
            return s;
        }

        private static ParallelOptions CreateBoundedIoOptions()
        {
            // Limit per-task I/O workers to avoid saturating NTFS MFT / disk queues when multiple scanners run concurrently
            ParallelOptions opts = new ParallelOptions();
            opts.MaxDegreeOfParallelism = Math.Max(2, Math.Min(4, Environment.ProcessorCount / 2));
            return opts;
        }

        private class CacheTargetDef
        {
            public string Name;
            public string Path;
            public List<string> ExtraPaths;
            public string Description;
            public string Impact;
            public string WorryFreeHint;
            public JunkRiskLevel Risk;
            public bool Checked;
            public bool Admin;
            public long MinBytes;
        }

        private static List<JunkItem> ScanWindowsCaches()
        {
            ConcurrentBag<JunkItem> bag = new ConcurrentBag<JunkItem>();
            string winDir = PathHelper.NormalizePath(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string progData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            string userTemp = PathHelper.NormalizePath(Path.GetTempPath());
            string sysDrive = !string.IsNullOrEmpty(winDir) ? Path.GetPathRoot(winDir).TrimEnd('\\') : "C:";

            List<CacheTargetDef> targets = new List<CacheTargetDef>();
            if (!string.IsNullOrEmpty(userTemp))
            {
                targets.Add(new CacheTargetDef
                {
                    Name = "用户临时文件缓存 (Temp)",
                    Path = userTemp,
                    Description = "Windows 与应用程序运行、安装解压时残留的临时文件",
                    Impact = "安全可删：正在被当前程序占用的临时文件会自动安全跳过，不影响正常运行。",
                    Risk = JunkRiskLevel.Safe,
                    Checked = true,
                    Admin = false,
                    MinBytes = 4096
                });
            }

            if (!string.IsNullOrEmpty(winDir))
            {
                targets.Add(new CacheTargetDef
                {
                    Name = "Windows 系统临时目录",
                    Path = Path.Combine(winDir, "Temp"),
                    Description = "系统服务及安装程序留下的临时解压文件与安装日志",
                    Impact = "安全可删：清理系统级临时目录可释放空间，正在占用项会自动跳过；可能需管理员权限。",
                    Risk = JunkRiskLevel.Safe,
                    Checked = true,
                    Admin = true,
                    MinBytes = 4096
                });
                targets.Add(new CacheTargetDef
                {
                    Name = "Windows 更新下载缓存",
                    Path = Path.Combine(winDir, "SoftwareDistribution\\Download"),
                    Description = "Windows Update 下载的补丁与系统更新安装缓存文件",
                    Impact = "安全可删：已安装更新的缓存可放心清除；未完成更新后续需要时会重新下载。",
                    Risk = JunkRiskLevel.Safe,
                    Checked = true,
                    Admin = true,
                    MinBytes = 1024 * 64
                });
                targets.Add(new CacheTargetDef
                {
                    Name = "Windows 传递优化缓存",
                    Path = Path.Combine(winDir, "ServiceProfiles\\NetworkService\\AppData\\Local\\Microsoft\\Windows\\DeliveryOptimization\\Cache"),
                    Description = "用于局域网或后台 P2P 分发系统更新与商店应用的缓存数据",
                    Impact = "安全可删：清理不影响系统与商店更新功能。",
                    Risk = JunkRiskLevel.Safe,
                    Checked = true,
                    Admin = true,
                    MinBytes = 1024 * 64
                });
                targets.Add(new CacheTargetDef
                {
                    Name = "系统蓝屏与核心转储 (Minidump)",
                    Path = Path.Combine(winDir, "Minidump"),
                    Description = "历史蓝屏故障生成的内存转储快照文件",
                    Impact = "安全可删：仅用于历史故障排查，清除后不影响系统稳定与任何功能。",
                    Risk = JunkRiskLevel.Safe,
                    Checked = true,
                    Admin = true,
                    MinBytes = 1024
                });
                targets.Add(new CacheTargetDef
                {
                    Name = "内核异常实时报告 (LiveKernelReports)",
                    Path = Path.Combine(winDir, "LiveKernelReports"),
                    Description = "驱动或硬件偶发超时留下的内核转储报告",
                    Impact = "安全可删：删除历史转储可释放大体积空间。",
                    Risk = JunkRiskLevel.Safe,
                    Checked = true,
                    Admin = true,
                    MinBytes = 1024 * 64
                });
                targets.Add(new CacheTargetDef
                {
                    Name = "系统维护与组件存储日志 (CBS/DISM)",
                    Path = Path.Combine(winDir, "Logs\\CBS"),
                    Description = "系统更新与 SFC/DISM 修复产生的归档及诊断日志",
                    Impact = "安全可删：清理历史归档日志不影响系统维护。",
                    Risk = JunkRiskLevel.Safe,
                    Checked = true,
                    Admin = true,
                    MinBytes = 1024 * 256
                });
                targets.Add(new CacheTargetDef
                {
                    Name = "Windows 预读取缓存 (Prefetch)",
                    Path = Path.Combine(winDir, "Prefetch"),
                    Description = "记录常用软件启动特征以加速冷启动的预读取文件",
                    Impact = "建议核对：删除后前几次启动程序略慢，系统随后会自动重建。",
                    Risk = JunkRiskLevel.Review,
                    Checked = false,
                    Admin = true,
                    MinBytes = 1024 * 256
                });
            }

            targets.Add(new CacheTargetDef
            {
                Name = "Windows 错误报告归档 (WER Archive)",
                Path = Path.Combine(progData, "Microsoft\\Windows\\WER\\ReportArchive"),
                Description = "系统与软件崩溃后收集并保留的错误报告归档",
                Impact = "安全可删：删除历史崩溃报告不会影响任何软件运行。",
                Risk = JunkRiskLevel.Safe,
                Checked = true,
                Admin = true,
                MinBytes = 4096
            });
            targets.Add(new CacheTargetDef
            {
                Name = "Windows 错误报告队列 (WER Queue)",
                Path = Path.Combine(progData, "Microsoft\\Windows\\WER\\ReportQueue"),
                Description = "待上传或未发送的 Windows 错误报告临时队列",
                Impact = "安全可删：可直接清理释放空间。",
                Risk = JunkRiskLevel.Safe,
                Checked = true,
                Admin = true,
                MinBytes = 4096
            });
            targets.Add(new CacheTargetDef
            {
                Name = "应用程序崩溃转储 (CrashDumps)",
                Path = Path.Combine(localApp, "CrashDumps"),
                Description = "本地程序闪退时生成的用户态 .dmp 故障转储文件",
                Impact = "安全可删：普通用户无需保留历史崩溃转储。",
                Risk = JunkRiskLevel.Safe,
                Checked = true,
                Admin = false,
                MinBytes = 4096
            });

            string[] gpuCaches = new string[]
            {
                Path.Combine(localApp, "D3DSCache") + "|DirectX 着色器缓存 (D3DSCache)",
                Path.Combine(localApp, "NVIDIA\\DXCache") + "|NVIDIA DirectX 着色器缓存",
                Path.Combine(localApp, "NVIDIA\\GLCache") + "|NVIDIA OpenGL 着色器缓存",
                Path.Combine(localApp, "AMD\\DxCache") + "|AMD DirectX 着色器缓存",
                Path.Combine(localApp, "AMD\\GLCache") + "|AMD OpenGL 着色器缓存",
                Path.Combine(localApp, "Intel\\ShaderCache") + "|Intel 核显着色器缓存"
            };
            foreach (string gc in gpuCaches)
            {
                string[] parts = gc.Split('|');
                targets.Add(new CacheTargetDef
                {
                    Name = parts[1],
                    Path = parts[0],
                    Description = "游戏与图形程序编译产生的 GPU 着色器缓存文件",
                    Impact = "安全可删：清除过期缓存可释放数百 MB 空间，游戏下次启动时自动按需重建。",
                    Risk = JunkRiskLevel.Safe,
                    Checked = true,
                    Admin = false,
                    MinBytes = 1024 * 128
                });
            }

            // Old Windows Upgrade Backup Folders (Caution)
            string[] oldWinDirs = new string[]
            {
                Path.Combine(sysDrive + "\\", "Windows.old") + "|旧版本 Windows 系统备份 (Windows.old)|包含系统升级前的旧版系统备份，删除后无法回退上一版本 Windows，但可释放大量空间。",
                Path.Combine(sysDrive + "\\", "$Windows.~BT") + "|Windows 升级安装临时目录 ($Windows.~BT)|系统大版本更新或安装器留下的临时映像目录，若当前更新已完成可核对删除。",
                Path.Combine(sysDrive + "\\", "$Windows.~WS") + "|Windows 介质安装缓存 ($Windows.~WS)|系统升级助手创建的临时工作目录，不再继续升级时可安全删除。"
            };
            foreach (string od in oldWinDirs)
            {
                string[] parts = od.Split('|');
                targets.Add(new CacheTargetDef
                {
                    Name = parts[1],
                    Path = parts[0],
                    Description = parts[2],
                    Impact = "谨慎处理：请确认系统运行正常且无需回退版本后再勾选删除。",
                    Risk = JunkRiskLevel.Caution,
                    Checked = false,
                    Admin = true,
                    MinBytes = 1024
                });
            }

            ParallelOptions opts = CreateBoundedIoOptions();
            Parallel.ForEach(targets, opts, delegate(CacheTargetDef def)
            {
                string norm = PathHelper.NormalizePath(def.Path);
                if (string.IsNullOrEmpty(norm) || !Directory.Exists(norm))
                    return;

                int files, dirs;
                long bytes;
                DateTime latest;
                PathHelper.CalculateDirectoryStatsRaw(norm, 35000, out files, out dirs, out bytes, out latest);
                if (bytes < def.MinBytes && files == 0)
                    return;
                if (bytes < def.MinBytes)
                    return;

                JunkItem item = new JunkItem();
                item.Name = def.Name;
                item.Path = norm;
                item.IsDirectory = true;
                item.Category = JunkCategory.WindowsCache;
                item.Risk = def.Risk;
                item.SizeBytes = bytes;
                item.FileCount = files;
                item.LastModified = latest > DateTime.MinValue ? latest.ToLocalTime().ToString("yyyy-MM-dd") : "-";
                item.Description = def.Description;
                item.CleanImpact = def.Impact;
                item.Checked = def.Checked;
                item.RequiresAdmin = def.Admin;
                bag.Add(item);
            });

            // Windows Explorer Thumbnail & Icon Cache DBs (wildcard inside Explorer folder)
            try
            {
                string expDir = Path.Combine(localApp, "Microsoft\\Windows\\Explorer");
                if (Directory.Exists(expDir))
                {
                    long thumbBytes = 0;
                    int thumbFiles = 0;
                    DateTime latest = DateTime.MinValue;
                    string[] patterns = new string[] { "thumbcache_*.db", "iconcache_*.db" };
                    foreach (string pat in patterns)
                    {
                        foreach (string f in Directory.GetFiles(expDir, pat))
                        {
                            try
                            {
                                FileInfo fi = new FileInfo(f);
                                thumbBytes += fi.Length;
                                thumbFiles++;
                                if (fi.LastWriteTime > latest) latest = fi.LastWriteTime;
                            }
                            catch { }
                        }
                    }
                    if (thumbFiles > 0 && thumbBytes >= 128 * 1024)
                    {
                        JunkItem ti = new JunkItem();
                        ti.Name = "资源管理器缩略图与图标缓存";
                        ti.Path = PathHelper.NormalizePath(expDir);
                        ti.IsDirectory = false;
                        ti.WildcardMatch = true;
                        ti.FilePattern = "thumbcache_*.db;iconcache_*.db";
                        ti.Category = JunkCategory.WindowsCache;
                        ti.Risk = JunkRiskLevel.Safe;
                        ti.SizeBytes = thumbBytes;
                        ti.FileCount = thumbFiles;
                        ti.LastModified = latest > DateTime.MinValue ? latest.ToString("yyyy-MM-dd") : "-";
                        ti.Description = "图片、视频预览缩略图与桌面图标数据库缓存（仅清理缓存库文件）";
                        ti.CleanImpact = "安全可删：清理占用锁定的系统索引文件会自动跳过，资源管理器随后自动按需重建。";
                        ti.Checked = true;
                        bag.Add(ti);
                    }
                }
            }
            catch { }

            // C:\Windows\MEMORY.DMP
            try
            {
                if (!string.IsNullOrEmpty(winDir))
                {
                    string memDmp = Path.Combine(winDir, "MEMORY.DMP");
                    if (File.Exists(memDmp))
                    {
                        FileInfo fi = new FileInfo(memDmp);
                        if (fi.Length > 0)
                        {
                            JunkItem mi = new JunkItem();
                            mi.Name = "完整系统内存转储 (MEMORY.DMP)";
                            mi.Path = memDmp;
                            mi.IsDirectory = false;
                            mi.Category = JunkCategory.WindowsCache;
                            mi.Risk = JunkRiskLevel.Review;
                            mi.SizeBytes = fi.Length;
                            mi.FileCount = 1;
                            mi.LastModified = fi.LastWriteTime.ToString("yyyy-MM-dd");
                            mi.Description = "系统严重崩溃时保存的完整内存镜像文件，通常占用数百 MB 至数 GB";
                            mi.CleanImpact = "建议核对：若不再需要分析蓝屏原因，可安全勾选删除以释放大空间。";
                            mi.Checked = false;
                            mi.RequiresAdmin = true;
                            bag.Add(mi);
                        }
                    }
                }
            }
            catch { }

            // Windows Recycle Bin Query
            long rbBytes, rbCount;
            if (NativeMethods.TryQueryRecycleBin(out rbBytes, out rbCount) && (rbCount > 0 || rbBytes > 0))
            {
                JunkItem rb = new JunkItem();
                rb.Name = string.Format("Windows 系统回收站 ({0} 项待清空)", rbCount);
                rb.Path = "::RECYCLE_BIN::";
                rb.IsRecycleBin = true;
                rb.IsDirectory = false;
                rb.Category = JunkCategory.WindowsCache;
                rb.Risk = JunkRiskLevel.Review;
                rb.SizeBytes = rbBytes;
                rb.FileCount = (int)Math.Min(int.MaxValue, rbCount);
                rb.LastModified = DateTime.Now.ToString("yyyy-MM-dd");
                rb.Description = string.Format("系统各磁盘回收站中保留的已删除文件，共计 {0} 项", rbCount);
                rb.CleanImpact = "注意：勾选清理后将直接永久清空系统回收站，操作不可撤回，请先确认无需还原。";
                rb.Checked = false;
                bag.Add(rb);
            }

            return new List<JunkItem>(bag);
        }

        private static List<JunkItem> ScanAppAndBrowserCaches()
        {
            ConcurrentBag<JunkItem> bag = new ConcurrentBag<JunkItem>();
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string roamingApp = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

            List<CacheTargetDef> targets = new List<CacheTargetDef>();

            // Chromium-based browsers (never touch Bookmarks/Cookies/Login Data/History!)
            string[] browserRoots = new string[]
            {
                Path.Combine(localApp, "Microsoft\\Edge\\User Data") + "|Microsoft Edge 浏览器",
                Path.Combine(localApp, "Google\\Chrome\\User Data") + "|Google Chrome 浏览器",
                Path.Combine(localApp, "BraveSoftware\\Brave-Browser\\User Data") + "|Brave 浏览器",
                Path.Combine(localApp, "Vivaldi\\User Data") + "|Vivaldi 浏览器",
                Path.Combine(roamingApp, "Opera Software\\Opera Stable") + "|Opera 浏览器"
            };
            string[] chromiumSubCaches = new string[]
            {
                "Cache", "Code Cache", "GPUCache", "DawnCache", "Service Worker\\CacheStorage"
            };
            foreach (string br in browserRoots)
            {
                string[] parts = br.Split('|');
                string root = parts[0];
                string label = parts[1];
                if (!Directory.Exists(root)) continue;

                List<string> profiles = new List<string>();
                if (Directory.Exists(Path.Combine(root, "Default")))
                    profiles.Add(Path.Combine(root, "Default"));
                if (Directory.Exists(Path.Combine(root, "Cache")))
                    profiles.Add(root);
                try
                {
                    foreach (string sub in Directory.GetDirectories(root, "Profile *"))
                        profiles.Add(sub);
                }
                catch { }

                foreach (string prof in profiles)
                {
                    string profName = Path.GetFileName(prof);
                    foreach (string sc in chromiumSubCaches)
                    {
                        string p = Path.Combine(prof, sc);
                        if (Directory.Exists(p))
                        {
                            targets.Add(new CacheTargetDef
                            {
                                Name = string.Format("{0} ({1} · {2})", label, profName, sc),
                                Path = p,
                                Description = "浏览器网页静态资源、脚本编译与 GPU 图形缓存",
                                Impact = "安全可删：仅清理网页缓存，绝不删除书签、扩展程序、历史记录或已保存密码。",
                                Risk = JunkRiskLevel.Safe,
                                Checked = true,
                                MinBytes = 128 * 1024
                            });
                        }
                    }
                }
            }

            // Firefox cache2
            try
            {
                string ffRoot = Path.Combine(localApp, "Mozilla\\Firefox\\Profiles");
                if (Directory.Exists(ffRoot))
                {
                    foreach (string prof in Directory.GetDirectories(ffRoot))
                    {
                        string c2 = Path.Combine(prof, "cache2");
                        if (Directory.Exists(c2))
                        {
                            targets.Add(new CacheTargetDef
                            {
                                Name = "Mozilla Firefox 磁盘缓存 (" + Path.GetFileName(prof) + ")",
                                Path = c2,
                                Description = "Firefox 网页离线缓存数据",
                                Impact = "安全可删：绝不影响书签、密码或个人配置文件。",
                                Risk = JunkRiskLevel.Safe,
                                Checked = true,
                                MinBytes = 128 * 1024
                            });
                        }
                    }
                }
            }
            catch { }

            // Developer & Package Manager pure caches
            string[] devCaches = new string[]
            {
                Path.Combine(localApp, "pip\\cache") + "|Python pip 下载缓存|Safe|True|pip 安装包本地 HTTP 缓存，删后不影响已安装的 Python 包。",
                Path.Combine(localApp, "npm-cache") + "|Node.js npm 本地缓存 (Local)|Safe|True|npm 包下载 tar 缓存，不影响项目 node_modules。",
                Path.Combine(roamingApp, "npm-cache") + "|Node.js npm 本地缓存 (Roaming)|Safe|True|npm 历史下载缓存，可随时安全清理。",
                Path.Combine(localApp, "NuGet\\v3-cache") + "|NuGet v3 索引与包缓存|Safe|True|Visual Studio / .NET 包索引及下载缓存，按需自动重建。",
                Path.Combine(localApp, "Yarn\\Cache") + "|Yarn 包管理全局缓存|Safe|True|Yarn 离线包缓存。",
                Path.Combine(userProfile, ".gradle\\caches") + "|Gradle 构建依赖缓存|Review|False|Java / Android 编译下载的依赖缓存；清理后下次构建需重新下载依赖。"
            };
            foreach (string dc in devCaches)
            {
                string[] parts = dc.Split('|');
                if (Directory.Exists(parts[0]))
                {
                    targets.Add(new CacheTargetDef
                    {
                        Name = parts[1],
                        Path = parts[0],
                        Description = parts[4],
                        Impact = parts[2] == "Safe" ? "安全可删：仅缓存数据包，不影响已安装环境。" : "建议核对：删除后下次编译工程会重新拉取依赖。",
                        Risk = parts[2] == "Safe" ? JunkRiskLevel.Safe : JunkRiskLevel.Review,
                        Checked = parts[3] == "True",
                        MinBytes = 256 * 1024
                    });
                }
            }

            // Store / UWP App TempState
            try
            {
                string pkgRoot = Path.Combine(localApp, "Packages");
                if (Directory.Exists(pkgRoot))
                {
                    foreach (string pkg in Directory.GetDirectories(pkgRoot))
                    {
                        string tempState = Path.Combine(pkg, "TempState");
                        if (Directory.Exists(tempState))
                        {
                            string appTag = Path.GetFileName(pkg);
                            int us = appTag.IndexOf('_');
                            if (us > 0) appTag = appTag.Substring(0, us);
                            targets.Add(new CacheTargetDef
                            {
                                Name = "商店应用临时状态 (" + appTag + ")",
                                Path = tempState,
                                Description = "Windows Store / UWP 应用生成的 TempState 临时缓存数据",
                                Impact = "安全可删：属于系统标准可回收应用临时目录，不存放个人核心数据。",
                                Risk = JunkRiskLevel.Safe,
                                Checked = true,
                                MinBytes = 256 * 1024
                            });
                        }
                    }
                }
            }
            catch { }

            // Messaging & Popular Desktop Software Caches (WeChat, QQ, Steam, NetEase, WPS, Netdisk, DingTalk, Feishu)
            AddSocialAndDesktopAppCaches(targets, localApp, roamingApp, userProfile);

            // Generic Desktop / Electron App strict Cache-only folders in AppData\Roaming & Local
            string[] appDataParents = new string[] { roamingApp, localApp };
            HashSet<string> existingTargetSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (CacheTargetDef t in targets)
            {
                if (!string.IsNullOrEmpty(t.Path))
                    existingTargetSet.Add(PathHelper.NormalizePath(t.Path));
                if (t.ExtraPaths != null)
                {
                    foreach (string ep in t.ExtraPaths)
                        existingTargetSet.Add(PathHelper.NormalizePath(ep));
                }
            }

            HashSet<string> safeCacheNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string sn in SafeAppCacheSubdirs)
            {
                if (sn.IndexOf('\\') < 0)
                    safeCacheNames.Add(sn);
            }

            foreach (string parent in appDataParents)
            {
                if (string.IsNullOrEmpty(parent) || !Directory.Exists(parent)) continue;
                try
                {
                    foreach (string appDir in Directory.GetDirectories(parent))
                    {
                        string appFolder = Path.GetFileName(appDir);
                        if (ProtectedAppFolders.Contains(appFolder) ||
                            string.Equals(appFolder, "QQ", StringComparison.OrdinalIgnoreCase))
                            continue;

                        // Enumerate immediate subdirs once per appDir instead of 16 individual Directory.Exists probes
                        string[] subDirs;
                        try { subDirs = Directory.GetDirectories(appDir); }
                        catch { continue; }

                        foreach (string subPath in subDirs)
                        {
                            string subName = Path.GetFileName(subPath);
                            string cand = "";
                            string labelSub = subName;

                            if (safeCacheNames.Contains(subName))
                            {
                                cand = PathHelper.NormalizePath(subPath);
                            }
                            else if (string.Equals(subName, "Service Worker", StringComparison.OrdinalIgnoreCase))
                            {
                                string swCache = Path.Combine(subPath, "CacheStorage");
                                if (Directory.Exists(swCache))
                                {
                                    cand = PathHelper.NormalizePath(swCache);
                                    labelSub = "Service Worker\\CacheStorage";
                                }
                            }
                            else if (string.Equals(subName, "Crashpad", StringComparison.OrdinalIgnoreCase))
                            {
                                string crCache = Path.Combine(subPath, "reports");
                                if (Directory.Exists(crCache))
                                {
                                    cand = PathHelper.NormalizePath(crCache);
                                    labelSub = "Crashpad\\reports";
                                }
                            }

                            if (!string.IsNullOrEmpty(cand) &&
                                !IsCoveredByExistingTargets(cand, existingTargetSet) &&
                                existingTargetSet.Add(cand))
                            {
                                targets.Add(new CacheTargetDef
                                {
                                    Name = string.Format("{0} · {1}", appFolder, labelSub),
                                    Path = cand,
                                    Description = string.Format("桌面应用“{0}”的界面缓存、编译缓存或运行日志目录", appFolder),
                                    Impact = "清理后仅重新生成界面/资源缓存，绝不删除账号登录态或个人配置数据。",
                                    WorryFreeHint = "可以无虑直接删除：软件下次启动时会按需重建缓存。",
                                    Risk = JunkRiskLevel.Safe,
                                    Checked = true,
                                    MinBytes = 64 * 1024
                                });
                            }
                        }
                    }
                }
                catch { }
            }

            ParallelOptions opts = CreateBoundedIoOptions();
            Parallel.ForEach(targets, opts, delegate(CacheTargetDef def)
            {
                List<string> dirsToMeasure = new List<string>();
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                string mainNorm = PathHelper.NormalizePath(def.Path);
                if (!string.IsNullOrEmpty(mainNorm) && Directory.Exists(mainNorm) && seen.Add(mainNorm))
                    dirsToMeasure.Add(mainNorm);
                if (def.ExtraPaths != null)
                {
                    foreach (string ep in def.ExtraPaths)
                    {
                        string np = PathHelper.NormalizePath(ep);
                        if (!string.IsNullOrEmpty(np) && Directory.Exists(np) && seen.Add(np))
                            dirsToMeasure.Add(np);
                    }
                }
                if (dirsToMeasure.Count == 0)
                    return;

                int totalFiles = 0;
                long totalBytes = 0;
                DateTime latest = DateTime.MinValue;
                string primaryPath = dirsToMeasure[0];
                long largestBytes = -1;
                List<string> extraOut = new List<string>();

                foreach (string dp in dirsToMeasure)
                {
                    int files, subDirs;
                    long bytes;
                    DateTime dt;
                    PathHelper.CalculateDirectoryStatsRaw(dp, 20000, out files, out subDirs, out bytes, out dt);
                    totalFiles += files;
                    totalBytes += bytes;
                    if (dt > latest) latest = dt;
                    if (bytes > largestBytes)
                    {
                        largestBytes = bytes;
                        primaryPath = dp;
                    }
                }

                if (totalBytes < def.MinBytes)
                    return;

                foreach (string dp in dirsToMeasure)
                {
                    if (!string.Equals(dp, primaryPath, StringComparison.OrdinalIgnoreCase))
                        extraOut.Add(dp);
                }

                JunkItem item = new JunkItem();
                item.Name = def.Name;
                item.Path = primaryPath;
                item.AdditionalPaths = extraOut;
                item.IsDirectory = true;
                item.Category = JunkCategory.AppAndBrowserCache;
                item.Risk = def.Risk;
                item.SizeBytes = totalBytes;
                item.FileCount = totalFiles;
                item.LastModified = latest > DateTime.MinValue ? latest.ToLocalTime().ToString("yyyy-MM-dd") : "-";
                item.Description = def.Description;
                item.CleanImpact = def.Impact;
                item.WorryFreeHint = def.WorryFreeHint ?? "";
                item.Checked = def.Checked;
                bag.Add(item);
            });

            return new List<JunkItem>(bag);
        }

        private static bool IsCoveredByExistingTargets(string candPath, HashSet<string> existing)
        {
            foreach (string ex in existing)
            {
                if (string.Equals(candPath, ex, StringComparison.OrdinalIgnoreCase) ||
                    candPath.StartsWith(ex + "\\", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static void AddSocialAndDesktopAppCaches(List<CacheTargetDef> targets, string localApp, string roamingApp, string userProfile)
        {
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

            // --- 1. WeChat 3.x & Weixin 4.0 (xwechat) ---
            List<string> wxSafe = new List<string>();
            List<string> wxMedia = new List<string>();
            List<string> wxDocs = new List<string>();

            string xwechatRoam = Path.Combine(roamingApp, "Tencent\\xwechat");
            if (Directory.Exists(xwechatRoam))
            {
                AddIfDirExists(wxSafe, Path.Combine(xwechatRoam, "radium\\cache"));
                AddIfDirExists(wxSafe, Path.Combine(xwechatRoam, "radium\\WmpfCache"));
                AddIfDirExists(wxSafe, Path.Combine(xwechatRoam, "radium\\crashpad"));
                AddIfDirExists(wxSafe, Path.Combine(xwechatRoam, "crashinfo"));
                AddIfDirExists(wxSafe, Path.Combine(xwechatRoam, "log"));
                AddIfDirExists(wxSafe, Path.Combine(xwechatRoam, "update"));
            }

            List<string> wx3Roots, wx4Roots;
            DiscoverWeChatDataRoots(roamingApp, docs, out wx3Roots, out wx4Roots);

            foreach (string r4 in wx4Roots)
            {
                AddIfDirExists(wxSafe, Path.Combine(r4, "WMPF"));
                AddIfDirExists(wxSafe, Path.Combine(r4, "all_users\\head_imgs"));
                try
                {
                    foreach (string acc in Directory.GetDirectories(r4))
                    {
                        string an = Path.GetFileName(acc);
                        if (!an.StartsWith("wxid_", StringComparison.OrdinalIgnoreCase))
                            continue;
                        AddIfDirExists(wxSafe, Path.Combine(acc, "cache"));
                        AddIfDirExists(wxSafe, Path.Combine(acc, "temp"));
                        AddIfDirExists(wxSafe, Path.Combine(acc, "apm_record"));
                        AddIfDirExists(wxMedia, Path.Combine(acc, "msg\\video"));
                        AddIfDirExists(wxMedia, Path.Combine(acc, "msg\\attach"));
                        AddIfDirExists(wxDocs, Path.Combine(acc, "msg\\file"));
                    }
                }
                catch { }
            }

            foreach (string r3 in wx3Roots)
            {
                AddIfDirExists(wxSafe, Path.Combine(r3, "WMPF"));
                AddIfDirExists(wxSafe, Path.Combine(r3, "Applet"));
                try
                {
                    foreach (string acc in Directory.GetDirectories(r3))
                    {
                        string an = Path.GetFileName(acc);
                        if (string.Equals(an, "All Users", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(an, "WMPF", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(an, "Applet", StringComparison.OrdinalIgnoreCase))
                            continue;
                        string fsDir = Path.Combine(acc, "FileStorage");
                        if (!Directory.Exists(fsDir)) continue;
                        AddIfDirExists(wxSafe, Path.Combine(fsDir, "Cache"));
                        AddIfDirExists(wxSafe, Path.Combine(fsDir, "Temp"));
                        AddIfDirExists(wxSafe, Path.Combine(fsDir, "TempFromPhone"));
                        AddIfDirExists(wxSafe, Path.Combine(fsDir, "MPPageFastLoad"));
                        AddIfDirExists(wxSafe, Path.Combine(fsDir, "Sns"));
                        AddIfDirExists(wxMedia, Path.Combine(fsDir, "Image"));
                        AddIfDirExists(wxMedia, Path.Combine(fsDir, "Video"));
                        AddIfDirExists(wxMedia, Path.Combine(fsDir, "MsgAttach"));
                        AddIfDirExists(wxDocs, Path.Combine(fsDir, "File"));
                    }
                }
                catch { }
            }

            AddMultiCacheTarget(targets,
                "微信运行与小程序临时缓存 (WeChat)",
                wxSafe,
                "微信图文预览缓存、小程序缓存、朋友圈缓存及崩溃日志（已精准避开聊天数据库 db_storage/Msg）",
                "仅清理临时缓存与日志，聊天记录、联系人、登录状态与已接收文档均完整保留。",
                "可以无虑直接删除：绝不会丢失重要聊天信息或工作文件。",
                JunkRiskLevel.Safe, true, 16 * 1024);

            AddMultiCacheTarget(targets,
                "微信聊天缓存图片与视频 (请核对)",
                wxMedia,
                "微信聊天过程中自动缓存的聊天图片与短视频媒体文件",
                "清理可释放大量空间，但删除后部分未单独保存的历史图片与视频将显示“已清理/过期”。",
                "建议核对后再删：默认未勾选，确认无需回看旧图视频时可勾选清理。",
                JunkRiskLevel.Review, false, 256 * 1024);

            AddMultiCacheTarget(targets,
                "微信聊天接收的文件文档 (谨慎)",
                wxDocs,
                "微信聊天中接收或发送并保存在本地的文档、表格与压缩包文件",
                "删除将永久清除微信接收过的原始文件附件，操作后无法在聊天窗口重新打开！",
                "请谨慎评估：默认不勾选，确需释放空间请先点击“打开目录”备份重要文档。",
                JunkRiskLevel.Caution, false, 256 * 1024);

            // --- 2. QQ NT 9.x / Classic QQ / TIM ---
            List<string> qqSafe = new List<string>();
            List<string> qqMedia = new List<string>();
            List<string> qqDocs = new List<string>();

            string qqRoam = Path.Combine(roamingApp, "QQ");
            if (Directory.Exists(qqRoam))
            {
                AddIfDirExists(qqSafe, Path.Combine(qqRoam, "Cache"));
                AddIfDirExists(qqSafe, Path.Combine(qqRoam, "Code Cache"));
                AddIfDirExists(qqSafe, Path.Combine(qqRoam, "Crashpad"));
                AddIfDirExists(qqSafe, Path.Combine(qqRoam, "log"));
                AddIfDirExists(qqSafe, Path.Combine(qqRoam, "qqex\\logs-cache"));
                AddIfDirExists(qqSafe, Path.Combine(qqRoam, "Shared Dictionary\\cache"));
                string partRoot = Path.Combine(qqRoam, "Partitions");
                if (Directory.Exists(partRoot))
                {
                    try
                    {
                        foreach (string partDir in Directory.GetDirectories(partRoot))
                        {
                            AddIfDirExists(qqSafe, Path.Combine(partDir, "Cache"));
                            AddIfDirExists(qqSafe, Path.Combine(partDir, "Code Cache"));
                            AddIfDirExists(qqSafe, Path.Combine(partDir, "GPUCache"));
                            AddIfDirExists(qqSafe, Path.Combine(partDir, "DawnGraphiteCache"));
                            AddIfDirExists(qqSafe, Path.Combine(partDir, "DawnWebGPUCache"));
                            AddIfDirExists(qqSafe, Path.Combine(partDir, "Shared Dictionary\\cache"));
                        }
                    }
                    catch { }
                }
            }
            AddIfDirExists(qqSafe, Path.Combine(localApp, "Tencent\\MiniBrowser"));
            AddIfDirExists(qqSafe, Path.Combine(localApp, "Tencent\\QQGuild\\Logs"));

            List<string> qqDataRoots = DiscoverQqDataRoots(docs);
            foreach (string qr in qqDataRoots)
            {
                AddIfDirExists(qqSafe, Path.Combine(qr, "MobileFile\\thumb"));
                AddIfDirExists(qqMedia, Path.Combine(qr, "MobileFile\\Image"));
                AddIfDirExists(qqMedia, Path.Combine(qr, "MobileFile\\mpFile"));
                AddIfDirExists(qqSafe, Path.Combine(qr, "nt_qq\\nt_temp"));
                try
                {
                    foreach (string sub in Directory.GetDirectories(qr))
                    {
                        string sn = Path.GetFileName(sub);
                        bool isDigits = sn.Length >= 5 && sn.Length <= 12;
                        if (isDigits)
                        {
                            for (int k = 0; k < sn.Length; k++)
                            {
                                if (!char.IsDigit(sn[k])) { isDigits = false; break; }
                            }
                        }
                        if (!isDigits) continue;
                        AddIfDirExists(qqSafe, Path.Combine(sub, "Temp"));
                        AddIfDirExists(qqSafe, Path.Combine(sub, "AppWebCache"));
                        AddIfDirExists(qqSafe, Path.Combine(sub, "ptlogin"));
                        AddIfDirExists(qqSafe, Path.Combine(sub, "logs"));
                        AddIfDirExists(qqSafe, Path.Combine(sub, "Image\\Thumb"));
                        AddIfDirExists(qqSafe, Path.Combine(sub, "nt_temp"));
                        AddIfDirExists(qqMedia, Path.Combine(sub, "Image\\Group2"));
                        AddIfDirExists(qqMedia, Path.Combine(sub, "Video"));
                        AddIfDirExists(qqDocs, Path.Combine(sub, "FileRecv"));
                    }
                }
                catch { }
            }

            AddMultiCacheTarget(targets,
                "QQ 运行、内置浏览器与频道缓存",
                qqSafe,
                "QQ NT 浏览器分区缓存、界面脚本缓存、表情缩略图及日志文件（绝不涉及好友及聊天库）",
                "安全清理 QQ 运行缓存与缩略图，好友列表、登录信息和全部聊天记录均不受任何影响。",
                "可以无虑直接删除：QQ 下次打开网页/频道时自动按需重构缓存。",
                JunkRiskLevel.Safe, true, 16 * 1024);

            AddMultiCacheTarget(targets,
                "QQ 聊天接收图片/媒体缓存 (请核对)",
                qqMedia,
                "QQ 群聊图片缓存、短视频及手机互传图片目录",
                "删除后部分未另存的 QQ 历史群聊图片和接收照片无法在聊天窗口继续直接预览。",
                "建议核对后再删：默认未勾选，确认不需要留存历史群图片可勾选清理。",
                JunkRiskLevel.Review, false, 256 * 1024);

            AddMultiCacheTarget(targets,
                "QQ FileRecv 接收文件目录 (谨慎)",
                qqDocs,
                "QQ 聊天中“接收的文件”默认存储目录（含文档、音频与安装包）",
                "删除将清理他人通过 QQ 发给您的本地文件（如需保留可在“白名单与设置”中添加排除目录）。",
                "请谨慎评估：删前建议先打开目录确认里面没有重要工作/个人文件。",
                JunkRiskLevel.Caution, false, 256 * 1024);

            // --- 3. Tencent QQLive / TenioDL / WeGame Caches ---
            List<string> tencentAux = new List<string>();
            AddIfDirExists(tencentAux, Path.Combine(roamingApp, "Tencent\\TenioDL"));
            AddIfDirExists(tencentAux, Path.Combine(roamingApp, "Tencent\\DeskUpdate"));
            AddIfDirExists(tencentAux, Path.Combine(roamingApp, "Tencent\\QQLive\\Cache"));
            AddIfDirExists(tencentAux, Path.Combine(roamingApp, "Tencent\\QQLive\\logs"));
            AddIfDirExists(tencentAux, Path.Combine(roamingApp, "Tencent\\WeGame\\log"));
            AddIfDirExists(tencentAux, Path.Combine(roamingApp, "Tencent\\WeGame\\Cache"));
            AddIfDirExists(tencentAux, Path.Combine(roamingApp, "Tencent\\WeGameLauncher\\Logs"));
            AddMultiCacheTarget(targets,
                "腾讯系下载器与游戏助手缓存 (TenioDL / QQLive / WeGame)",
                tencentAux,
                "腾讯软件内置升级下载器、腾讯视频及 WeGame 运行日志与网页缓存",
                "清理更新器临时碎片与日志文件，不影响游戏本体与登录账号。",
                "可以无虑直接删除：属于后台更新与日志缓存。",
                JunkRiskLevel.Safe, true, 16 * 1024);

            // --- 4. Steam Client Web & Shader Caches ---
            List<string> steamCaches = new List<string>();
            string steamHtml = Path.Combine(localApp, "Steam\\htmlcache");
            if (Directory.Exists(steamHtml))
            {
                AddIfDirExists(steamCaches, Path.Combine(steamHtml, "Default\\Cache"));
                AddIfDirExists(steamCaches, Path.Combine(steamHtml, "Default\\Code Cache"));
                AddIfDirExists(steamCaches, Path.Combine(steamHtml, "ShaderCache"));
                AddIfDirExists(steamCaches, Path.Combine(steamHtml, "GrShaderCache"));
                AddIfDirExists(steamCaches, Path.Combine(steamHtml, "GraphiteDawnCache"));
            }
            string steamInstall = ReadRegString(Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath");
            if (!string.IsNullOrEmpty(steamInstall))
            {
                steamInstall = steamInstall.Replace('/', '\\');
                AddIfDirExists(steamCaches, Path.Combine(steamInstall, "appcache\\httpcache"));
                AddIfDirExists(steamCaches, Path.Combine(steamInstall, "logs"));
                AddIfDirExists(steamCaches, Path.Combine(steamInstall, "dumps"));
            }
            AddMultiCacheTarget(targets,
                "Steam 客户端网页与图形着色器缓存",
                steamCaches,
                "Steam 商店浏览缓存、CEF 着色器缓存及运行日志/崩溃报告（不碰游戏本体和本地存档）",
                "仅清理商店网页和报错日志缓存，已安装游戏和 Steam 存档完好无损。",
                "可以无虑直接删除：重新打开 Steam 商店页面时自动恢复。",
                JunkRiskLevel.Safe, true, 32 * 1024);

            // --- 5. NetEase CloudMusic / UU / DingTalk / Feishu / Baidu / Quark / WPS ---
            List<string> uuCaches = new List<string>();
            AddIfDirExists(uuCaches, Path.Combine(roamingApp, "Netease\\UU\\webview2cache"));
            AddIfDirExists(uuCaches, Path.Combine(roamingApp, "Netease\\UU\\sentry"));
            AddIfDirExists(uuCaches, Path.Combine(roamingApp, "Netease\\UU\\cloud_syn_sentry"));
            AddIfDirExists(uuCaches, Path.Combine(roamingApp, "Netease\\UU\\update"));
            AddIfDirExists(uuCaches, Path.Combine(roamingApp, "Netease\\UU\\ad_res"));
            AddMultiCacheTarget(targets,
                "网易 UU 加速器网页与广告缓存",
                uuCaches,
                "网易 UU 加速器内置 WebView 缓存、广告资源、更新包及崩溃日志",
                "不影响加速节点配置与会员状态，清理后可释放无效资源占用。",
                "可以无虑直接删除：均为可再生界面资源与日志。",
                JunkRiskLevel.Safe, true, 16 * 1024);

            List<string> wpsCaches = new List<string>();
            AddIfDirExists(wpsCaches, Path.Combine(roamingApp, "kingsoft\\office6\\log"));
            AddIfDirExists(wpsCaches, Path.Combine(localApp, "Kingsoft\\WPS Cloud Files\\userdata\\qing\\filecache"));
            AddIfDirExists(wpsCaches, Path.Combine(roamingApp, "kingsoft\\wps\\addons\\pool\\win-i386\\temp"));
            AddMultiCacheTarget(targets,
                "WPS Office 运行日志与云文档临时缓存",
                wpsCaches,
                "WPS 客户端日常调试日志及云文档协同浏览时产生的临时本地缓存",
                "仅清理日志和云端副本缓存，本地保存的 Word/Excel/PPT 文档完全保留。",
                "可以无虑直接删除：重要文档仍在您的原目录和 WPS 云空间中。",
                JunkRiskLevel.Safe, true, 16 * 1024);

            List<string> diskCaches = new List<string>();
            AddIfDirExists(diskCaches, Path.Combine(roamingApp, "BaiduYunGuanjia\\logs"));
            AddIfDirExists(diskCaches, Path.Combine(roamingApp, "BaiduYunGuanjia\\Cache"));
            AddIfDirExists(diskCaches, Path.Combine(roamingApp, "baidu\\BaiduNetdisk\\Cache"));
            AddIfDirExists(diskCaches, Path.Combine(roamingApp, "quark-cloud-drive\\Cache"));
            AddIfDirExists(diskCaches, Path.Combine(roamingApp, "quark-cloud-drive\\Code Cache"));
            AddIfDirExists(diskCaches, Path.Combine(roamingApp, "quark-cloud-drive\\logs"));
            AddMultiCacheTarget(targets,
                "百度网盘 / 夸克网盘客户端日志与界面缓存",
                diskCaches,
                "网盘桌面客户端产生的网页列表缓存及运行日志文件（绝不删除已下载网盘文件）",
                "不影响网盘云端数据、传输记录或本地已下载资源。",
                "可以无虑直接删除：均为轻量运行缓存与日志。",
                JunkRiskLevel.Safe, true, 16 * 1024);

            List<string> workImCaches = new List<string>();
            AddIfDirExists(workImCaches, Path.Combine(roamingApp, "Tencent\\WXWork\\Cache"));
            AddIfDirExists(workImCaches, Path.Combine(roamingApp, "Tencent\\WXWork\\log"));
            AddIfDirExists(workImCaches, Path.Combine(roamingApp, "Feishu\\Cache"));
            AddIfDirExists(workImCaches, Path.Combine(roamingApp, "Feishu\\Code Cache"));
            AddIfDirExists(workImCaches, Path.Combine(roamingApp, "Feishu\\GPUCache"));
            AddIfDirExists(workImCaches, Path.Combine(roamingApp, "Feishu\\logs"));
            AddIfDirExists(workImCaches, Path.Combine(localApp, "DingTalk\\Cache"));
            AddIfDirExists(workImCaches, Path.Combine(roamingApp, "DingTalk\\logs"));
            AddMultiCacheTarget(targets,
                "钉钉 / 飞书 / 企业微信办公软件缓存与日志",
                workImCaches,
                "企业即时通讯工具的界面渲染缓存及历史运行日志（不涉及聊天消息和审批记录）",
                "仅清除界面渲染缓存，工作消息和本地已接收工作文件不受影响。",
                "可以无虑直接删除：重新打开界面自动再生。",
                JunkRiskLevel.Safe, true, 16 * 1024);
        }

        private static void AddMultiCacheTarget(
            List<CacheTargetDef> targets,
            string name,
            List<string> paths,
            string desc,
            string impact,
            string worryHint,
            JunkRiskLevel risk,
            bool isChecked,
            long minBytes)
        {
            if (paths == null || paths.Count == 0)
                return;
            targets.Add(new CacheTargetDef
            {
                Name = name,
                Path = paths[0],
                ExtraPaths = paths.Count > 1 ? paths.GetRange(1, paths.Count - 1) : null,
                Description = desc,
                Impact = impact,
                WorryFreeHint = worryHint,
                Risk = risk,
                Checked = isChecked,
                MinBytes = minBytes
            });
        }

        private static void DiscoverWeChatDataRoots(string roamingApp, string docs, out List<string> wx3Roots, out List<string> wx4Roots)
        {
            wx3Roots = new List<string>();
            wx4Roots = new List<string>();
            List<string> bases = new List<string>();

            AddIfDirExists(bases, docs);
            string wx3Reg = ReadRegString(Registry.CurrentUser, @"Software\Tencent\WeChat", "FileSavePath");
            if (!string.IsNullOrEmpty(wx3Reg) && !string.Equals(wx3Reg, "MyDocument:", StringComparison.OrdinalIgnoreCase))
                AddIfDirExists(bases, wx3Reg);

            string wx4OldReg = ReadRegString(Registry.CurrentUser, @"Software\Tencent\Weixin", "OldFileSavePath");
            if (!string.IsNullOrEmpty(wx4OldReg))
                AddIfDirExists(bases, wx4OldReg);

            string wx4IniDir = Path.Combine(roamingApp, "Tencent\\xwechat\\config");
            if (Directory.Exists(wx4IniDir))
            {
                try
                {
                    foreach (string ini in Directory.GetFiles(wx4IniDir, "*.ini"))
                    {
                        string content = File.ReadAllText(ini).Trim();
                        if (!string.IsNullOrEmpty(content))
                            AddIfDirExists(bases, content);
                    }
                }
                catch { }
            }

            foreach (string b in bases)
            {
                AddIfDirExists(wx3Roots, Path.Combine(b, "WeChat Files"));
                AddIfDirExists(wx4Roots, Path.Combine(b, "xwechat_files"));
                if (Path.GetFileName(b).Equals("WeChat Files", StringComparison.OrdinalIgnoreCase))
                    AddIfDirExists(wx3Roots, b);
                if (Path.GetFileName(b).Equals("xwechat_files", StringComparison.OrdinalIgnoreCase))
                    AddIfDirExists(wx4Roots, b);
            }
        }

        private static List<string> DiscoverQqDataRoots(string docs)
        {
            List<string> roots = new List<string>();
            AddIfDirExists(roots, Path.Combine(docs, "Tencent Files"));

            try
            {
                foreach (DriveInfo di in DriveInfo.GetDrives())
                {
                    if (di.DriveType != DriveType.Fixed || !di.IsReady)
                        continue;
                    foreach (string sub in Directory.GetDirectories(di.RootDirectory.FullName))
                    {
                        string sn = Path.GetFileName(sub);
                        if (sn.Equals("Tencent Files", StringComparison.OrdinalIgnoreCase) ||
                            sn.Equals("qq缓存", StringComparison.OrdinalIgnoreCase) ||
                            sn.Equals("QQCache", StringComparison.OrdinalIgnoreCase))
                        {
                            AddIfDirExists(roots, sub);
                        }
                    }
                }
            }
            catch { }

            return roots;
        }

        private static string ReadRegString(RegistryKey root, string subKey, string valueName)
        {
            try
            {
                using (RegistryKey k = root.OpenSubKey(subKey, false))
                {
                    if (k != null)
                    {
                        object v = k.GetValue(valueName);
                        return v != null ? v.ToString().Trim() : "";
                    }
                }
            }
            catch { }
            return "";
        }

        private static List<JunkItem> ScanUselessAndOrphanFolders(
            ScanConfig config,
            List<string> installedRoots,
            HashSet<string> installedTokens)
        {
            ConcurrentBag<JunkItem> bag = new ConcurrentBag<JunkItem>();
            if (installedRoots == null) installedRoots = new List<string>();
            if (installedTokens == null) installedTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Track folder paths already covered by dedicated cache entries so we don't duplicate
            HashSet<string> seenCand = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // 1. Inspect Software Install Roots (Depth 1 & Vendor Depth 2) for Empty / Orphaned directories
            List<string> appContainerRoots = new List<string>();
            AddIfDirExists(appContainerRoots, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
            AddIfDirExists(appContainerRoots, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
            AddIfDirExists(appContainerRoots, Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData));
            AddIfDirExists(appContainerRoots, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"));
            if (config.CustomFolders != null)
            {
                foreach (string cf in config.CustomFolders)
                    AddIfDirExists(appContainerRoots, cf);
            }

            List<string> depth1Candidates = new List<string>();
            List<string> vendorProbeDirs = new List<string>();
            foreach (string root in appContainerRoots)
            {
                try
                {
                    foreach (string sub in Directory.GetDirectories(root))
                    {
                        string norm = PathHelper.NormalizePath(sub);
                        string folderName = Path.GetFileName(norm);
                        if (string.IsNullOrEmpty(folderName))
                            continue;
                        if (folderName.StartsWith(".", StringComparison.Ordinal) || folderName.StartsWith("$", StringComparison.Ordinal))
                            continue;

                        if (ProtectedAppFolders.Contains(folderName))
                        {
                            // Do not probe Windows/Intel/NVIDIA/MS OS vendor internals deeply,
                            // except user-facing vendor containers inside ProgramData/Program Files if needed
                            continue;
                        }

                        if (seenCand.Add(norm))
                            depth1Candidates.Add(norm);
                    }
                }
                catch { }
            }

            DateTime emptyGraceCutoffUtc = DateTime.UtcNow.AddHours(-24);
            DateTime appDataOrphanAgeCutoffUtc = DateTime.UtcNow.AddDays(-3);
            bool needAdminPf = !LeftoverScanner.IsRunningAsAdmin();
            string pf64 = PathHelper.NormalizePath(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
            string pf86 = PathHelper.NormalizePath(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
            string pData = PathHelper.NormalizePath(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData));

            ParallelOptions opts = CreateBoundedIoOptions();
            object probeLock = new object();

            Parallel.ForEach(depth1Candidates, opts, delegate(string dirPath)
            {
                try
                {
                    string folderName = Path.GetFileName(dirPath);
                    int files, subDirs;
                    long bytes;
                    DateTime latestWrite;
                    bool hadAccessDenied;
                    bool hadReparsePoint;
                    PathHelper.CalculateDirectoryStatsSafe(dirPath, 6000, out files, out subDirs, out bytes, out latestWrite, out hadAccessDenied, out hadReparsePoint);

                    bool requiresAdmin = IsSystemManagedProgramPath(dirPath, needAdminPf, pf64, pf86, pData);

                    if (files == 0 && !hadAccessDenied && !hadReparsePoint)
                    {
                        DateTime createdUtc = Directory.GetCreationTimeUtc(dirPath);
                        if (createdUtc > emptyGraceCutoffUtc && latestWrite > emptyGraceCutoffUtc)
                            return;

                        bag.Add(CreateEmptyFolderItem("空软件目录: " + folderName, dirPath,
                            "该目录及其所有子目录内没有任何有效文件（0 字节），疑似卸载后的空壳目录",
                            latestWrite, createdUtc, requiresAdmin));
                        return;
                    }

                    if (IsMatchedToInstalledApp(dirPath, folderName, installedRoots, installedTokens))
                    {
                        // Active vendor container (e.g. Bandisoft, Tencent, JetBrains) may hold uninstalled sibling sub-apps at depth 2
                        if (subDirs > 0 && !hadReparsePoint && !IsLikelyCodecOrPluginContainer(folderName))
                        {
                            lock (probeLock)
                                vendorProbeDirs.Add(dirPath);
                        }
                        return;
                    }

                    if (!HasRealAppBinaryInTopTwoLevels(dirPath) && !IsLikelyCodecOrPluginContainer(folderName))
                    {
                        bag.Add(CreateOrphanFolderItem("疑似已卸载软件残留目录: " + folderName, dirPath, bytes, files, latestWrite,
                            string.Format("未匹配到当前已安装软件、自启项或快捷方式，且目录内无主程序执行文件（共 {0} 个残余文件）。", files),
                            requiresAdmin));
                    }
                }
                catch { }
            });

            // 1b. Depth-2 probe inside active vendor folders (e.g. Program Files\Vendor\UninstalledSubApp)
            List<string> depth2Candidates = new List<string>();
            foreach (string vdir in vendorProbeDirs)
            {
                try
                {
                    foreach (string sub in Directory.GetDirectories(vdir))
                    {
                        string norm = PathHelper.NormalizePath(sub);
                        string subName = Path.GetFileName(norm);
                        if (string.IsNullOrEmpty(subName) || ProtectedAppFolders.Contains(subName))
                            continue;
                        if (subName.StartsWith(".", StringComparison.Ordinal) || subName.StartsWith("$", StringComparison.Ordinal))
                            continue;
                        if (IsCommonAppSubfolderName(subName))
                            continue;
                        if (seenCand.Add(norm))
                            depth2Candidates.Add(norm);
                    }
                }
                catch { }
            }

            Parallel.ForEach(depth2Candidates, opts, delegate(string dirPath)
            {
                try
                {
                    string folderName = Path.GetFileName(dirPath);
                    string parentName = Path.GetFileName(Path.GetDirectoryName(dirPath));
                    int files, subDirs;
                    long bytes;
                    DateTime latestWrite;
                    bool hadAccessDenied;
                    bool hadReparsePoint;
                    PathHelper.CalculateDirectoryStatsSafe(dirPath, 4000, out files, out subDirs, out bytes, out latestWrite, out hadAccessDenied, out hadReparsePoint);

                    bool requiresAdmin = IsSystemManagedProgramPath(dirPath, needAdminPf, pf64, pf86, pData);

                    if (files == 0 && !hadAccessDenied && !hadReparsePoint)
                    {
                        DateTime createdUtc = Directory.GetCreationTimeUtc(dirPath);
                        if (createdUtc > emptyGraceCutoffUtc && latestWrite > emptyGraceCutoffUtc)
                            return;

                        bag.Add(CreateEmptyFolderItem("空厂商子目录: " + parentName + "\\" + folderName, dirPath,
                            "位于厂商目录下的空子目录（0 字节），疑似子产品卸载后残留空壳",
                            latestWrite, createdUtc, requiresAdmin));
                        return;
                    }

                    if (IsMatchedToInstalledApp(dirPath, folderName, installedRoots, installedTokens))
                        return;

                    // Inside vendor folder, only flag if parent name alone isn't the sole matched app without sibling binaries
                    if (!HasRealAppBinaryInTopTwoLevels(dirPath) && !IsLikelyCodecOrPluginContainer(folderName))
                    {
                        bag.Add(CreateOrphanFolderItem("厂商子目录卸载残留: " + parentName + "\\" + folderName, dirPath, bytes, files, latestWrite,
                            string.Format("厂商目录下未关联到已安装软件的独立子目录，且不含主程序 .exe（共 {0} 个文件）。", files),
                            requiresAdmin));
                    }
                }
                catch { }
            });

            // 2. AppData (Roaming / Local / LocalLow) Orphan & Empty Software Folders
            string userProf = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            List<string> appDataRoots = new List<string>();
            AddIfDirExists(appDataRoots, Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
            AddIfDirExists(appDataRoots, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
            AddIfDirExists(appDataRoots, Path.Combine(userProf, "AppData\\LocalLow"));

            List<string> appDataTargets = new List<string>();
            foreach (string adRoot in appDataRoots)
            {
                try
                {
                    foreach (string sub in Directory.GetDirectories(adRoot))
                    {
                        string norm = PathHelper.NormalizePath(sub);
                        string name = Path.GetFileName(norm);
                        if (string.IsNullOrEmpty(name) ||
                            ProtectedAppFolders.Contains(name) ||
                            ProtectedAppDataFolders.Contains(name) ||
                            seenCand.Contains(norm))
                            continue;
                        if (name.StartsWith(".", StringComparison.Ordinal) || name.StartsWith("$", StringComparison.Ordinal) || name.StartsWith("{", StringComparison.Ordinal))
                            continue;
                        if (seenCand.Add(norm))
                            appDataTargets.Add(norm);
                    }
                }
                catch { }
            }

            Parallel.ForEach(appDataTargets, opts, delegate(string dirPath)
            {
                try
                {
                    string folderName = Path.GetFileName(dirPath);
                    int files, subDirs;
                    long bytes;
                    DateTime latestWrite;
                    bool hadAccessDenied;
                    bool hadReparsePoint;
                    PathHelper.CalculateDirectoryStatsSafe(dirPath, 4000, out files, out subDirs, out bytes, out latestWrite, out hadAccessDenied, out hadReparsePoint);

                    if (files == 0 && !hadAccessDenied && !hadReparsePoint)
                    {
                        DateTime createdUtc = Directory.GetCreationTimeUtc(dirPath);
                        if (createdUtc > emptyGraceCutoffUtc && latestWrite > emptyGraceCutoffUtc)
                            return;

                        bag.Add(CreateEmptyFolderItem("空应用数据目录: " + folderName, dirPath,
                            "AppData 中不含任何有效文件的空目录，疑似已卸载软件遗留壳目录",
                            latestWrite, createdUtc, false));
                        return;
                    }

                    if (hadAccessDenied || hadReparsePoint || bytes < 4096)
                        return;

                    // Only treat non-empty AppData directory as orphan if untouched for >= 3 days and unmatched anywhere
                    if (latestWrite > appDataOrphanAgeCutoffUtc)
                        return;
                    if (IsMatchedToInstalledApp(dirPath, folderName, installedRoots, installedTokens))
                        return;
                    if (HasRealAppBinaryInTopTwoLevels(dirPath) || IsLikelyCodecOrPluginContainer(folderName))
                        return;

                    bag.Add(CreateOrphanFolderItem("AppData 疑似已卸载软件残留: " + folderName, dirPath, bytes, files, latestWrite,
                        string.Format("位于 AppData 目录且超 3 天未改动，未匹配到当前已安装软件、商店应用或运行进程（共 {0} 个文件）。", files),
                        false));
                }
                catch { }
            });

            // 3. Scan empty (0-file) directories inside User Downloads/Desktop & fixed drive top levels
            List<string> emptyCheckRoots = new List<string>();
            AddIfDirExists(emptyCheckRoots, Path.Combine(userProf, "Downloads"));
            AddIfDirExists(emptyCheckRoots, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            try
            {
                foreach (DriveInfo di in DriveInfo.GetDrives())
                {
                    if (di.DriveType == DriveType.Fixed && di.IsReady)
                        AddIfDirExists(emptyCheckRoots, di.RootDirectory.FullName);
                }
            }
            catch { }

            List<string> emptyTargets = new List<string>();
            foreach (string er in emptyCheckRoots)
            {
                try
                {
                    foreach (string sub in Directory.GetDirectories(er))
                    {
                        string norm = PathHelper.NormalizePath(sub);
                        string name = Path.GetFileName(norm);
                        if (string.IsNullOrEmpty(name) || ProtectedAppFolders.Contains(name) || seenCand.Contains(norm))
                            continue;
                        if (name.StartsWith(".", StringComparison.Ordinal) || name.StartsWith("$", StringComparison.Ordinal))
                            continue;
                        if (seenCand.Add(norm))
                            emptyTargets.Add(norm);
                    }
                }
                catch { }
            }

            Parallel.ForEach(emptyTargets, opts, delegate(string dirPath)
            {
                try
                {
                    DateTime createdUtc = Directory.GetCreationTimeUtc(dirPath);
                    if (createdUtc > emptyGraceCutoffUtc)
                        return;

                    int files, subDirs;
                    long bytes;
                    DateTime latestWrite;
                    bool hadAccessDenied;
                    bool hadReparsePoint;
                    PathHelper.CalculateDirectoryStatsSafe(dirPath, 200, out files, out subDirs, out bytes, out latestWrite, out hadAccessDenied, out hadReparsePoint);
                    if (files > 0 || hadAccessDenied || hadReparsePoint)
                        return;
                    if (latestWrite > emptyGraceCutoffUtc)
                        return;

                    string folderName = Path.GetFileName(dirPath);
                    bag.Add(CreateEmptyFolderItem("闲置空文件夹: " + folderName, dirPath,
                        "未包含任何文件的长期闲置空目录", latestWrite, createdUtc, false));
                }
                catch { }
            });

            return new List<JunkItem>(bag);
        }

        private static bool IsSystemManagedProgramPath(string dirPath, bool needAdminPf, string pf64, string pf86, string pData)
        {
            return needAdminPf && (
                (!string.IsNullOrEmpty(pf64) && dirPath.StartsWith(pf64 + "\\", StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrEmpty(pf86) && dirPath.StartsWith(pf86 + "\\", StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrEmpty(pData) && dirPath.StartsWith(pData + "\\", StringComparison.OrdinalIgnoreCase)));
        }

        private static JunkItem CreateEmptyFolderItem(string name, string path, string desc, DateTime latestWrite, DateTime createdUtc, bool requiresAdmin)
        {
            return new JunkItem
            {
                Name = name,
                Path = path,
                IsDirectory = true,
                Category = JunkCategory.UselessFolders,
                Risk = JunkRiskLevel.Safe,
                SizeBytes = 0,
                FileCount = 0,
                LastModified = (latestWrite > DateTime.MinValue ? latestWrite : createdUtc).ToLocalTime().ToString("yyyy-MM-dd"),
                Description = desc,
                CleanImpact = "安全可删：纯空文件夹不含任何数据，清理后将移入回收站。",
                Checked = true,
                RequiresAdmin = requiresAdmin
            };
        }

        private static JunkItem CreateOrphanFolderItem(string name, string path, long bytes, int files, DateTime latestWrite, string desc, bool requiresAdmin)
        {
            return new JunkItem
            {
                Name = name,
                Path = path,
                IsDirectory = true,
                Category = JunkCategory.UselessFolders,
                Risk = JunkRiskLevel.Review,
                SizeBytes = bytes,
                FileCount = files,
                LastModified = latestWrite > DateTime.MinValue ? latestWrite.ToLocalTime().ToString("yyyy-MM-dd") : "-",
                Description = desc,
                CleanImpact = "建议核对后删除：非空目录默认未自动勾选，请核对路径确定无用后再勾选（将移入回收站）。",
                Checked = false,
                RequiresAdmin = requiresAdmin
            };
        }

        private static List<JunkItem> ScanOrphanRegistryJunk(ScanConfig config, HashSet<string> installedTokens)
        {
            List<JunkItem> result = new List<JunkItem>();
            HashSet<string> readyFixedDrives = GetReadyFixedDrivePrefixes();
            string winDir = PathHelper.NormalizePath(Environment.GetFolderPath(Environment.SpecialFolder.Windows));

            if (installedTokens == null)
                installedTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // 1. Broken Uninstall Registry Entries
            ScanBrokenUninstallKeys(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", "HKEY_LOCAL_MACHINE", false, readyFixedDrives, winDir, result);
            if (Environment.Is64BitOperatingSystem)
                ScanBrokenUninstallKeys(RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", "HKEY_LOCAL_MACHINE", true, readyFixedDrives, winDir, result);
            ScanBrokenUninstallKeys(RegistryHive.CurrentUser, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", "HKEY_CURRENT_USER", false, readyFixedDrives, winDir, result);

            // 2. Broken App Paths Entries
            ScanBrokenAppPaths(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths", "HKEY_LOCAL_MACHINE", false, readyFixedDrives, winDir, result);
            if (Environment.Is64BitOperatingSystem)
                ScanBrokenAppPaths(RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths", "HKEY_LOCAL_MACHINE", true, readyFixedDrives, winDir, result);
            ScanBrokenAppPaths(RegistryHive.CurrentUser, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths", "HKEY_CURRENT_USER", false, readyFixedDrives, winDir, result);

            // 3. Broken Run Startup Entries
            ScanBrokenRunEntries(RegistryHive.CurrentUser, RegistryView.Registry64, @"Software\Microsoft\Windows\CurrentVersion\Run", "HKEY_CURRENT_USER", false, readyFixedDrives, winDir, result);
            ScanBrokenRunEntries(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "HKEY_LOCAL_MACHINE", false, readyFixedDrives, winDir, result);
            if (Environment.Is64BitOperatingSystem)
                ScanBrokenRunEntries(RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "HKEY_LOCAL_MACHINE", true, readyFixedDrives, winDir, result);

            // 4. Orphan HKCU\Software\<App> Keys backed by missing local file/install path evidence
            ScanOrphanSoftwareRegistryKeys(installedTokens, readyFixedDrives, winDir, result);

            // 5. Dead Explorer MuiCache & Compatibility Assistant Store Entries (grouped per key)
            ScanConsolidatedDeadExeHistoryKey(
                @"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\MuiCache",
                "Windows MUI 缓存无效程序记录",
                "缓存中记录的部分历史程序主文件已被删除或卸载，可安全清除冗余键值。",
                readyFixedDrives, winDir, result);
            ScanConsolidatedDeadExeHistoryKey(
                @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Compatibility Assistant\Store",
                "程序兼容性助手已删除程序记录",
                "Windows 兼容性助手缓存中指向已卸载程序的无效路径记录，清理前会自动备份 .reg。",
                readyFixedDrives, winDir, result);

            return result;
        }

        private static void ScanBrokenUninstallKeys(
            RegistryHive hive,
            RegistryView view,
            string subKeyPath,
            string hiveName,
            bool isWow32,
            HashSet<string> readyDrives,
            string winDir,
            List<JunkItem> result)
        {
            bool needAdmin = (hive == RegistryHive.LocalMachine) && !LeftoverScanner.IsRunningAsAdmin();
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey uninstall = baseKey.OpenSubKey(subKeyPath, false))
                {
                    if (uninstall == null) return;
                    foreach (string subName in uninstall.GetSubKeyNames())
                    {
                        try
                        {
                            using (RegistryKey sub = uninstall.OpenSubKey(subName, false))
                            {
                                if (sub == null) continue;
                                object scObj = sub.GetValue("SystemComponent");
                                if (scObj != null && Convert.ToInt32(scObj) == 1)
                                    continue;
                                if (sub.GetValue("ParentKeyName") != null || sub.GetValue("ParentDisplayName") != null)
                                    continue;

                                string displayName = (sub.GetValue("DisplayName") as string ?? "").Trim();
                                if (string.IsNullOrEmpty(displayName))
                                    continue;

                                string installLoc = (sub.GetValue("InstallLocation") as string ?? "").Trim();
                                string uninstallStr = (sub.GetValue("UninstallString") as string ?? "").Trim();
                                string quietStr = (sub.GetValue("QuietUninstallString") as string ?? "").Trim();
                                string iconStr = (sub.GetValue("DisplayIcon") as string ?? "").Trim();

                                string cmd = !string.IsNullOrEmpty(uninstallStr) ? uninstallStr : quietStr;
                                if (cmd.StartsWith("steam://", StringComparison.OrdinalIgnoreCase) ||
                                    cmd.StartsWith("ms-windows-store:", StringComparison.OrdinalIgnoreCase))
                                    continue;

                                List<string> concretePaths = new List<string>();
                                string pLoc = PathHelper.ExtractExplicitLocalPath(installLoc);
                                string pCmd = PathHelper.ExtractExplicitLocalPath(cmd);
                                string pIcon = PathHelper.ExtractExplicitLocalPath(iconStr);

                                if (!string.IsNullOrEmpty(pLoc) && IsTrackableLocalPath(pLoc, readyDrives, winDir))
                                    concretePaths.Add(pLoc);
                                if (!string.IsNullOrEmpty(pCmd) && !PathHelper.IsGenericSystemLauncher(pCmd) && IsTrackableLocalPath(pCmd, readyDrives, winDir))
                                    concretePaths.Add(pCmd);
                                if (!string.IsNullOrEmpty(pIcon) && !PathHelper.IsGenericSystemLauncher(pIcon) && IsTrackableLocalPath(pIcon, readyDrives, winDir))
                                    concretePaths.Add(pIcon);

                                if (concretePaths.Count == 0)
                                    continue;

                                bool anyExists = false;
                                foreach (string cp in concretePaths)
                                {
                                    if (File.Exists(cp) || Directory.Exists(cp))
                                    {
                                        anyExists = true;
                                        break;
                                    }
                                }
                                if (anyExists)
                                    continue;

                                string physSub = isWow32
                                    ? subKeyPath.Replace(@"SOFTWARE\", @"SOFTWARE\WOW6432Node\")
                                    : subKeyPath;
                                string fullReg = hiveName + "\\" + physSub + "\\" + subName;

                                result.Add(new JunkItem
                                {
                                    Name = "失效卸载注册表项: " + displayName,
                                    Path = fullReg,
                                    IsRegistry = true,
                                    Category = JunkCategory.RegistryJunk,
                                    Risk = JunkRiskLevel.Review,
                                    SizeBytes = 0,
                                    FileCount = 1,
                                    LastModified = "-",
                                    Description = "软件程序文件或卸载器均已不在磁盘（失效路径: " + concretePaths[0] + "），属于卸载残留项。",
                                    CleanImpact = "建议核对后删除：清理前会自动备份 .reg 文件，移除系统“已安装应用”中的死链残余。",
                                    Checked = false,
                                    RequiresAdmin = needAdmin
                                });
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        private static void ScanBrokenAppPaths(
            RegistryHive hive,
            RegistryView view,
            string subKeyPath,
            string hiveName,
            bool isWow32,
            HashSet<string> readyDrives,
            string winDir,
            List<JunkItem> result)
        {
            bool needAdmin = (hive == RegistryHive.LocalMachine) && !LeftoverScanner.IsRunningAsAdmin();
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey appPaths = baseKey.OpenSubKey(subKeyPath, false))
                {
                    if (appPaths == null) return;
                    foreach (string subName in appPaths.GetSubKeyNames())
                    {
                        if (!subName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || PathHelper.IsGenericSystemLauncher(subName))
                            continue;
                        try
                        {
                            using (RegistryKey sub = appPaths.OpenSubKey(subName, false))
                            {
                                if (sub == null) continue;
                                string defVal = (sub.GetValue("") as string ?? "").Trim();
                                string exePath = PathHelper.ExtractExplicitLocalPath(defVal);
                                if (string.IsNullOrEmpty(exePath) || !IsTrackableLocalPath(exePath, readyDrives, winDir))
                                    continue;
                                if (File.Exists(exePath))
                                    continue;

                                string physSub = isWow32
                                    ? subKeyPath.Replace(@"SOFTWARE\", @"SOFTWARE\WOW6432Node\")
                                    : subKeyPath;
                                string fullReg = hiveName + "\\" + physSub + "\\" + subName;

                                result.Add(new JunkItem
                                {
                                    Name = "失效 App Paths 注册项: " + subName,
                                    Path = fullReg,
                                    IsRegistry = true,
                                    Category = JunkCategory.RegistryJunk,
                                    Risk = JunkRiskLevel.Safe,
                                    SizeBytes = 0,
                                    FileCount = 1,
                                    LastModified = "-",
                                    Description = "App Paths 指向的主程序文件已不存在（原路径: " + exePath + "）。",
                                    CleanImpact = "安全可删：程序文件已不在磁盘，清理死链注册表前会自动导出 .reg 备份。",
                                    Checked = true,
                                    RequiresAdmin = needAdmin
                                });
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        private static void ScanBrokenRunEntries(
            RegistryHive hive,
            RegistryView view,
            string subKeyPath,
            string hiveName,
            bool isWow32,
            HashSet<string> readyDrives,
            string winDir,
            List<JunkItem> result)
        {
            bool needAdmin = (hive == RegistryHive.LocalMachine) && !LeftoverScanner.IsRunningAsAdmin();
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey runKey = baseKey.OpenSubKey(subKeyPath, false))
                {
                    if (runKey == null) return;
                    string physSub = isWow32
                        ? subKeyPath.Replace(@"SOFTWARE\", @"SOFTWARE\WOW6432Node\")
                        : subKeyPath;
                    string fullReg = hiveName + "\\" + physSub;

                    foreach (string valName in runKey.GetValueNames())
                    {
                        if (string.IsNullOrEmpty(valName)) continue;
                        string raw = (runKey.GetValue(valName) as string ?? "").Trim();
                        string exePath = PathHelper.ExtractExplicitLocalPath(raw);
                        if (string.IsNullOrEmpty(exePath) ||
                            PathHelper.IsGenericSystemLauncher(exePath) ||
                            !IsTrackableLocalPath(exePath, readyDrives, winDir))
                            continue;
                        if (File.Exists(exePath))
                            continue;

                        result.Add(new JunkItem
                        {
                            Name = "失效开机自启动残留: " + valName,
                            Path = fullReg,
                            RegistryValueName = valName,
                            IsRegistry = true,
                            Category = JunkCategory.RegistryJunk,
                            Risk = JunkRiskLevel.Review,
                            SizeBytes = 0,
                            FileCount = 1,
                            LastModified = "-",
                            Description = "开机自启动键值指向的启动程序已不存在（原路径: " + exePath + "）。",
                            CleanImpact = "建议核对后删除：仅清除该条无效键值，不会删除同一启动项下的其他程序，清理前自动备份 .reg。",
                            Checked = false,
                            RequiresAdmin = needAdmin
                        });
                    }
                }
            }
            catch { }
        }

        private static void ScanOrphanSoftwareRegistryKeys(
            HashSet<string> installedTokens,
            HashSet<string> readyDrives,
            string winDir,
            List<JunkItem> result)
        {
            try
            {
                using (RegistryKey hkcu = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64))
                using (RegistryKey sw = hkcu.OpenSubKey("Software", false))
                {
                    if (sw == null) return;
                    foreach (string subName in sw.GetSubKeyNames())
                    {
                        if (string.IsNullOrEmpty(subName) || subName.Length < 4)
                            continue;
                        if (ProtectedAppFolders.Contains(subName) || ProtectedRegistryVendors.Contains(subName))
                            continue;
                        if (IsTokenMatchedName(subName, installedTokens))
                            continue;

                        try
                        {
                            using (RegistryKey sub = sw.OpenSubKey(subName, false))
                            {
                                if (sub == null) continue;
                                int pathRefs = 0;
                                int existingRefs = 0;
                                string sampleMissing = "";
                                InspectKeyForLocalPathRefs(sub, 0, readyDrives, winDir, ref pathRefs, ref existingRefs, ref sampleMissing);

                                if (pathRefs >= 1 && existingRefs == 0)
                                {
                                    result.Add(new JunkItem
                                    {
                                        Name = "软件孤儿配置注册表: " + subName,
                                        Path = "HKEY_CURRENT_USER\\Software\\" + subName,
                                        IsRegistry = true,
                                        Category = JunkCategory.RegistryJunk,
                                        Risk = JunkRiskLevel.Review,
                                        SizeBytes = 0,
                                        FileCount = 1,
                                        LastModified = "-",
                                        Description = "该软件注册表键未匹配到已安装软件，且内含的本地程序路径已失效（如: " + sampleMissing + "）。",
                                        CleanImpact = "建议核对后删除：清理前会自动备份 .reg，如确认不再使用此旧软件可勾选清除。",
                                        Checked = false,
                                        RequiresAdmin = false
                                    });
                                }
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        private static void InspectKeyForLocalPathRefs(
            RegistryKey key,
            int depth,
            HashSet<string> readyDrives,
            string winDir,
            ref int pathRefs,
            ref int existingRefs,
            ref string sampleMissing)
        {
            if (key == null || depth > 1)
                return;

            foreach (string vn in key.GetValueNames())
            {
                object valObj = key.GetValue(vn);
                string s = valObj as string;
                if (string.IsNullOrWhiteSpace(s))
                    continue;
                string p = PathHelper.ExtractExplicitLocalPath(s);
                if (string.IsNullOrEmpty(p) || !IsTrackableLocalPath(p, readyDrives, winDir))
                    continue;
                // Only treat exe paths or paths under Program Files / AppData / Install roots as strong install evidence
                if (!p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                    p.IndexOf("\\Program Files", StringComparison.OrdinalIgnoreCase) < 0 &&
                    p.IndexOf("\\AppData\\", StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                pathRefs++;
                if (File.Exists(p) || Directory.Exists(p))
                    existingRefs++;
                else if (string.IsNullOrEmpty(sampleMissing))
                    sampleMissing = p;
            }

            if (depth == 0)
            {
                string[] children = key.GetSubKeyNames();
                int limit = Math.Min(12, children.Length);
                for (int i = 0; i < limit; i++)
                {
                    try
                    {
                        using (RegistryKey ck = key.OpenSubKey(children[i], false))
                        {
                            InspectKeyForLocalPathRefs(ck, 1, readyDrives, winDir, ref pathRefs, ref existingRefs, ref sampleMissing);
                            if (existingRefs > 0)
                                return;
                        }
                    }
                    catch { }
                }
            }
        }

        private static void ScanConsolidatedDeadExeHistoryKey(
            string subKeyPath,
            string titlePrefix,
            string desc,
            HashSet<string> readyDrives,
            string winDir,
            List<JunkItem> result)
        {
            try
            {
                using (RegistryKey hkcu = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64))
                using (RegistryKey k = hkcu.OpenSubKey(subKeyPath, false))
                {
                    if (k == null) return;
                    List<string> deadValueNames = new List<string>();
                    string sampleMissing = "";

                    foreach (string valName in k.GetValueNames())
                    {
                        if (string.IsNullOrEmpty(valName)) continue;
                        int exeIdx = valName.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                        if (exeIdx <= 3) continue;
                        string exePath = PathHelper.NormalizePath(valName.Substring(0, exeIdx + 4));
                        if (!IsTrackableLocalPath(exePath, readyDrives, winDir))
                            continue;
                        if (File.Exists(exePath))
                            continue;

                        deadValueNames.Add(valName);
                        if (string.IsNullOrEmpty(sampleMissing))
                            sampleMissing = exePath;
                        if (deadValueNames.Count >= 500)
                            break;
                    }

                    if (deadValueNames.Count > 0)
                    {
                        JunkItem ji = new JunkItem();
                        ji.Name = string.Format("{0} ({1} 条)", titlePrefix, deadValueNames.Count);
                        ji.Path = "HKEY_CURRENT_USER\\" + subKeyPath;
                        ji.RegistryValueName = deadValueNames[0];
                        for (int i = 1; i < deadValueNames.Count; i++)
                            ji.AdditionalPaths.Add(deadValueNames[i]);
                        ji.IsRegistry = true;
                        ji.Category = JunkCategory.RegistryJunk;
                        ji.Risk = JunkRiskLevel.Safe;
                        ji.SizeBytes = 0;
                        ji.FileCount = deadValueNames.Count;
                        ji.LastModified = "-";
                        ji.Description = desc + (string.IsNullOrEmpty(sampleMissing) ? "" : (" 示例失效路径: " + sampleMissing));
                        ji.CleanImpact = "安全可删：仅移除失效程序的缓存键值名称，删除前自动备份 .reg。";
                        ji.Checked = true;
                        ji.RequiresAdmin = false;
                        result.Add(ji);
                    }
                }
            }
            catch { }
        }

        private static HashSet<string> GetReadyFixedDrivePrefixes()
        {
            HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (DriveInfo di in DriveInfo.GetDrives())
                {
                    if (di.DriveType == DriveType.Fixed && di.IsReady)
                    {
                        string root = di.RootDirectory.FullName;
                        if (root.Length >= 2 && root[1] == ':')
                            set.Add(root.Substring(0, 2));
                    }
                }
            }
            catch { }
            return set;
        }

        private static bool IsTrackableLocalPath(string normPath, HashSet<string> readyDrives, string winDir)
        {
            if (!PathHelper.IsConcreteDrivePath(normPath))
                return false;
            string drive = normPath.Substring(0, 2);
            if (!readyDrives.Contains(drive))
                return false;
            if (!string.IsNullOrEmpty(winDir) &&
                (string.Equals(normPath, winDir, StringComparison.OrdinalIgnoreCase) ||
                 normPath.StartsWith(winDir + "\\", StringComparison.OrdinalIgnoreCase)))
                return false;
            if (PathHelper.IsProtectedSystemDirectory(normPath))
                return false;
            return true;
        }

        private static List<JunkItem> ScanLargeJunkFiles(ScanConfig config)
        {
            ConcurrentBag<JunkItem> bag = new ConcurrentBag<JunkItem>();
            long thresholdBytes = Math.Max(10L, config.JunkLargeFileThresholdMB) * 1024L * 1024L;

            List<string> searchRoots = new List<string>();
            string normUserTemp = PathHelper.NormalizePath(Path.GetTempPath());
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string normCrashDumps = !string.IsNullOrEmpty(localApp) ? PathHelper.NormalizePath(Path.Combine(localApp, "CrashDumps")) : "";
            string winDir = PathHelper.NormalizePath(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            string normWinTemp = !string.IsNullOrEmpty(winDir) ? PathHelper.NormalizePath(Path.Combine(winDir, "Temp")) : "";

            AddIfDirExists(searchRoots, normUserTemp);
            AddIfDirExists(searchRoots, normCrashDumps);
            AddIfDirExists(searchRoots, normWinTemp);

            if (config.JunkIncludeDownloadsInstallers)
            {
                string up = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (!string.IsNullOrEmpty(up))
                    AddIfDirExists(searchRoots, Path.Combine(up, "Downloads"));
                string desk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                if (!string.IsNullOrEmpty(desk))
                    AddIfDirExists(searchRoots, desk);
            }

            if (config.CustomFolders != null)
            {
                foreach (string cf in config.CustomFolders)
                    AddIfDirExists(searchRoots, cf);
            }

            HashSet<string> seenFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            object lockObj = new object();

            ParallelOptions opts = CreateBoundedIoOptions();
            Parallel.ForEach(searchRoots, opts, delegate(string root)
            {
                bool isDownloadsOrDesktop = PathHelper.IsSharedLandingDirectory(root);
                bool isTempOrDump =
                    (!string.IsNullOrEmpty(normUserTemp) && string.Equals(root, normUserTemp, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrEmpty(normWinTemp) && string.Equals(root, normWinTemp, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrEmpty(normCrashDumps) && string.Equals(root, normCrashDumps, StringComparison.OrdinalIgnoreCase));
                bool isWinRoot = !string.IsNullOrEmpty(winDir) && root.StartsWith(winDir + "\\", StringComparison.OrdinalIgnoreCase);

                ScanLargeFilesRecursive(root, 0, isDownloadsOrDesktop ? 2 : 1, thresholdBytes, isDownloadsOrDesktop, isTempOrDump, isWinRoot, seenFiles, lockObj, bag);
            });

            return new List<JunkItem>(bag);
        }

        private static void ScanLargeFilesRecursive(
            string dir,
            int depth,
            int maxDepth,
            long thresholdBytes,
            bool isDownloadsOrDesktop,
            bool isTempOrDump,
            bool isWinRoot,
            HashSet<string> seenFiles,
            object lockObj,
            ConcurrentBag<JunkItem> bag)
        {
            if (depth > maxDepth || string.IsNullOrEmpty(dir))
                return;

            List<PathHelper.FastFileEntry> entries;
            List<string> subDirs;
            bool isReparse;
            if (!PathHelper.EnumerateImmediateEntriesFast(dir, out entries, out subDirs, out isReparse) || isReparse)
                return;

            for (int i = 0; i < entries.Count; i++)
            {
                PathHelper.FastFileEntry fe = entries[i];
                if (fe.SizeBytes < thresholdBytes)
                    continue;

                string fn = fe.Name;
                string ext = Path.GetExtension(fn).ToLowerInvariant();
                bool isJunkExt = ext == ".tmp" || ext == ".temp" || ext == ".dmp" || ext == ".mdmp" ||
                                 ext == ".hdmp" || ext == ".log" || ext == ".etl" || ext == ".bak" ||
                                 ext == ".old" || ext == ".chk";
                bool isInstallerExt = ext == ".msi" || ext == ".msu" || ext == ".cab" || ext == ".iso" ||
                    (ext == ".exe" && (
                        fn.IndexOf("setup", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        fn.IndexOf("install", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        fn.IndexOf("update", StringComparison.OrdinalIgnoreCase) >= 0));

                if (!isJunkExt && !(isDownloadsOrDesktop && isInstallerExt) && !isTempOrDump)
                    continue;

                lock (lockObj)
                {
                    if (!seenFiles.Add(fe.FullPath))
                        continue;
                }

                JunkItem item = new JunkItem();
                item.Name = fn;
                item.Path = fe.FullPath;
                item.IsDirectory = false;
                item.Category = JunkCategory.LargeJunkStorage;
                item.SizeBytes = fe.SizeBytes;
                item.FileCount = 1;
                item.LastModified = fe.LastWriteUtc > DateTime.MinValue ? fe.LastWriteUtc.ToLocalTime().ToString("yyyy-MM-dd") : "-";
                item.RequiresAdmin = isWinRoot;
                item.ExcludeFromGrandTotal = isTempOrDump;

                if (isTempOrDump || isJunkExt)
                {
                    item.Risk = isTempOrDump ? JunkRiskLevel.Safe : JunkRiskLevel.Review;
                    item.Checked = isTempOrDump;
                    item.Description = string.Format("占用超过 {0} 的大体积临时/转储或日志文件", JunkItem.FormatBytes(thresholdBytes));
                    item.CleanImpact = isTempOrDump
                        ? "安全可删：属于大体积临时或崩溃转储文件，可直接释放空间（已包含在系统缓存总计中）。"
                        : "建议核对：属于大体积日志或备份文件，确认无需排查/还原后可清理。";
                }
                else
                {
                    item.Risk = JunkRiskLevel.Caution;
                    item.Checked = false;
                    item.Description = "位于下载/桌面的大体积软件安装包或系统镜像文件";
                    item.CleanImpact = "请自行核对：软件已安装完毕则无需留存安装包；如日后还要离线重装，请保留勿删。";
                }

                bag.Add(item);
            }

            if (depth < maxDepth)
            {
                for (int i = 0; i < subDirs.Count; i++)
                {
                    string sub = subDirs[i];
                    string sn = Path.GetFileName(sub);
                    if (!string.IsNullOrEmpty(sn) && !sn.StartsWith(".", StringComparison.Ordinal) && !sn.StartsWith("$", StringComparison.Ordinal))
                        ScanLargeFilesRecursive(sub, depth + 1, maxDepth, thresholdBytes, isDownloadsOrDesktop, isTempOrDump, isWinRoot, seenFiles, lockObj, bag);
                }
            }
        }

        private static void AddIfDirExists(List<string> list, string path)
        {
            string norm = PathHelper.NormalizePath(path);
            if (!string.IsNullOrEmpty(norm) && Directory.Exists(norm) && !list.Contains(norm))
                list.Add(norm);
        }

        private static void BuildInstalledFootprint(
            List<SoftwareItem> installedApps,
            out List<string> installedRoots,
            out HashSet<string> installedTokens)
        {
            installedRoots = new List<string>();
            installedTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> rootSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (installedApps != null)
            {
                foreach (SoftwareItem app in installedApps)
                {
                    AddFootprintPath(app.InstallLocation, installedRoots, rootSeen, installedTokens);
                    AddFootprintPath(SafeGetDirectoryName(app.ExecutablePath), installedRoots, rootSeen, installedTokens);

                    if (!string.IsNullOrEmpty(app.ExecutablePath))
                        AddTokenWords(installedTokens, SafeGetFileNameWithoutExtension(app.ExecutablePath));

                    string iconPath;
                    int iconIdx;
                    PathHelper.ParseDisplayIcon(app.DisplayIconPath, out iconPath, out iconIdx);
                    if (!string.IsNullOrEmpty(iconPath) && !PathHelper.IsGenericSystemLauncher(iconPath))
                    {
                        AddFootprintPath(SafeGetDirectoryName(iconPath), installedRoots, rootSeen, installedTokens);
                        AddTokenWords(installedTokens, SafeGetFileNameWithoutExtension(iconPath));
                    }

                    string uCmd = !string.IsNullOrEmpty(app.UninstallCommand) ? app.UninstallCommand : app.QuietUninstallCommand;
                    string uExe = PathHelper.ExtractExecutablePath(uCmd);
                    if (!string.IsNullOrEmpty(uExe) && !PathHelper.IsGenericSystemLauncher(uExe) && PathHelper.IsConcreteDrivePath(uExe))
                    {
                        AddFootprintPath(SafeGetDirectoryName(uExe), installedRoots, rootSeen, installedTokens);
                    }

                    AddTokenWords(installedTokens, app.Name);
                    AddTokenWords(installedTokens, PathHelper.NormalizeAppStem(app.Name));
                    AddTokenWords(installedTokens, app.Publisher);
                    AddTokenWords(installedTokens, PathHelper.StripCompanyLegalSuffix(app.Publisher));

                    if (!string.IsNullOrEmpty(app.PackageFullName))
                    {
                        int us = app.PackageFullName.IndexOf('_');
                        string fam = us > 0 ? app.PackageFullName.Substring(0, us) : app.PackageFullName;
                        AddTokenWords(installedTokens, fam);
                    }
                }
            }

            // Include running processes & Start Menu targets so active portable tools are never misflagged
            try
            {
                foreach (Process p in Process.GetProcesses())
                {
                    try
                    {
                        AddTokenWords(installedTokens, p.ProcessName);
                        string mainExe = p.MainModule != null ? p.MainModule.FileName : "";
                        if (!string.IsNullOrEmpty(mainExe))
                            AddFootprintPath(SafeGetDirectoryName(mainExe), installedRoots, rootSeen, installedTokens);
                    }
                    catch { }
                    finally
                    {
                        try { p.Dispose(); } catch { }
                    }
                }
            }
            catch { }

            string[] startDirs = new string[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)
            };
            foreach (string sd in startDirs)
            {
                CollectShortcutFootprint(sd, 0, installedRoots, rootSeen, installedTokens);
            }
        }

        private static void CollectShortcutFootprint(string dir, int depth, List<string> installedRoots, HashSet<string> rootSeen, HashSet<string> installedTokens)
        {
            if (depth > 2 || string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
                return;
            try
            {
                foreach (string lnk in Directory.GetFiles(dir, "*.lnk"))
                {
                    AddTokenWords(installedTokens, SafeGetFileNameWithoutExtension(lnk));
                    string args;
                    string tgt = NativeMethods.ResolveShortcutTarget(lnk, out args);
                    if (!string.IsNullOrEmpty(tgt) && !PathHelper.IsGenericSystemLauncher(tgt))
                    {
                        AddTokenWords(installedTokens, SafeGetFileNameWithoutExtension(tgt));
                        AddFootprintPath(SafeGetDirectoryName(tgt), installedRoots, rootSeen, installedTokens);
                    }
                }
                if (depth < 2)
                {
                    foreach (string sub in Directory.GetDirectories(dir))
                        CollectShortcutFootprint(sub, depth + 1, installedRoots, rootSeen, installedTokens);
                }
            }
            catch { }
        }

        private static string SafeGetDirectoryName(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return "";
            try
            {
                return Path.GetDirectoryName(path) ?? "";
            }
            catch
            {
                return "";
            }
        }

        private static string SafeGetFileNameWithoutExtension(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return "";
            try
            {
                return Path.GetFileNameWithoutExtension(path) ?? "";
            }
            catch
            {
                return "";
            }
        }

        private static void AddFootprintPath(string rawDir, List<string> roots, HashSet<string> rootSeen, HashSet<string> tokens)
        {
            if (string.IsNullOrWhiteSpace(rawDir))
                return;
            string nl = PathHelper.NormalizePath(rawDir);
            if (!string.IsNullOrEmpty(nl) && !PathHelper.IsProtectedSystemDirectory(nl) && rootSeen.Add(nl))
            {
                roots.Add(nl);
                string leaf = Path.GetFileName(nl);
                AddTokenWords(tokens, leaf);
                AddTokenWords(tokens, PathHelper.NormalizeAppStem(leaf));
            }
        }

        private static void AddTokenWords(HashSet<string> set, string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return;
            string trimmed = raw.Trim();
            if (trimmed.Length >= 3)
                set.Add(trimmed);
            string[] parts = trimmed.Split(new char[] { ' ', '-', '_', '.', '(', ')', '[', ']', ',' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string p in parts)
            {
                if (p.Length >= 3)
                    set.Add(p);
            }
        }

        private static bool IsTokenMatchedName(string folderName, HashSet<string> installedTokens)
        {
            if (string.IsNullOrWhiteSpace(folderName))
                return false;
            string stem = PathHelper.NormalizeAppStem(folderName);
            if (installedTokens.Contains(folderName) || (!string.IsNullOrEmpty(stem) && installedTokens.Contains(stem)))
                return true;
            foreach (string tok in installedTokens)
            {
                if (tok.Length >= 4 &&
                    (folderName.IndexOf(tok, StringComparison.OrdinalIgnoreCase) >= 0 ||
                     (!string.IsNullOrEmpty(stem) && stem.Length >= 4 && tok.IndexOf(stem, StringComparison.OrdinalIgnoreCase) >= 0)))
                    return true;
            }
            return false;
        }

        private static bool IsMatchedToInstalledApp(
            string dirPath,
            string folderName,
            List<string> installedRoots,
            HashSet<string> installedTokens)
        {
            foreach (string r in installedRoots)
            {
                if (string.Equals(dirPath, r, StringComparison.OrdinalIgnoreCase) ||
                    r.StartsWith(dirPath + "\\", StringComparison.OrdinalIgnoreCase) ||
                    dirPath.StartsWith(r + "\\", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return IsTokenMatchedName(folderName, installedTokens);
        }

        private static bool IsCommonAppSubfolderName(string name)
        {
            return string.Equals(name, "bin", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "lib", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "data", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "logs", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "cache", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "config", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "resources", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "locales", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "plugins", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsLikelyCodecOrPluginContainer(string name)
        {
            string lower = (name ?? "").ToLowerInvariant();
            return lower.Contains("plugin") || lower.Contains("vst") || lower.Contains("codec") ||
                   lower.Contains("driver") || lower.Contains("font") || lower.Contains("runtime") ||
                   lower.Contains("sdk");
        }

        private static bool HasRealAppBinaryInTopTwoLevels(string dirPath)
        {
            try
            {
                if (ContainsRealExecutable(Directory.GetFiles(dirPath)))
                    return true;
                foreach (string sub in Directory.GetDirectories(dirPath))
                {
                    if (ContainsRealExecutable(Directory.GetFiles(sub)))
                        return true;
                }
            }
            catch
            {
                return true; // If inaccessible, treat conservatively as active
            }
            return false;
        }

        private static bool ContainsRealExecutable(string[] files)
        {
            foreach (string f in files)
            {
                string fn = Path.GetFileName(f).ToLowerInvariant();
                if (!fn.EndsWith(".exe", StringComparison.Ordinal) && !fn.EndsWith(".msi", StringComparison.Ordinal))
                    continue;
                if (fn.StartsWith("uninst", StringComparison.Ordinal) ||
                    fn.StartsWith("unins0", StringComparison.Ordinal) ||
                    fn.Contains("uninstall") ||
                    fn.StartsWith("crashpad", StringComparison.Ordinal) ||
                    fn.StartsWith("crashreport", StringComparison.Ordinal) ||
                    fn.StartsWith("bugreport", StringComparison.Ordinal) ||
                    fn == "update.exe" || fn == "updater.exe")
                {
                    continue;
                }
                return true;
            }
            return false;
        }
    }
}
