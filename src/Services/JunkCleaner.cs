using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.VisualBasic.FileIO;

namespace OmniUninstaller
{
    internal class ElevatedJunkPayload
    {
        public List<JunkItem> Items { get; set; }
        public bool MoveUserItemsToRecycleBin { get; set; }
        public JunkCleanResult Result { get; set; }

        public ElevatedJunkPayload()
        {
            Items = new List<JunkItem>();
            Result = new JunkCleanResult();
        }
    }

    internal static class JunkCleaner
    {
        public static JunkCleanResult CleanItems(
            List<JunkItem> items,
            bool moveUserItemsToRecycleBin,
            IntPtr ownerHwnd,
            Action<int, int, string> progressCallback = null)
        {
            List<JunkItem> denied;
            JunkCleanResult res = CleanItemsDirect(items, moveUserItemsToRecycleBin, ownerHwnd, out denied, progressCallback);

            if (denied.Count > 0 && !LeftoverScanner.IsRunningAsAdmin())
            {
                JunkCleanResult elevRes = RunElevatedCleanHelper(denied, moveUserItemsToRecycleBin);
                if (elevRes != null)
                {
                    res.DeletedItemsCount += elevRes.DeletedItemsCount;
                    res.DeletedFilesCount += elevRes.DeletedFilesCount;
                    res.FreedBytes += elevRes.FreedBytes;
                    res.SkippedLockedCount += elevRes.SkippedLockedCount;
                    if (elevRes.Errors != null)
                        res.Errors.AddRange(elevRes.Errors);
                }
            }
            else if (denied.Count > 0)
            {
                foreach (JunkItem d in denied)
                    res.Errors.Add("权限不足（系统受保护或文件正被占用）: " + d.Path);
            }

            return res;
        }

        public static JunkCleanResult CleanItemsDirect(
            List<JunkItem> items,
            bool moveUserItemsToRecycleBin,
            IntPtr ownerHwnd,
            out List<JunkItem> accessDeniedItems,
            Action<int, int, string> progressCallback = null)
        {
            JunkCleanResult res = new JunkCleanResult();
            accessDeniedItems = new List<JunkItem>();
            if (items == null || items.Count == 0)
                return res;

            // Back up any registry keys before deleting registry junk items
            List<string> regKeysToBackup = new List<string>();
            HashSet<string> regSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int totalChecked = 0;
            foreach (JunkItem it in items)
            {
                if (it != null && it.Checked)
                {
                    totalChecked++;
                    if (it.IsRegistry && !string.IsNullOrEmpty(it.Path) && regSeen.Add(it.Path))
                        regKeysToBackup.Add(it.Path);
                }
            }
            if (regKeysToBackup.Count > 0)
                LeftoverScanner.BackupRegistryKeys(regKeysToBackup);

            Stopwatch throttleSw = Stopwatch.StartNew();
            long lastNotifyMs = -1000;
            int processedIdx = 0;

            foreach (JunkItem it in items)
            {
                if (it == null || !it.Checked)
                    continue;

                processedIdx++;
                if (progressCallback != null)
                {
                    long elapsed = throttleSw.ElapsedMilliseconds;
                    if (elapsed - lastNotifyMs >= 100 || processedIdx == totalChecked)
                    {
                        lastNotifyMs = elapsed;
                        progressCallback(processedIdx, totalChecked, it.Name);
                    }
                }

                try
                {
                    if (it.IsRegistry)
                    {
                        CleanRegistryJunkItem(it, res, accessDeniedItems);
                        continue;
                    }

                    if (it.IsRecycleBin)
                    {
                        int hr;
                        if (NativeMethods.TryEmptyRecycleBin(ownerHwnd, out hr))
                        {
                            res.DeletedItemsCount++;
                            res.DeletedFilesCount += Math.Max(1, it.FileCount);
                            res.FreedBytes += it.SizeBytes;
                        }
                        else
                        {
                            res.Errors.Add(string.Format("清空回收站未能完全完成 (HRESULT=0x{0:X8})", hr));
                        }
                        continue;
                    }

                    if (it.WildcardMatch)
                    {
                        CleanWildcardFiles(it, res, accessDeniedItems);
                        continue;
                    }

                    if (it.IsDirectory)
                    {
                        List<string> dirBatch = new List<string>();
                        if (!string.IsNullOrEmpty(it.Path)) dirBatch.Add(it.Path);
                        if (it.AdditionalPaths != null)
                        {
                            foreach (string ap in it.AdditionalPaths)
                            {
                                if (!string.IsNullOrEmpty(ap)) dirBatch.Add(ap);
                            }
                        }

                        bool anyItemProcessed = false;
                        int totalRemovedFiles = 0;
                        long totalFreedBytes = 0;
                        int totalSkipped = 0;
                        bool anyDenied = false;

                        foreach (string targetDir in dirBatch)
                        {
                            if (!Directory.Exists(targetDir) || PathHelper.IsReparsePoint(targetDir))
                                continue;

                            bool canClean = !PathHelper.IsProtectedSystemDirectory(targetDir) ||
                                            PathHelper.IsWhitelistedWindowsCacheDirectory(targetDir);
                            if (!canClean)
                            {
                                res.Errors.Add("安全拦截受保护系统目录: " + targetDir);
                                continue;
                            }

                            bool useDirectPurge = (it.Category == JunkCategory.WindowsCache) ||
                                                  (it.Category == JunkCategory.AppAndBrowserCache && it.Risk == JunkRiskLevel.Safe);

                            if (useDirectPurge)
                            {
                                int rf = 0;
                                long fb = 0;
                                int sk = 0;
                                bool hd = false;
                                DeleteDirectoryContentsGracefully(targetDir, false, ref rf, ref fb, ref sk, ref hd);
                                totalRemovedFiles += rf;
                                totalFreedBytes += fb;
                                totalSkipped += sk;
                                if (hd && !LeftoverScanner.IsRunningAsAdmin() && rf == 0)
                                    anyDenied = true;
                                if (rf > 0 || it.FileCount == 0)
                                    anyItemProcessed = true;
                            }
                            else
                            {
                                // UselessFolders / Orphan directories
                                if (moveUserItemsToRecycleBin && !it.RequiresAdmin)
                                {
                                    try
                                    {
                                        // Avoid redundant directory re-walk when size was already measured during scan
                                        int dummyF = dirBatch.Count == 1 ? Math.Max(1, it.FileCount) : 1;
                                        long dirBytes = dirBatch.Count == 1 ? it.SizeBytes : 0;
                                        if (dirBytes <= 0 && dirBatch.Count > 1)
                                        {
                                            int dummyD;
                                            DateTime dt;
                                            PathHelper.CalculateDirectoryStatsRaw(targetDir, 1500, out dummyF, out dummyD, out dirBytes, out dt);
                                        }
                                        FileSystem.DeleteDirectory(targetDir, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                                        anyItemProcessed = true;
                                        totalRemovedFiles += Math.Max(1, dummyF);
                                        totalFreedBytes += dirBytes;
                                    }
                                    catch (UnauthorizedAccessException)
                                    {
                                        if (!LeftoverScanner.IsRunningAsAdmin())
                                            anyDenied = true;
                                        else
                                            res.Errors.Add("无权限移除目录: " + targetDir);
                                    }
                                }
                                else
                                {
                                    int rf = 0;
                                    long fb = 0;
                                    int sk = 0;
                                    bool hd = false;
                                    DeleteDirectoryContentsGracefully(targetDir, true, ref rf, ref fb, ref sk, ref hd);
                                    totalRemovedFiles += rf;
                                    totalFreedBytes += fb;
                                    totalSkipped += sk;
                                    if (!Directory.Exists(targetDir) || rf > 0)
                                        anyItemProcessed = true;
                                    if (hd && !LeftoverScanner.IsRunningAsAdmin() && Directory.Exists(targetDir))
                                        anyDenied = true;
                                }
                            }
                        }

                        if (anyItemProcessed)
                            res.DeletedItemsCount++;
                        res.DeletedFilesCount += totalRemovedFiles;
                        res.FreedBytes += totalFreedBytes;
                        res.SkippedLockedCount += totalSkipped;
                        if (anyDenied)
                            accessDeniedItems.Add(it);
                    }
                    else
                    {
                        if (!File.Exists(it.Path))
                            continue;

                        long fsz = new FileInfo(it.Path).Length;
                        try
                        {
                            if (moveUserItemsToRecycleBin && !it.RequiresAdmin)
                                FileSystem.DeleteFile(it.Path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                            else
                                File.Delete(it.Path);

                            res.DeletedItemsCount++;
                            res.DeletedFilesCount++;
                            res.FreedBytes += fsz;
                        }
                        catch (UnauthorizedAccessException)
                        {
                            if (!LeftoverScanner.IsRunningAsAdmin())
                                accessDeniedItems.Add(it);
                            else
                                res.Errors.Add("无权限删除文件: " + it.Path);
                        }
                        catch (IOException)
                        {
                            res.SkippedLockedCount++;
                        }
                    }
                }
                catch (UnauthorizedAccessException)
                {
                    if (!LeftoverScanner.IsRunningAsAdmin())
                        accessDeniedItems.Add(it);
                    else
                        res.Errors.Add("权限拒绝: " + it.Path);
                }
                catch (Exception ex)
                {
                    res.Errors.Add(string.Format("清理 [{0}] 失败: {1}", it.Name, ex.Message));
                }
            }

            return res;
        }

        private static void CleanWildcardFiles(JunkItem it, JunkCleanResult res, List<JunkItem> deniedList)
        {
            if (!Directory.Exists(it.Path) || string.IsNullOrEmpty(it.FilePattern))
                return;

            int removed = 0;
            long freed = 0;
            int skipped = 0;
            bool hadDenied = false;

            string[] pats = it.FilePattern.Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string pat in pats)
            {
                try
                {
                    foreach (string f in Directory.GetFiles(it.Path, pat.Trim()))
                    {
                        try
                        {
                            long len = new FileInfo(f).Length;
                            File.Delete(f);
                            removed++;
                            freed += len;
                        }
                        catch (UnauthorizedAccessException)
                        {
                            hadDenied = true;
                            skipped++;
                        }
                        catch (IOException)
                        {
                            skipped++;
                        }
                    }
                }
                catch { }
            }

            if (removed > 0)
                res.DeletedItemsCount++;
            res.DeletedFilesCount += removed;
            res.FreedBytes += freed;
            res.SkippedLockedCount += skipped;
            if (hadDenied && removed == 0 && !LeftoverScanner.IsRunningAsAdmin())
                deniedList.Add(it);
        }

        private static void DeleteDirectoryContentsGracefully(
            string dirPath,
            bool removeRootWhenEmpty,
            ref int removedFiles,
            ref long freedBytes,
            ref int skippedLocked,
            ref bool hadDenied)
        {
            if (string.IsNullOrEmpty(dirPath))
                return;

            List<PathHelper.FastFileEntry> files;
            List<string> subDirs;
            bool isReparse;
            if (!PathHelper.EnumerateImmediateEntriesFast(dirPath, out files, out subDirs, out isReparse))
            {
                if (!isReparse && Directory.Exists(dirPath))
                    hadDenied = true;
                return;
            }

            try
            {
                for (int i = 0; i < files.Count; i++)
                {
                    PathHelper.FastFileEntry fe = files[i];
                    try
                    {
                        if (PathHelper.IsReadOnlyAttribute(fe.Attributes))
                            File.SetAttributes(fe.FullPath, File.GetAttributes(fe.FullPath) & ~FileAttributes.ReadOnly);
                        File.Delete(fe.FullPath);
                        removedFiles++;
                        freedBytes += fe.SizeBytes;
                    }
                    catch (UnauthorizedAccessException)
                    {
                        hadDenied = true;
                        skippedLocked++;
                    }
                    catch (IOException)
                    {
                        skippedLocked++;
                    }
                    catch
                    {
                        skippedLocked++;
                    }
                }

                for (int i = 0; i < subDirs.Count; i++)
                {
                    DeleteDirectoryContentsGracefully(subDirs[i], true, ref removedFiles, ref freedBytes, ref skippedLocked, ref hadDenied);
                }

                if (removeRootWhenEmpty)
                {
                    if (Directory.GetFiles(dirPath).Length == 0 && Directory.GetDirectories(dirPath).Length == 0)
                        Directory.Delete(dirPath, false);
                }
            }
            catch (UnauthorizedAccessException)
            {
                hadDenied = true;
            }
            catch
            {
            }
        }

        private static JunkCleanResult RunElevatedCleanHelper(List<JunkItem> deniedItems, bool moveUserItemsToRecycleBin)
        {
            string taskDir = ScanConfig.GetDataDirectory();
            string taskFile = Path.Combine(taskDir, "elevated_junk_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                if (!Directory.Exists(taskDir))
                    Directory.CreateDirectory(taskDir);

                ElevatedJunkPayload payload = new ElevatedJunkPayload();
                payload.Items = deniedItems;
                payload.MoveUserItemsToRecycleBin = moveUserItemsToRecycleBin;

                JavaScriptSerializer ser = new JavaScriptSerializer();
                File.WriteAllText(taskFile, ser.Serialize(payload), Encoding.UTF8);

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = System.Windows.Forms.Application.ExecutablePath;
                psi.Arguments = "--elevated-clean-junk \"" + taskFile + "\"";
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                psi.WindowStyle = ProcessWindowStyle.Hidden;

                using (Process proc = Process.Start(psi))
                {
                    if (proc == null)
                        return null;
                    proc.WaitForExit();
                }

                if (File.Exists(taskFile))
                {
                    ElevatedJunkPayload back = ser.Deserialize<ElevatedJunkPayload>(File.ReadAllText(taskFile, Encoding.UTF8));
                    if (back != null)
                        return back.Result;
                }
            }
            catch (System.ComponentModel.Win32Exception)
            {
                JunkCleanResult cancelRes = new JunkCleanResult();
                cancelRes.Errors.Add("已取消管理员授权，部分系统级缓存或目录未能移除。");
                return cancelRes;
            }
            catch (Exception ex)
            {
                JunkCleanResult errRes = new JunkCleanResult();
                errRes.Errors.Add("提权垃圾清理失败: " + ex.Message);
                return errRes;
            }
            finally
            {
                try
                {
                    if (File.Exists(taskFile))
                        File.Delete(taskFile);
                }
                catch { }
            }
            return null;
        }

        private static void CleanRegistryJunkItem(JunkItem it, JunkCleanResult res, List<JunkItem> deniedList)
        {
            if (string.IsNullOrEmpty(it.Path))
                return;

            // Grouped values under one parent registry key (e.g. MuiCache, Compatibility Assistant Store)
            if (!string.IsNullOrEmpty(it.RegistryValueName))
            {
                List<string> values = new List<string>();
                values.Add(it.RegistryValueName);
                if (it.AdditionalPaths != null)
                {
                    foreach (string v in it.AdditionalPaths)
                    {
                        if (!string.IsNullOrEmpty(v))
                            values.Add(v);
                    }
                }

                int removed = 0;
                bool anyDenied = false;
                string lastErr = "";
                foreach (string valName in values)
                {
                    string err;
                    bool denied;
                    if (LeftoverScanner.DeleteRegistryValue(it.Path, valName, out err, out denied))
                    {
                        removed++;
                    }
                    else
                    {
                        if (denied) anyDenied = true;
                        if (!string.IsNullOrEmpty(err)) lastErr = err;
                    }
                }

                if (removed > 0)
                {
                    res.DeletedItemsCount++;
                    res.DeletedFilesCount += removed;
                }
                if (anyDenied && removed == 0 && !LeftoverScanner.IsRunningAsAdmin())
                    deniedList.Add(it);
                else if (removed == 0 && !string.IsNullOrEmpty(lastErr))
                    res.Errors.Add(lastErr);
                return;
            }

            // Entire orphaned registry subkey
            string kErr;
            bool kDenied;
            if (LeftoverScanner.DeleteRegistryKey(it.Path, out kErr, out kDenied))
            {
                res.DeletedItemsCount++;
                res.DeletedFilesCount += Math.Max(1, it.FileCount);
            }
            else if (kDenied && !LeftoverScanner.IsRunningAsAdmin())
            {
                deniedList.Add(it);
            }
            else if (!string.IsNullOrEmpty(kErr))
            {
                res.Errors.Add(kErr);
            }
        }
    }
}
