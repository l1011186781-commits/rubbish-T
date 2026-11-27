using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Xml;
using Microsoft.Win32;

namespace OmniUninstaller
{
    internal static class AppxScanner
    {
        private class RawAppxEntry
        {
            public string PkgId;
            public string RegDisplay;
            public string RootFolder;
            public string OriginTag;
        }

        private const string UserPackagesKey = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";
        private const string AllUserAppsKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Appx\AppxAllUserStore\Applications";

        public static List<SoftwareItem> Scan(ScanConfig config)
        {
            List<RawAppxEntry> rawList = new List<RawAppxEntry>();
            HashSet<string> seenPkgIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> seenFamilies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // 1. Current user AppX packages
            try
            {
                using (RegistryKey hkcu = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64))
                using (RegistryKey pkgs = hkcu.OpenSubKey(UserPackagesKey, false))
                {
                    if (pkgs != null)
                    {
                        foreach (string pkgId in pkgs.GetSubKeyNames())
                        {
                            try
                            {
                                using (RegistryKey sub = pkgs.OpenSubKey(pkgId, false))
                                {
                                    if (sub == null) continue;
                                    rawList.Add(new RawAppxEntry
                                    {
                                        PkgId = pkgId,
                                        RegDisplay = GetStr(sub, "DisplayName"),
                                        RootFolder = GetStr(sub, "PackageRootFolder"),
                                        OriginTag = "当前用户 Store/AppX"
                                    });
                                    seenPkgIds.Add(pkgId);
                                    seenFamilies.Add(ExtractFamilyKey(pkgId));
                                }
                            }
                            catch
                            {
                            }
                        }
                    }
                }
            }
            catch
            {
            }

            // 2. All-user Store packages in HKLM (deduped by PackageFamily against current-user packages)
            try
            {
                using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey apps = hklm.OpenSubKey(AllUserAppsKey, false))
                {
                    if (apps != null)
                    {
                        foreach (string pkgId in apps.GetSubKeyNames())
                        {
                            if (seenPkgIds.Contains(pkgId))
                                continue;
                            string fam = ExtractFamilyKey(pkgId);
                            if (!string.IsNullOrEmpty(fam) && seenFamilies.Contains(fam))
                                continue;

                            try
                            {
                                using (RegistryKey sub = apps.OpenSubKey(pkgId, false))
                                {
                                    if (sub == null) continue;
                                    string path = GetStr(sub, "Path");
                                    string rootFolder = !string.IsNullOrEmpty(path) ? Path.GetDirectoryName(path) : "";
                                    if (!string.IsNullOrEmpty(rootFolder) &&
                                        string.Equals(Path.GetFileName(rootFolder), "AppxMetadata", StringComparison.OrdinalIgnoreCase))
                                    {
                                        rootFolder = Path.GetDirectoryName(rootFolder);
                                    }
                                    rawList.Add(new RawAppxEntry
                                    {
                                        PkgId = pkgId,
                                        RegDisplay = "",
                                        RootFolder = rootFolder,
                                        OriginTag = "全用户 Store/AppX"
                                    });
                                    seenPkgIds.Add(pkgId);
                                    if (!string.IsNullOrEmpty(fam))
                                        seenFamilies.Add(fam);
                                }
                            }
                            catch
                            {
                            }
                        }
                    }
                }
            }
            catch
            {
            }

            // Resolve XML manifests and SHLoadIndirectString across CPU cores in parallel
            ConcurrentBag<SoftwareItem> bag = new ConcurrentBag<SoftwareItem>();
            ParallelOptions opts = new ParallelOptions();
            opts.MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount);
            Parallel.ForEach(rawList, opts, delegate(RawAppxEntry entry)
            {
                SoftwareItem item = BuildAppxItem(entry.PkgId, entry.RegDisplay, entry.RootFolder, entry.OriginTag, config);
                if (item != null)
                    bag.Add(item);
            });

            return new List<SoftwareItem>(bag);
        }

        private static string ExtractFamilyKey(string pkgFullName)
        {
            if (string.IsNullOrEmpty(pkgFullName))
                return "";
            string[] parts = pkgFullName.Split('_');
            if (parts.Length >= 2)
                return parts[0] + "_" + parts[parts.Length - 1];
            return pkgFullName;
        }

        private static SoftwareItem BuildAppxItem(string pkgId, string regDisplay, string rootFolder, string originTag, ScanConfig config)
        {
            string identityName;
            string version;
            string arch;
            ParsePackageFullName(pkgId, out identityName, out version, out arch);

            string publisherDisplay = "";
            string manifestDisplay = "";
            string logoRelPath = "";
            bool isFramework = false;

            string normRoot = PathHelper.NormalizePath(rootFolder);
            if (!string.IsNullOrEmpty(normRoot) && Directory.Exists(normRoot))
            {
                string manifestPath = Path.Combine(normRoot, "AppxManifest.xml");
                if (File.Exists(manifestPath))
                {
                    ReadManifestMetadata(manifestPath, out manifestDisplay, out publisherDisplay, out logoRelPath, out isFramework);
                }
            }

            bool isSystemApp = isFramework ||
                (!string.IsNullOrEmpty(normRoot) && normRoot.IndexOf("\\Windows\\SystemApps\\", StringComparison.OrdinalIgnoreCase) >= 0) ||
                identityName.StartsWith("Microsoft.VCLibs", StringComparison.OrdinalIgnoreCase) ||
                identityName.StartsWith("Microsoft.NET.Native", StringComparison.OrdinalIgnoreCase) ||
                identityName.StartsWith("Microsoft.UI.Xaml", StringComparison.OrdinalIgnoreCase) ||
                identityName.StartsWith("Microsoft.WindowsAppRuntime", StringComparison.OrdinalIgnoreCase);

            if (isSystemApp && !config.IncludeStoreSystemApps)
                return null;

            string resolvedName = "";
            if (!string.IsNullOrEmpty(regDisplay))
                resolvedName = NativeMethods.ResolveIndirectString(regDisplay);

            if (string.IsNullOrEmpty(resolvedName) || resolvedName.StartsWith("@{", StringComparison.Ordinal) || resolvedName.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrEmpty(manifestDisplay) && !manifestDisplay.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase))
                    resolvedName = manifestDisplay;
                else
                    resolvedName = BeautifyIdentityName(identityName);
            }

            string resolvedPublisher = !string.IsNullOrEmpty(publisherDisplay)
                ? NativeMethods.ResolveIndirectString(publisherDisplay)
                : "";
            if (resolvedPublisher.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase) || resolvedPublisher.StartsWith("@{", StringComparison.Ordinal))
                resolvedPublisher = "";

            string iconPath = ResolveAppxLogo(normRoot, logoRelPath);

            SoftwareItem item = new SoftwareItem();
            item.Id = "APPX|" + pkgId;
            item.Name = resolvedName;
            item.Publisher = resolvedPublisher;
            item.Version = string.IsNullOrEmpty(arch) ? version : (version + " (" + arch + ")");
            item.InstallLocation = normRoot;
            item.PackageFullName = pkgId;
            item.DisplayIconPath = iconPath;
            item.UninstallCommand = string.Format("powershell.exe -NoProfile -ExecutionPolicy Bypass -Command \"Remove-AppxPackage -Package '{0}'\"", pkgId.Replace("'", "''"));
            item.RegistryKeyPath = "HKEY_CURRENT_USER\\" + UserPackagesKey + "\\" + pkgId;
            item.RegistryHiveLabel = "AppX/MSIX";
            item.IsHiddenOrSystem = isSystemApp;

            if (isFramework)
            {
                item.HiddenReason = "AppX 运行时框架";
                item.Source = SoftwareSource.HiddenOrSystem;
                item.SourceDetail = originTag + " · 运行时框架";
            }
            else if (isSystemApp)
            {
                item.HiddenReason = "Windows 内置 SystemApp";
                item.Source = SoftwareSource.HiddenOrSystem;
                item.SourceDetail = originTag + " · 系统内置";
            }
            else
            {
                item.Source = SoftwareSource.StoreAppx;
                item.SourceDetail = originTag;
            }

            if (!string.IsNullOrEmpty(normRoot) && Directory.Exists(normRoot))
            {
                try
                {
                    item.InstallDate = Directory.GetCreationTime(normRoot).ToString("yyyy-MM-dd");
                }
                catch
                {
                }
            }
            return item;
        }

        private static void ReadManifestMetadata(
            string manifestPath,
            out string displayName,
            out string publisherDisplayName,
            out string logoRelPath,
            out bool isFramework)
        {
            displayName = "";
            publisherDisplayName = "";
            logoRelPath = "";
            isFramework = false;

            try
            {
                XmlDocument doc = new XmlDocument();
                doc.XmlResolver = null;
                doc.Load(manifestPath);

                XmlNodeList props = doc.GetElementsByTagName("Properties");
                if (props.Count > 0)
                {
                    foreach (XmlNode child in props[0].ChildNodes)
                    {
                        if (string.Equals(child.LocalName, "DisplayName", StringComparison.OrdinalIgnoreCase))
                            displayName = child.InnerText.Trim();
                        else if (string.Equals(child.LocalName, "PublisherDisplayName", StringComparison.OrdinalIgnoreCase))
                            publisherDisplayName = child.InnerText.Trim();
                        else if (string.Equals(child.LocalName, "Logo", StringComparison.OrdinalIgnoreCase))
                            logoRelPath = child.InnerText.Trim();
                        else if (string.Equals(child.LocalName, "Framework", StringComparison.OrdinalIgnoreCase))
                            isFramework = string.Equals(child.InnerText.Trim(), "true", StringComparison.OrdinalIgnoreCase);
                    }
                }

                if (string.IsNullOrEmpty(logoRelPath))
                {
                    XmlNodeList visuals = doc.GetElementsByTagName("VisualElements");
                    if (visuals.Count == 0)
                        visuals = doc.GetElementsByTagName("uap:VisualElements");
                    if (visuals.Count > 0 && visuals[0].Attributes != null)
                    {
                        XmlAttribute attr = visuals[0].Attributes["Square44x44Logo"];
                        if (attr == null)
                            attr = visuals[0].Attributes["Square150x150Logo"];
                        if (attr != null)
                            logoRelPath = attr.Value;
                    }
                }
            }
            catch
            {
            }
        }

        private static string ResolveAppxLogo(string rootFolder, string relLogo)
        {
            if (string.IsNullOrEmpty(rootFolder) || string.IsNullOrEmpty(relLogo) || !Directory.Exists(rootFolder))
                return "";
            try
            {
                string combined = Path.Combine(rootFolder, relLogo.Replace('/', '\\'));
                if (File.Exists(combined))
                    return combined;

                string dir = Path.GetDirectoryName(combined);
                string stem = Path.GetFileNameWithoutExtension(combined);
                string ext = Path.GetExtension(combined);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                {
                    string[] matches = Directory.GetFiles(dir, stem + "*" + ext);
                    if (matches.Length > 0)
                        return matches[0];
                }
            }
            catch
            {
            }
            return "";
        }

        private static void ParsePackageFullName(string fullName, out string identityName, out string version, out string arch)
        {
            identityName = fullName;
            version = "";
            arch = "";
            if (string.IsNullOrEmpty(fullName))
                return;

            string[] parts = fullName.Split('_');
            if (parts.Length >= 3)
            {
                identityName = parts[0];
                version = parts[1];
                arch = parts[2];
            }
        }

        private static string BeautifyIdentityName(string identityName)
        {
            if (string.IsNullOrEmpty(identityName))
                return "";
            int dot = identityName.IndexOf('.');
            if (dot > 0 && dot < identityName.Length - 1)
            {
                // Strip numeric Store publisher prefixes like 28017CharlesMilette.TranslucentTB
                string prefix = identityName.Substring(0, dot);
                if (char.IsDigit(prefix[0]))
                    return identityName.Substring(dot + 1);
            }
            return identityName;
        }

        private static string GetStr(RegistryKey key, string name)
        {
            object val = key.GetValue(name);
            return val != null ? val.ToString() : "";
        }
    }
}
