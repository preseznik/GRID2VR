using System.Text.Json;

namespace GRID2VR;

internal sealed record UpdatePreferences(bool CheckAtStartup = true, bool Experimental = false)
{
    public static UpdatePreferences Load(string root)
    {
        var path = Path.Combine(AppPaths.Data(root), "update-preferences.json");
        if (!File.Exists(path)) return new();
        if (new FileInfo(path).Length > 4096) throw new IOException("Update settings exceed their size limit.");
        return JsonSerializer.Deserialize<UpdatePreferences>(File.ReadAllText(path)) ?? new();
    }
    public void Save(string root)
    {
        var path = Path.Combine(AppPaths.Data(root), "update-preferences.json");
        Updates.PlainPath(path); Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllText(temp, JsonSerializer.Serialize(this)); File.Move(temp, path, true); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
