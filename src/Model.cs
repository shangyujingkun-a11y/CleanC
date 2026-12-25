// CleanC Model.cs -- plain data types shared by engine and UI.
using System;
using System.Collections.Generic;

namespace CleanC
{
    public class Rule
    {
        public string Id = "";
        public string Category = "system";
        public string Type = "";
        public string Path = "";
        public string Filter = "";
        public string Desc = "";
        public string Detail = "";
        public string Risk = "safe";
        public string Pattern = "";
        public List<string> Paths = null;   // null when the json has no "paths"
        public bool Recurse = false;
        public bool AllowJunction = false;
        public bool AllowOtherDrives = false;
        public bool Enabled = true;
        public bool DefaultCheck = true;
        public bool ResetBase = false;
        public bool HasKeep = false;
        public int Keep = 1;
        public Dictionary<string, object> Raw = null;
    }

    public class Catalog
    {
        public List<Rule> Rules = new List<Rule>();
        public List<Dictionary<string, object>> Categories = new List<Dictionary<string, object>>();
    }

    public class ShaderItem
    {
        public string Id = "";
        public string Name = "";
        public string Desc = "";
        public string Detail = "";
        public string Type = "clear";
        public string Path = "";
        public string Filter = "";
        public string Group = "game";
        public List<string> Paths = null;
        public bool Recurse = false;
        public bool AllowJunction = false;
        public bool AllowOtherDrives = false;
        public bool Migratable = false;
        public bool Enabled = true;
    }

    public class MigrateItem
    {
        public string Id = "";
        public string Desc = "";
        public string Path = "";
        public string Name = "";
    }

    public class AppMigrateEntry
    {
        public string Id = "";
        public string Desc = "";
        public string Path = "";
        public string Name = "";
        public bool Exists = false;
        public bool IsLink = false;
        public string Target = "";
        public double MB = -1.0;
    }

    public class Profile
    {
        public string Id = "";
        public string Name = "";
        public List<string> Match = new List<string>();
        public List<string> Exe = new List<string>();
        public List<string> NotMatch = new List<string>();
        public List<string> DetectPaths = new List<string>();
        public List<string> ChromiumRoots = new List<string>();
        public List<string> ChromiumSkip = new List<string>();
        public List<Dictionary<string, object>> ExtraClean = new List<Dictionary<string, object>>();
        public Dictionary<string, object> Raw = null;
    }

    public class TargetInfo
    {
        public string Path = "";
        public bool Ok = false;
        public string Reason = "";
    }

    public class MeasureResult
    {
        public double MB = 0;
        public bool Known = false;
    }

    public class CleanResult
    {
        public double Freed = 0;
        public int Locked = 0;
    }

    public class RuleResult
    {
        public string Label = "";
        public double FreedMB = 0;
        public int Locked = 0;
        public int Skipped = 0;
        public string Note = "";
    }

    public class MoveResult
    {
        public string Label = "";
        public string Source = "";
        public string Target = "";
        public string Status = "skipped";
        public string Message = "";
        public double MB = 0;
    }

    public class LinkState
    {
        public bool Exists = false;
        public bool IsLink = false;
        public string Target = "";
        public double MB = 0;
    }

    public class InstallMigrationInfo
    {
        public bool IsMigrated = false;
        public bool IsLink = false;
        public bool OnOtherDrive = false;
        public bool CanMigrate = false;
        public string Source = "";
        public string Target = "";
    }

    public class SoftwareApp
    {
        public string Id = "";
        public string Name = "";
        public string Version = "";
        public string Publisher = "";
        public string InstallLocation = "";
        public string IconPath = "";
        public int IconIndex = 0;
        public string UninstallString = "";
        public string QuietUninstallString = "";
        public string InstallDate = "";
        public double SizeMB = 0;
        public string Source = "registry";
        public string RegistryHive = "";
        public string RegistryKeyPath = "";
        public Profile Profile = null;
    }

    public class LeftoverItem
    {
        public string Kind = "dir";
        public string Path = "";
        public string Note = "";
        public double MB = 0;
        public bool IsRegistry = false;
        public bool IsLink = false;
        public bool Checked = true;
    }

    // State captured right before an uninstall so leftovers can be judged by diff instead of rules only.
    public class UninstallSnapshot
    {
        public string AppName = "";
        public string AppId = "";
        public DateTime Taken;
        public string RegBackup = "";
        public string SnapshotFile = "";
        public Dictionary<string, string> RegBefore = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public List<string> Roots = new List<string>();
        public Dictionary<string, List<string>> RootChildrenBefore = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
    }

    public class GenericInfo
    {
        public List<string> Dirs = new List<string>();
        public List<Rule> CleanRules = new List<Rule>();
        public List<MigrateItem> MigrateDirs = new List<MigrateItem>();
    }

    public class AppState
    {
        public List<Rule> Rules = new List<Rule>();
        public List<MigrateItem> Migrate = new List<MigrateItem>();
        public bool Generic = false;
        public List<string> Dirs = new List<string>();
    }

    public class DriveEntry
    {
        public string Drive = "";
        public string Label = "";
        public double TotalGB = 0;
        public double FreeGB = 0;
    }

    /// <summary>One third-party (OEM) driver package as shown on the driver packages page.</summary>
    public class DriverPackage
    {
        public string PublishedName = "";   // oem48.inf
        public string OriginalName = "";    // amd3dvcache.inf
        public string Provider = "";
        public string ClassName = "";
        public string ClassGuid = "";
        public string ExtensionId = "";
        public string RawVersion = "";      // "12/12/2024 1.0.0.10"
        public string Version = "";
        public string Date = "";
        public long DateTicks = 0;
        public string Signer = "";
        public string CatalogAttr = "";
        public string WhcpVersion = "";
        public long SizeBytes = 0;
        public string Folder = "";          // DriverStore\FileRepository package folder
        public List<string> Devices = new List<string>();
        public int StartedDevices = 0;
        public bool InUse = false;          // at least one device node is bound to the package
        public bool IsOld = false;          // newer package with the same OriginalName exists
        public bool Blocked = false;        // boot-critical class, never deletable here
    }
}
