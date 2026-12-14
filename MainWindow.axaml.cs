using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;

namespace PetMaker;

public sealed record PetItem(PetDef Def, Bitmap Thumb)
{
    public string Name => Def.Name;
}

public partial class MainWindow : Window
{
    readonly PetStore _store = new();
    readonly ObservableCollection<PetItem> _items = new();
    readonly List<(PetDef Def, PetWindow Window)> _pets = new();

    public IReadOnlyList<(PetDef Def, PetWindow Window)> RunningPets => _pets;
    public event Action? PetsChanged;

    public MainWindow()
    {
        InitializeComponent();

        _store.Load();
        foreach (var p in _store.Pets) TryAddItem(p);
        PetList.ItemsSource = _items;

        ImportBtn.Click += async (_, _) => await ImportAsync();
        RunBtn.Click += (_, _) => RunSelected();
        DeleteBtn.Click += (_, _) => DeleteSelected();
        StopAllBtn.Click += (_, _) => StopAll();

        var app = (App)Application.Current!;
        DarkSwitch.IsChecked = app.Prefs.Dark;
        HideTraySwitch.IsChecked = app.Prefs.HideTray;
        DarkSwitch.IsCheckedChanged += (_, _) =>
        {
            app.Prefs.Dark = DarkSwitch.IsChecked == true;
            app.Prefs.Save();
            app.ApplyTheme();
        };
        HideTraySwitch.IsCheckedChanged += (_, _) =>
        {
            app.Prefs.HideTray = HideTraySwitch.IsChecked == true;
            app.Prefs.Save();
            app.ApplyTray();
        };

        Closing += (_, e) =>
        {
            if (e.CloseReason != WindowCloseReason.WindowClosing || app.Exiting || !app.TrayVisible) return;
            e.Cancel = true;
            Hide();
        };
        PetList.DoubleTapped += (_, _) => RunSelected();

        Status.Text = $"Saved in {PetStore.Root}";
    }

    void TryAddItem(PetDef pet)
    {
        try { _items.Add(new PetItem(pet, new Bitmap(_store.ImagePath(pet)))); }
        catch (Exception ex) { Status.Text = $"Couldn't load {pet.Name}: {ex.Message}"; }
    }

    async Task ImportAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Pick an image for the pet",
            AllowMultiple = true,
            FileTypeFilter = new[] { FilePickerFileTypes.ImageAll },
        });

        foreach (var f in files)
        {
            var path = f.TryGetLocalPath();
            if (path is null) continue;
            try { TryAddItem(_store.Add(path)); }
            catch (Exception ex) { Status.Text = $"Import failed: {ex.Message}"; }
        }
    }

    async void OnSettingsClick(object? sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is not PetItem item) return;

        try
        {
            int largest;
            using (var sprites = PetSprites.Load(_store, item.Def))
                largest = Math.Min(256, sprites.MaxSide);

            var size = item.Def.Size > 0 ? item.Def.Size : largest;
            var speed = item.Def.Speed > 0 ? item.Def.Speed : PetWindow.DefaultSpeed;

            var saved = await new SettingsWindow(_store, item.Def, size, speed).ShowDialog<bool>(this);
            if (saved) Status.Text = $"{item.Name} settings saved";
        }
        catch (Exception ex) { Status.Text = $"Settings failed: {ex.Message}"; }
    }

    void RunSelected()
    {
        if (PetList.SelectedItem is not PetItem item) return;
        try
        {
            var sprites = PetSprites.Load(_store, item.Def);
            var size = item.Def.Size > 0 ? item.Def.Size : Math.Min(256, sprites.MaxSide);
            var speed = item.Def.Speed > 0 ? item.Def.Speed : PetWindow.DefaultSpeed;

            var win = new PetWindow(sprites, size, item.Def.WalkOverTaskbar, item.Def.Gravity, speed, item.Def.WalkUrge, item.Def.SitUrge, item.Def.LayUrge, item.Def.SitSame, item.Def.LaySame);
            _pets.Add((item.Def, win));
            win.Closed += (_, _) =>
            {
                _pets.RemoveAll(p => p.Window == win);
                Status.Text = $"{_pets.Count} pet(s) running";
                PetsChanged?.Invoke();
            };
            win.Show();
            Status.Text = $"{_pets.Count} pet(s) running";
            PetsChanged?.Invoke();
        }
        catch (Exception ex) { Status.Text = $"Run failed: {ex.Message}"; }
    }

    int StopPet(PetDef def)
    {
        var running = _pets.Where(p => p.Def == def).ToList();
        foreach (var p in running) p.Window.Close();
        return running.Count;
    }

    public void StopAll()
    {
        var count = _pets.Count;
        foreach (var p in _pets.ToList()) p.Window.Close();
        Status.Text = count == 0 ? "No pets running" : $"Closed {count} pet(s)";
    }

    void OnStopClick(object? sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is not PetItem item) return;
        var count = StopPet(item.Def);
        Status.Text = count == 0 ? $"{item.Name} isn't running" : $"Closed {count} {item.Name}";
    }

    void DeleteSelected()
    {
        if (PetList.SelectedItem is not PetItem item) return;
        StopPet(item.Def);
        _store.Remove(item.Def);
        _items.Remove(item);
    }
}
