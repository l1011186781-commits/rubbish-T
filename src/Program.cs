using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: AssemblyTitle("rubbish T")]
[assembly: AssemblyProduct("rubbish T")]
[assembly: AssemblyDescription("rubbish T — 软件全量卸载与电脑垃圾存储清理工具")]
[assembly: AssemblyVersion("2.0.0.0")]
[assembly: AssemblyFileVersion("2.0.0.0")]

namespace OmniUninstaller
{
    internal static class Program
    {
        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int dwProcessId);
        private const int ATTACH_PARENT_PROCESS = -1;

        [STAThread]
        private static void Main(string[] args)
        {
            if (args != null && args.Length > 0)
            {
                string mode = args[0].ToLowerInvariant();
                if (mode == "--elevated-clean" && args.Length > 1)
                {
                    RunElevatedClean(args[1]);
                    return;
                }
                if (mode == "--elevated-clean-junk" && args.Length > 1)
                {
                    RunElevatedCleanJunk(args[1]);
                    return;
                }
                if (mode == "--scan-summary" || mode == "--junk-summary")
                {
                    AttachConsole(ATTACH_PARENT_PROCESS);
                    RunCliMode(args);
                    return;
                }
            }

            bool smokeTest = args != null && args.Length > 0 &&
                string.Equals(args[0], "--smoke-test", StringComparison.OrdinalIgnoreCase);

            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
            {
                HandleFatalError(e.Exception, smokeTest);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
            {
                HandleFatalError(e.ExceptionObject as Exception, smokeTest);
            };

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                Application.Run(new MainForm(smokeTest));
            }
            catch (Exception ex)
            {
                HandleFatalError(ex, smokeTest);
            }
        }

        private static void HandleFatalError(Exception ex, bool smokeTest)
        {
            string msg = ex != null ? ex.ToString() : "Unknown fatal error";
            try
            {
                string logDir = ScanConfig.GetDataDirectory();
                if (!Directory.Exists(logDir))
                    Directory.CreateDirectory(logDir);
                File.WriteAllText(Path.Combine(logDir, "last_error.log"), msg, Encoding.UTF8);
            }
            catch
            {
            }

            if (smokeTest)
            {
                Environment.ExitCode = 99;
                Environment.Exit(99);
            }
            else
            {
                MessageBox.Show("程序发生未处理异常:\r\n\r\n" + msg, "rubbish T 错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static void RunCliMode(string[] args)
        {
            string mode = args[0].ToLowerInvariant();
            ScanConfig cfg = ScanConfig.Load();
            Console.OutputEncoding = Encoding.UTF8;

            if (mode == "--scan-summary")
            {
                ScanSummary summary;
                MasterScanner.ScanAll(cfg, null, out summary);
                string line = string.Format(
                    "Total={0}, Desktop={1}, HiddenSystem={2}, MsiDb={3}, StoreAppx={4}, PackageMgr={5}, Portable={6}, Orphaned={7}, ElapsedMs={8}",
                    summary.TotalCount, summary.DesktopCount, summary.HiddenSystemCount,
                    summary.MsiDatabaseCount, summary.StoreCount, summary.PackageManagerCount,
                    summary.PortableCount, summary.OrphanedCount, summary.ElapsedMs);
                Console.WriteLine(line);
                if (args.Length > 1)
                    File.WriteAllText(args[1], line + Environment.NewLine, Encoding.UTF8);
            }
            else if (mode == "--junk-summary")
            {
                long coreMs;
                List<SoftwareItem> apps = MasterScanner.ScanFastCore(cfg, null, out coreMs);
                JunkScanSummary jsum;
                JunkScanner.ScanAll(cfg, apps, null, out jsum);
                string line = string.Format(
                    "JunkTotal={0}, TotalBytes={1}, WinCache={2} ({3}), AppCache={4} ({5}), UselessFolders={6} ({7}), RegJunk={8}, LargeStorage={9} ({10}), ElapsedMs={11}",
                    jsum.TotalCount, JunkItem.FormatBytes(jsum.TotalBytes),
                    jsum.WindowsCacheCount, JunkItem.FormatBytes(jsum.WindowsCacheBytes),
                    jsum.AppCacheCount, JunkItem.FormatBytes(jsum.AppCacheBytes),
                    jsum.UselessFolderCount, JunkItem.FormatBytes(jsum.UselessFolderBytes),
                    jsum.RegistryJunkCount,
                    jsum.LargeStorageCount, JunkItem.FormatBytes(jsum.LargeStorageBytes),
                    jsum.ElapsedMs);
                Console.WriteLine(line);
                if (args.Length > 1)
                    File.WriteAllText(args[1], line + Environment.NewLine, Encoding.UTF8);
            }
        }

        private static void RunElevatedClean(string taskFilePath)
        {
            try
            {
                if (!File.Exists(taskFilePath))
                    return;
                JavaScriptSerializer ser = new JavaScriptSerializer();
                ElevatedCleanPayload payload = ser.Deserialize<ElevatedCleanPayload>(File.ReadAllText(taskFilePath, Encoding.UTF8));
                if (payload == null)
                    return;

                string backupPath;
                List<string> errors;
                List<LeftoverItem> stillDenied;
                LeftoverScanner.CleanLeftoversDirect(
                    payload.Items,
                    payload.SendToRecycleBin,
                    payload.BackupRegistry,
                    out backupPath,
                    out errors,
                    out stillDenied);

                foreach (LeftoverItem d in stillDenied)
                    errors.Add("即使在管理员权限下仍无法删除（可能受系统保护或正在使用）: " + d.Path);

                payload.BackupFilePath = backupPath;
                payload.Errors = errors;
                File.WriteAllText(taskFilePath, ser.Serialize(payload), Encoding.UTF8);
            }
            catch
            {
            }
        }

        private static void RunElevatedCleanJunk(string taskFilePath)
        {
            try
            {
                if (!File.Exists(taskFilePath))
                    return;
                JavaScriptSerializer ser = new JavaScriptSerializer();
                ElevatedJunkPayload payload = ser.Deserialize<ElevatedJunkPayload>(File.ReadAllText(taskFilePath, Encoding.UTF8));
                if (payload == null)
                    return;

                List<JunkItem> stillDenied;
                JunkCleanResult res = JunkCleaner.CleanItemsDirect(
                    payload.Items,
                    payload.MoveUserItemsToRecycleBin,
                    IntPtr.Zero,
                    out stillDenied);

                foreach (JunkItem d in stillDenied)
                    res.Errors.Add("即使在管理员权限下仍无法清理（文件正被系统占用）: " + d.Path);

                payload.Result = res;
                File.WriteAllText(taskFilePath, ser.Serialize(payload), Encoding.UTF8);
            }
            catch
            {
            }
        }
    }
}
