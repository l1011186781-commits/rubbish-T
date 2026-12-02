using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace OmniUninstaller
{
    internal static class MasterScanner
    {
        public static List<SoftwareItem> ScanFastCore(ScanConfig config, Action<string> progressCallback, out long coreElapsedMs)
        {
            Stopwatch sw = Stopwatch.StartNew();

            if (progressCallback != null)
                progressCallback("正在多核并发扫描注册表、商店应用与包管理器...");

            Task<List<SoftwareItem>> regTask = Task<List<SoftwareItem>>.Factory.StartNew(delegate
            {
                return RegistryScanner.Scan(config);
            });

            Task<List<SoftwareItem>> appxTask = Task<List<SoftwareItem>>.Factory.StartNew(delegate
            {
                return AppxScanner.Scan(config);
            });

            Task.WaitAll(regTask, appxTask);

            List<SoftwareItem> all = new List<SoftwareItem>(regTask.Result.Count + appxTask.Result.Count + 64);
            all.AddRange(regTask.Result);
            all.AddRange(appxTask.Result);

            if (progressCallback != null)
                progressCallback("正在扫描快捷方式、游戏平台与绿色便携软件...");

            List<SoftwareItem> extraItems = PackageAndPortableScanner.Scan(config, all);
            all.AddRange(extraItems);

            all.Sort(delegate(SoftwareItem a, SoftwareItem b)
            {
                return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            });

            sw.Stop();
            coreElapsedMs = sw.ElapsedMilliseconds;
            return all;
        }

        public static void EnrichSizesAndIconsParallel(
            List<SoftwareItem> items,
            ScanConfig config,
            CancellationToken cancelToken,
            Action<Dictionary<string, Bitmap>> onBatchUpdated)
        {
            if (items == null || items.Count == 0)
                return;

            ConcurrentDictionary<string, Bitmap> iconMap = new ConcurrentDictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
            int maxPar = Math.Max(2, Math.Min(4, Environment.ProcessorCount / 2));

            // Step 1: Extract icons concurrently across all cores (typically ~40-120ms total)
            List<string> iconSources = new List<string>();
            HashSet<string> seenIconSrc = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < items.Count; i++)
            {
                string src = !string.IsNullOrEmpty(items[i].DisplayIconPath)
                    ? items[i].DisplayIconPath
                    : items[i].ExecutablePath;
                if (!string.IsNullOrEmpty(src) && seenIconSrc.Add(src))
                    iconSources.Add(src);
            }

            ParallelOptions pOpts = new ParallelOptions();
            pOpts.MaxDegreeOfParallelism = maxPar;
            pOpts.CancellationToken = cancelToken;

            try
            {
                Parallel.ForEach(iconSources, pOpts, delegate(string src)
                {
                    if (cancelToken.IsCancellationRequested)
                        return;
                    Bitmap bmp = ExtractIconBitmapSafe(src);
                    if (bmp != null)
                        iconMap[src] = bmp;
                });
            }
            catch (OperationCanceledException)
            {
            }

            if (cancelToken.IsCancellationRequested)
                return;

            if (onBatchUpdated != null)
                onBatchUpdated(new Dictionary<string, Bitmap>(iconMap, StringComparer.OrdinalIgnoreCase));

            // Step 2: Calculate missing directory sizes concurrently across CPU cores & NVMe queues
            if (!config.ComputeMissingSizes)
                return;

            List<SoftwareItem> sizeTargets = new List<SoftwareItem>();
            for (int i = 0; i < items.Count; i++)
            {
                SoftwareItem item = items[i];
                if (item.EstimatedSizeKB <= 0 && !string.IsNullOrEmpty(item.InstallLocation))
                    sizeTargets.Add(item);
            }

            int completed = 0;
            Stopwatch notifySw = Stopwatch.StartNew();
            long lastNotifyMs = 0;
            object notifyLock = new object();
            try
            {
                Parallel.ForEach(sizeTargets, pOpts, delegate(SoftwareItem item)
                {
                    if (cancelToken.IsCancellationRequested)
                        return;

                    if (PathHelper.IsSharedLandingDirectory(item.InstallLocation))
                    {
                        if (!string.IsNullOrEmpty(item.ExecutablePath) && File.Exists(item.ExecutablePath))
                        {
                            try
                            {
                                item.EstimatedSizeKB = new FileInfo(item.ExecutablePath).Length / 1024;
                            }
                            catch
                            {
                            }
                        }
                    }
                    else if (!PathHelper.IsProtectedSystemDirectory(item.InstallLocation))
                    {
                        item.EstimatedSizeKB = PathHelper.CalculateDirectorySizeKB(item.InstallLocation, 6000);
                    }

                    int c = Interlocked.Increment(ref completed);
                    if (onBatchUpdated != null && (c % 24 == 0))
                    {
                        bool shouldFire = false;
                        lock (notifyLock)
                        {
                            long nowMs = notifySw.ElapsedMilliseconds;
                            if (nowMs - lastNotifyMs >= 150)
                            {
                                lastNotifyMs = nowMs;
                                shouldFire = true;
                            }
                        }
                        if (shouldFire)
                            onBatchUpdated(null);
                    }
                });
            }
            catch (OperationCanceledException)
            {
            }

            if (!cancelToken.IsCancellationRequested && onBatchUpdated != null)
                onBatchUpdated(null);
        }

        private static Bitmap ExtractIconBitmapSafe(string src)
        {
            if (string.IsNullOrEmpty(src))
                return null;

            if (src.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                src.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    if (File.Exists(src))
                    {
                        using (Image img = Image.FromFile(src))
                        {
                            return new Bitmap(img, new Size(20, 20));
                        }
                    }
                }
                catch
                {
                }
                return null;
            }

            string path;
            int idx;
            PathHelper.ParseDisplayIcon(src, out path, out idx);
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                using (Icon ico = NativeMethods.TryExtractSmallIcon(path, idx))
                {
                    if (ico != null)
                        return ico.ToBitmap();
                }
            }
            return null;
        }

        // Synchronous full scan for CLI modes (--scan-summary, --export-*)
        public static List<SoftwareItem> ScanAll(ScanConfig config, Action<string> progressCallback, out ScanSummary summary)
        {
            Stopwatch sw = Stopwatch.StartNew();
            long coreMs;
            List<SoftwareItem> all = ScanFastCore(config, progressCallback, out coreMs);

            if (config.ComputeMissingSizes)
            {
                if (progressCallback != null)
                    progressCallback("正在多核并发计算安装目录占用空间...");

                List<SoftwareItem> sizeTargets = new List<SoftwareItem>();
                for (int i = 0; i < all.Count; i++)
                {
                    if (all[i].EstimatedSizeKB <= 0 && !string.IsNullOrEmpty(all[i].InstallLocation))
                        sizeTargets.Add(all[i]);
                }

                ParallelOptions opts = new ParallelOptions();
                opts.MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount);
                Parallel.ForEach(sizeTargets, opts, delegate(SoftwareItem item)
                {
                    if (PathHelper.IsSharedLandingDirectory(item.InstallLocation))
                    {
                        if (!string.IsNullOrEmpty(item.ExecutablePath) && File.Exists(item.ExecutablePath))
                        {
                            try { item.EstimatedSizeKB = new FileInfo(item.ExecutablePath).Length / 1024; }
                            catch { }
                        }
                    }
                    else if (!PathHelper.IsProtectedSystemDirectory(item.InstallLocation))
                    {
                        item.EstimatedSizeKB = PathHelper.CalculateDirectorySizeKB(item.InstallLocation, 6000);
                    }
                });
            }

            sw.Stop();
            summary = BuildSummary(all, sw.ElapsedMilliseconds);
            return all;
        }

        public static ScanSummary BuildSummary(List<SoftwareItem> items, long elapsedMs)
        {
            ScanSummary s = new ScanSummary();
            s.TotalCount = items.Count;
            s.ElapsedMs = elapsedMs;

            foreach (SoftwareItem item in items)
            {
                if (item.IsOrphaned)
                    s.OrphanedCount++;
                switch (item.Source)
                {
                    case SoftwareSource.DesktopRegistry:
                        s.DesktopCount++;
                        break;
                    case SoftwareSource.HiddenOrSystem:
                        s.HiddenSystemCount++;
                        break;
                    case SoftwareSource.MsiDatabase:
                        s.MsiDatabaseCount++;
                        break;
                    case SoftwareSource.StoreAppx:
                        s.StoreCount++;
                        break;
                    case SoftwareSource.PackageManager:
                        s.PackageManagerCount++;
                        break;
                    case SoftwareSource.PortableApp:
                        s.PortableCount++;
                        break;
                }
            }
            return s;
        }
    }
}
