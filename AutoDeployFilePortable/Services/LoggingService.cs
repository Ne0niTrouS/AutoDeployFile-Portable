using System.Text;
using System.IO;
namespace AutoDeployFilePortable.Services;
public sealed class LoggingService : IDisposable
{
    readonly StreamWriter _writer; public string Path { get; }
    public LoggingService(DateTime start, string prefix = "Deploy")
    {
        var root = System.IO.Path.Combine(AppContext.BaseDirectory, "Logs", start.ToString("yyyyMMdd")); Directory.CreateDirectory(root);
        var baseName = System.IO.Path.Combine(root, $"{prefix}_{start:yyyyMMdd_HHmmss}"); Path = baseName + ".log"; var n = 1; while (File.Exists(Path)) Path = $"{baseName}_{n++:D2}.log";
        _writer = new StreamWriter(Path, false, new UTF8Encoding(false)) { AutoFlush = true };
    }
    public void Write(string text) => _writer.WriteLine(text);
    public void Dispose() => _writer.Dispose();
}
