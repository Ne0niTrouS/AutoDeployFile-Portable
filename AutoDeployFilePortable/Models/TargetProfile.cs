namespace AutoDeployFilePortable.Models;

public sealed class TargetProfile
{
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public override string ToString() => Name;
}
