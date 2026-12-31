namespace Burnish.Core
{
    public enum InstallKind { Desktop, StoreApp, Sideloaded }

    /// <summary>The kind of installer that put an app here. An update has to be of the same kind.</summary>
    public enum SetupKind { Other, Msi, Inno, Burn }

    /// <summary>One app found on this PC, as Windows describes it.</summary>
    public sealed class InstalledApp
    {
        public string Name = "";
        public string Publisher = "";
        /// <summary>The version in Windows' own list of installed apps.</summary>
        public string ListedVersion;
        /// <summary>The version written in the program file, when it can be found.</summary>
        public string FileVersion;
        /// <summary>The registry key's name: often a product code such as {GUID} or "7-Zip".</summary>
        public string ProductCode;
        public string UpgradeCode;
        /// <summary>For Windows app packages.</summary>
        public string FamilyName;
        public string ProgramPath;
        /// <summary>The copy Windows Installer keeps of the installer this app came with.</summary>
        public string PackagePath;
        /// <summary>The folder it is in, when Windows' list says so.</summary>
        public string Folder;
        /// <summary>Where the app's icon is: a program, an .ico file or a picture.</summary>
        public string IconPath;
        public int IconIndex;
        public InstallKind Kind;
        public SetupKind Setup;
        /// <summary>Installed for everyone on this PC, or for this person only.</summary>
        public bool ForEveryone;
        /// <summary>x64, x86 or arm64; null when nothing says which.</summary>
        public string Chip;

        public string Version => string.IsNullOrWhiteSpace(ListedVersion) ? FileVersion : ListedVersion;
    }
}
