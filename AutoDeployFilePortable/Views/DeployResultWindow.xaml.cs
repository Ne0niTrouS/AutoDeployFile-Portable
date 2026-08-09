using System.Diagnostics;
using System.Text;
using System.Windows;
using AutoDeployFilePortable.Models;
namespace AutoDeployFilePortable.Views;
public partial class DeployResultWindow : Window
{
    readonly string _target; readonly Action _clear;
    public DeployResultWindow(DeployResult result, string target, Action clear)
    {
        InitializeComponent(); _target = target; _clear = clear; DataContext = new ResultDisplay(result);
    }
    void OpenTarget_Click(object sender, RoutedEventArgs e)
    {
        if (!Directory.Exists(_target)) { MessageBox.Show("The target folder does not exist.", "Open Target Folder", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_target}\"") { UseShellExecute = true });
    }
    void Clear_Click(object sender, RoutedEventArgs e) { _clear(); Close(); }
    void Close_Click(object sender, RoutedEventArgs e) => Close();
    sealed class ResultDisplay
    {
        public string Title { get; } public string Status { get; } public string Summary { get; } public string Details { get; }
        public ResultDisplay(DeployResult r)
        {
            Title = r.DryRun ? "Dry Run Completed" : r.Errors == 0 ? "Deploy Completed" : "Deployment Completed With Errors";
            Status = r.DryRun ? "No files were modified." : r.Errors == 0 ? "✓ Deployment Completed Successfully" : "Deployment Completed With Errors";
            Summary = $"Total Files: {r.Total}\nSuccessful: {r.Successful}\nNew Files: {r.NewFiles}\nExisting Files: {r.ExistingFiles}\nCompressed Backups: {r.Backups}\nErrors: {r.Errors}";
            var b = new StringBuilder(); if (r.DryRun && r.DirectoriesToCreate.Count > 0) b.AppendLine("Directories that would be created:").AppendLine(string.Join(Environment.NewLine, r.DirectoriesToCreate)).AppendLine();
            b.AppendLine(r.DryRun ? "Files analyzed:" : "Files deployed:").AppendLine(string.Join(Environment.NewLine, r.DeployedFiles));
            if (r.BackupFiles.Count > 0) b.AppendLine().AppendLine("Compressed backups:").AppendLine(string.Join(Environment.NewLine, r.BackupFiles));
            if (r.ErrorDetails.Count > 0) b.AppendLine().AppendLine("Errors:").AppendLine(string.Join(Environment.NewLine, r.ErrorDetails.Select(x => $"{x.File}: {x.Error}")));
            Details = b.Length == 0 ? "No files selected." : b.ToString();
        }
    }
}
