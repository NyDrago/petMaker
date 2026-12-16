using System.Text.Json;
using Avalonia.Platform;

namespace PetMaker;

public static class BuiltInPet
{
    const string Folder = "avares://PetMaker/Assets/Mio/";

    public static void AddOnce(PetStore store, AppPrefs prefs)
    {
        if (prefs.MioAdded || store.LoadFailed) return;

        var index = new Uri(Folder + "pet.json");
        if (!AssetLoader.Exists(index)) return;

        using var json = AssetLoader.Open(index);
        var mio = JsonSerializer.Deserialize<PetDef>(json);
        if (mio is null) return;

        if (store.Pets.All(p => p.Id != mio.Id))
        {
            Directory.CreateDirectory(PetStore.Root);
            foreach (var file in mio.Animations.Values.SelectMany(a => a.Frames).Append(mio.ImageFile).Distinct())
            {
                using var source = AssetLoader.Open(new Uri(Folder + file));
                using var target = File.Create(store.FramePath(file));
                source.CopyTo(target);
            }
            store.Pets.Add(mio);
            store.Save();
        }

        prefs.MioAdded = true;
        prefs.Save();
    }
}
