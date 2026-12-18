using System.Text.Json;
using System.Text.Json.Serialization;
using AutoDeployFilePortable.Models;
namespace AutoDeployFilePortable.Services;

/// <summary>
/// Saves and finds deployment restore points. Each one is a JSON file next to its deployment log,
/// <c>Logs\YYYYMMDD\Deploy_YYYYMMDD_HHmmss.restore.json</c>, written through a temporary file and
/// moved into place so a crash while saving never leaves a damaged restore point behind.
/// </summary>
public sealed class RestorePointService(string? logsRoot = null)
{
    public const string Extension = ".restore.json";
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    readonly object _gate = new();
    public string LogsRoot { get; } = logsRoot ?? Path.Combine(AppContext.BaseDirectory, "Logs");

    /// <summary>Named after its log and kept in the same dated folder, so the two are found and kept together.</summary>
    public string PathFor(string logPath) => Path.Combine(LogsRoot, Path.GetFileName(Path.GetDirectoryName(logPath)) ?? "", Path.GetFileNameWithoutExtension(logPath) + Extension);

    public void Save(DeployManifest manifest)
    {
        if (manifest.ManifestPath is null) throw new InvalidOperationException("The restore point has no path.");
        lock (_gate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(manifest.ManifestPath)!);
            var temporary = manifest.ManifestPath + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(manifest, Json));
            File.Move(temporary, manifest.ManifestPath, true);
        }
    }

    public DeployManifest? Load(string path)
    {
        try
        {
            var manifest = JsonSerializer.Deserialize<DeployManifest>(File.ReadAllText(path), Json);
            if (manifest is not null) manifest.ManifestPath = path;
            return manifest;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    /// <summary>Every readable restore point, newest first.</summary>
    public List<DeployManifest> LoadAll()
    {
        if (!Directory.Exists(LogsRoot)) return [];
        return Directory.EnumerateFiles(LogsRoot, "*" + Extension, SearchOption.AllDirectories)
            .Select(Load).OfType<DeployManifest>()
            .OrderByDescending(m => m.StartTime).ToList();
    }

    /// <summary>
    /// The files of <paramref name="chosen"/> that a later deployment wrote again and has not put back, each with
    /// the start time of the latest such deployment. Restoring one of them would replace that newer version.
    /// </summary>
    public static Dictionary<string, DateTime> SupersededBy(DeployManifest chosen, IEnumerable<DeployManifest> all)
    {
        var result = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        foreach (var later in all.Where(m => m.StartTime > chosen.StartTime && !ReferenceEquals(m, chosen)))
        {
            var putBack = new HashSet<string>(later.RestoredItems, StringComparer.OrdinalIgnoreCase);
            foreach (var item in later.Items.Where(i => !putBack.Contains(i.Destination) && chosen.Items.Any(c => string.Equals(c.Destination, i.Destination, StringComparison.OrdinalIgnoreCase))))
                if (!result.TryGetValue(item.Destination, out var t) || later.StartTime > t) result[item.Destination] = later.StartTime;
        }
        return result;
    }

    /// <summary>
    /// A restore point still marked Running when no deployment is running belongs to a process that
    /// stopped without finishing: it crashed, was killed, or the machine lost power. Those are marked
    /// Interrupted and returned so the user can be offered a restore.
    /// </summary>
    public List<DeployManifest> MarkInterrupted()
    {
        var interrupted = LoadAll().Where(m => m.Status == DeployManifestStatus.Running).ToList();
        foreach (var m in interrupted) { m.Status = DeployManifestStatus.Interrupted; try { Save(m); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }
        return interrupted.Where(m => m.CanRestore).ToList();
    }
}
