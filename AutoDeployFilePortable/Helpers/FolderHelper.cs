namespace AutoDeployFilePortable.Helpers;
public static class FolderHelper
{
    public static void EnsureInside(string root, string candidate)
    {
        var fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!Path.GetFullPath(candidate).StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("A source relative path resolves outside the target folder.");
    }
}
