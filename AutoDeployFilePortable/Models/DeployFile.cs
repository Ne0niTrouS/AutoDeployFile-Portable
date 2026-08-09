using System.ComponentModel;
using System.Runtime.CompilerServices;
namespace AutoDeployFilePortable.Models;
public sealed class DeployFile : INotifyPropertyChanged
{
    bool _isSelected = true; string _action = "Deploy"; string _status = "Ready"; bool _exists;
    public string SourcePath { get; init; } = "";
    public string RelativePath { get; init; } = "";
    public long Size { get; init; }
    public string Destination { get; set; } = "";
    public bool IsSelected { get => _isSelected; set { _isSelected = value; Changed(); } }
    public bool Exists { get => _exists; set { _exists = value; Changed(); } }
    public string Action { get => _action; set { _action = value; Changed(); } }
    public string Status { get => _status; set { _status = value; Changed(); } }
    public string SizeText => Size < 1024 ? $"{Size} B" : Size < 1024 * 1024 ? $"{Size / 1024d:N1} KB" : $"{Size / 1024d / 1024d:N1} MB";
    public event PropertyChangedEventHandler? PropertyChanged;
    void Changed([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new(n));
}
