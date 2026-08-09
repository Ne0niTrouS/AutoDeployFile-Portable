using System.Text.Json;
using AutoDeployFilePortable.Models;

namespace AutoDeployFilePortable.Services;

public sealed class TargetProfileService
{
    readonly string _settingsPath = Path.Combine(AppContext.BaseDirectory, "SavedTargets.json");
    readonly JsonSerializerOptions _json = new() { WriteIndented = true };

    public List<TargetProfile> Load()
    {
        try
        {
            if (!File.Exists(_settingsPath)) return [];
            return JsonSerializer.Deserialize<List<TargetProfile>>(File.ReadAllText(_settingsPath), _json) ?? [];
        }
        catch { return []; }
    }

    public void Save(IEnumerable<TargetProfile> profiles)
    {
        var temporary = _settingsPath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(profiles.OrderBy(x => x.Name), _json));
        File.Move(temporary, _settingsPath, true);
    }
}
