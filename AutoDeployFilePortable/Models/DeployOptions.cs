namespace AutoDeployFilePortable.Models;
public sealed class DeployOptions
{
    public bool DryRun { get; set; }
    /// <summary>Undo everything this deployment wrote as soon as it ends with an error.</summary>
    public bool AutoRestoreOnError { get; set; }
}
