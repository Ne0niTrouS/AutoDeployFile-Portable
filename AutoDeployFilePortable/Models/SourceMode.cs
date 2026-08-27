namespace AutoDeployFilePortable.Models;

/// <summary>How dropped or browsed input is turned into the deployment file list.</summary>
public enum SourceMode
{
    /// <summary>One folder; every file below it keeps its full relative path. Default.</summary>
    Folder,
    /// <summary>Any number of loose files; each one lands directly in the target root.</summary>
    File
}
