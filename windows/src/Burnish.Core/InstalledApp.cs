namespace Burnish.Core
{
    public enum InstallKind { Desktop, StoreApp, Sideloaded }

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
        /// <summary>Where the app's icon is: a program, an .ico file or a picture.</summary>
        public string IconPath;
        public int IconIndex;
        public InstallKind Kind;

        public string Version => string.IsNullOrWhiteSpace(ListedVersion) ? FileVersion : ListedVersion;
    }
}
