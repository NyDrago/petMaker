using System.Text.Json;

namespace PetMaker;

public sealed class AppPrefs
{
    public bool Dark { get; set; }
    public bool HideTray { get; set; }
    public bool StartupAsked { get; set; }
    public bool RunAtStartup { get; set; }
    public bool StartInBackground { get; set; } = true;
    public Guid? StartupPet { get; set; }
    public bool MioAdded { get; set; }

    static string FilePath => Path.Combine(PetStore.Root, "prefs.json");

    public static AppPrefs Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppPrefs>(File.ReadAllText(FilePath)) ?? new AppPrefs();
        }
        catch { }
        return new AppPrefs();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(PetStore.Root);
            File.WriteAllText(FilePath,
                JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}
