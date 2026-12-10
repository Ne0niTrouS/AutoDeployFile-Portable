using System.Text;
using AutoDeployFilePortable.Models;
namespace AutoDeployFilePortable.Views;
static class RestoreText
{
    public static string Describe(RestoreResult r)
    {
        var b = new StringBuilder();
        b.AppendLine(r.Errors == 0 ? "RESTORE COMPLETED" : "RESTORE COMPLETED WITH ERRORS");
        b.AppendLine($"Restored from backup: {r.RestoredFromBackup}").AppendLine($"New files removed: {r.RemovedNewFiles}").AppendLine($"Empty directories removed: {r.RemovedDirectories.Count}").AppendLine($"Errors: {r.Errors}");
        if (r.RestoredFiles.Count > 0) b.AppendLine().AppendLine("Restored:").AppendLine(string.Join(Environment.NewLine, r.RestoredFiles));
        if (r.RemovedFiles.Count > 0) b.AppendLine().AppendLine("Removed:").AppendLine(string.Join(Environment.NewLine, r.RemovedFiles));
        if (r.SkippedChanged.Count > 0) b.AppendLine().AppendLine("Changed since the deployment, left as they are:").AppendLine(string.Join(Environment.NewLine, r.SkippedChanged));
        if (r.ErrorDetails.Count > 0) b.AppendLine().AppendLine("Restore errors:").AppendLine(string.Join(Environment.NewLine, r.ErrorDetails.Select(x => $"{x.File}: {x.Error}")));
        if (r.LogPath is not null) b.AppendLine().AppendLine($"Restore log: {r.LogPath}");
        return b.ToString().TrimEnd();
    }
}
