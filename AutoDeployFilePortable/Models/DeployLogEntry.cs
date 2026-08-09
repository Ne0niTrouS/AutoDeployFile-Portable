namespace AutoDeployFilePortable.Models;
public sealed record DeployLogEntry(DateTime Time, string Operation, string Message);
