using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace OmniUninstaller
{
    internal static class UninstallService
    {
        private const uint TH32CS_SNAPPROCESS = 0x00000002;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct PROCESSENTRY32
        {
            public uint dwSize;
            public uint cntUsage;
            public uint th32ProcessID;
            public IntPtr th32DefaultHeapID;
            public uint th32ModuleID;
            public uint cntThreads;
            public uint th32ParentProcessID;
            public int pcPriClassBase;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szExeFile;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool Process32First(IntPtr hSnapshot, ref PROCESSENTRY32 lppe);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool Process32Next(IntPtr hSnapshot, ref PROCESSENTRY32 lppe);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        public static bool IsUninstallerMissing(SoftwareItem item)
        {
            if (item == null) return true;
            if (item.Source == SoftwareSource.StoreAppx) return false;
            string cmd = !string.IsNullOrWhiteSpace(item.UninstallCommand) ? item.UninstallCommand : item.QuietUninstallCommand;
            if (string.IsNullOrWhiteSpace(cmd)) return true;
            if (cmd.StartsWith("steam://", StringComparison.OrdinalIgnoreCase) ||
                cmd.StartsWith("ms-windows-store:", StringComparison.OrdinalIgnoreCase))
                return false;

            string exe = PathHelper.ExtractExecutablePath(cmd);
            if (string.IsNullOrEmpty(exe) || PathHelper.IsGenericSystemLauncher(exe))
                return false;
            string norm = PathHelper.NormalizePath(exe);
            return norm.Length > 3 && norm[1] == ':' && !File.Exists(norm);
        }

        public static bool ExecuteNativeUninstall(SoftwareItem item, bool silent, out string message)
        {
            message = "";
            if (item == null)
            {
                message = "未选择任何软件。";
                return false;
            }

            if (item.Source == SoftwareSource.StoreAppx || (!string.IsNullOrEmpty(item.PackageFullName) && item.Id.StartsWith("APPX|", StringComparison.Ordinal)))
            {
                return ExecuteAppxUninstall(item.PackageFullName, out message);
            }

            string cmd = "";
            if (silent && !string.IsNullOrEmpty(item.QuietUninstallCommand))
                cmd = item.QuietUninstallCommand;
            else if (!string.IsNullOrEmpty(item.UninstallCommand))
                cmd = item.UninstallCommand;
            else if (!string.IsNullOrEmpty(item.QuietUninstallCommand))
                cmd = item.QuietUninstallCommand;

            if (string.IsNullOrWhiteSpace(cmd))
            {
                message = "该软件没有提供原生卸载命令，您可以使用“强力清理”功能将其移至回收站并清理痕迹。";
                return false;
            }

            cmd = cmd.Trim();

            if (cmd.StartsWith("steam://", StringComparison.OrdinalIgnoreCase) ||
                cmd.StartsWith("ms-windows-store:", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    Process.Start(new ProcessStartInfo(cmd) { UseShellExecute = true });
                    message = "已触发外部平台卸载请求: " + cmd;
                    return true;
                }
                catch (Exception ex)
                {
                    message = "触发平台卸载失败: " + ex.Message;
                    return false;
                }
            }

            string exe;
            string args;
            if (!PathHelper.SplitCommandLine(cmd, out exe, out args))
            {
                message = "无法解析卸载命令: " + cmd;
                return false;
            }

            string exeName = Path.GetFileName(exe).ToLowerInvariant();
            if (exeName == "msiexec.exe" || exeName == "msiexec")
            {
                args = Regex.Replace(args, @"(^|\s)/[Ii](?=[\s\{])", "$1/X");
                if (silent && args.IndexOf("/q", StringComparison.OrdinalIgnoreCase) < 0)
                    args = args + " /qn /norestart";
            }

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = exe;
                psi.Arguments = args;
                psi.UseShellExecute = true;

                if (File.Exists(exe))
                {
                    string dir = Path.GetDirectoryName(exe);
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                        psi.WorkingDirectory = dir;
                }

                using (Process proc = Process.Start(psi))
                {
                    if (proc == null)
                    {
                        message = "未能启动卸载进程。";
                        return false;
                    }

                    int rootPid = 0;
                    try { rootPid = proc.Id; } catch { }

                    HashSet<int> trackedPids = new HashSet<int>();
                    if (rootPid > 0) trackedPids.Add(rootPid);

                    Stopwatch sw = Stopwatch.StartNew();
                    while (!proc.HasExited)
                    {
                        CollectChildPids(trackedPids);
                        Thread.Sleep(200);
                    }

                    int code = proc.ExitCode;

                    // Wait for self-deleting NSIS/InnoSetup child uninstaller processes (e.g. _iu14D2N.tmp / Au_.exe)
                    if (rootPid > 0)
                    {
                        DateTime childWaitEnd = DateTime.Now.AddMinutes(10);
                        while (DateTime.Now < childWaitEnd)
                        {
                            CollectChildPids(trackedPids);
                            int runningChildren = CountActiveTrackedOtherThan(trackedPids, rootPid);
                            if (runningChildren == 0)
                            {
                                // Brief grace check in case a child just spawned right as parent exited
                                if (sw.ElapsedMilliseconds < 2500)
                                {
                                    Thread.Sleep(350);
                                    CollectChildPids(trackedPids);
                                    runningChildren = CountActiveTrackedOtherThan(trackedPids, rootPid);
                                }
                                if (runningChildren == 0)
                                    break;
                            }
                            Thread.Sleep(300);
                        }
                    }

                    if (code == 0 || code == 3010)
                    {
                        message = code == 3010
                            ? "卸载已完成（部分文件可能需要重启电脑后生效）。"
                            : "卸载程序已执行完成。";
                        return true;
                    }
                    message = string.Format("卸载程序已退出，退出代码: {0}（如用户取消了卸载向导属于正常现象）。", code);
                    return code == 1602;
                }
            }
            catch (System.ComponentModel.Win32Exception wex)
            {
                message = "启动卸载程序失败 (" + wex.NativeErrorCode + "): " + wex.Message;
                return false;
            }
            catch (Exception ex)
            {
                message = "执行卸载时出错: " + ex.Message;
                return false;
            }
        }

        private static void CollectChildPids(HashSet<int> tracked)
        {
            IntPtr snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
            if (snap == IntPtr.Zero || snap == new IntPtr(-1))
                return;
            try
            {
                PROCESSENTRY32 pe = new PROCESSENTRY32();
                pe.dwSize = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32));
                if (Process32First(snap, ref pe))
                {
                    bool added;
                    List<KeyValuePair<int, int>> pairs = new List<KeyValuePair<int, int>>();
                    do
                    {
                        pairs.Add(new KeyValuePair<int, int>((int)pe.th32ProcessID, (int)pe.th32ParentProcessID));
                    }
                    while (Process32Next(snap, ref pe));

                    do
                    {
                        added = false;
                        for (int i = 0; i < pairs.Count; i++)
                        {
                            if (tracked.Contains(pairs[i].Value) && !tracked.Contains(pairs[i].Key))
                            {
                                tracked.Add(pairs[i].Key);
                                added = true;
                            }
                        }
                    }
                    while (added);
                }
            }
            catch
            {
            }
            finally
            {
                CloseHandle(snap);
            }
        }

        private static int CountActiveTrackedOtherThan(HashSet<int> tracked, int rootPid)
        {
            int count = 0;
            foreach (int pid in tracked)
            {
                if (pid == rootPid) continue;
                try
                {
                    using (Process p = Process.GetProcessById(pid))
                    {
                        if (!p.HasExited)
                            count++;
                    }
                }
                catch
                {
                }
            }
            return count;
        }

        private static bool ExecuteAppxUninstall(string packageFullName, out string message)
        {
            message = "";
            if (string.IsNullOrEmpty(packageFullName))
            {
                message = "缺少 AppX 包全名。";
                return false;
            }

            try
            {
                string escaped = packageFullName.Replace("'", "''");
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "powershell.exe";
                psi.Arguments = string.Format("-NoProfile -ExecutionPolicy Bypass -Command \"Remove-AppxPackage -Package '{0}'\"", escaped);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;

                using (Process p = Process.Start(psi))
                {
                    if (p == null)
                    {
                        message = "无法启动 PowerShell 执行卸载。";
                        return false;
                    }
                    string stderr = p.StandardError.ReadToEnd();
                    p.WaitForExit();
                    if (p.ExitCode == 0)
                    {
                        message = "Store / MSIX 应用已卸载。";
                        return true;
                    }
                    message = "Store 应用卸载失败: " + (string.IsNullOrWhiteSpace(stderr) ? ("退出代码 " + p.ExitCode) : stderr.Trim());
                    return false;
                }
            }
            catch (Exception ex)
            {
                message = "卸载 Store 应用出错: " + ex.Message;
                return false;
            }
        }

        public static void OpenInstallFolder(SoftwareItem item)
        {
            if (item == null)
                return;

            string target = item.InstallLocation;
            if (string.IsNullOrEmpty(target) || !Directory.Exists(target))
            {
                if (!string.IsNullOrEmpty(item.ExecutablePath) && File.Exists(item.ExecutablePath))
                    target = Path.GetDirectoryName(item.ExecutablePath);
            }
            if (!string.IsNullOrEmpty(target) && Directory.Exists(target))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + target + "\"") { UseShellExecute = true });
            }
        }

        public static bool OpenRegistryKey(string fullRegistryPath, out string error)
        {
            error = "";
            if (string.IsNullOrEmpty(fullRegistryPath))
            {
                error = "该条目没有对应的注册表路径。";
                return false;
            }

            try
            {
                using (RegistryKey applets = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Applets\Regedit"))
                {
                    if (applets != null)
                        applets.SetValue("LastKey", fullRegistryPath);
                }
                Process.Start(new ProcessStartInfo("regedit.exe") { UseShellExecute = true });
                return true;
            }
            catch (Exception ex)
            {
                error = "无法打开注册表编辑器: " + ex.Message;
                return false;
            }
        }
    }
}
