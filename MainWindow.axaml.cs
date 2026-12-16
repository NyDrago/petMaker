using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;

namespace PetMaker;

public sealed class PetItem : INotifyPropertyChanged
{
    bool _isRunning;

    public PetItem(PetDef def, Bitmap thumb)
    {
        Def = def;
        Thumb = thumb;
    }

    public PetDef Def { get; }
    public Bitmap Thumb { get; }
    public string Name => Def.Name;

    public bool IsRunning
    {
        get => _isRunning;
        set
        {
            if (_isRunning == value) return;
            _isRunning = value;
            Changed();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public void RefreshName() => Changed(nameof(Name));

    void Changed([CallerMemberName] string? property = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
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
        ShrinkSwitch.IsChecked = app.Prefs.ShrinkFrames;
        ShrinkSwitch.IsCheckedChanged += (_, _) =>
        {
            app.Prefs.ShrinkFrames = ShrinkSwitch.IsChecked == true;
            app.Prefs.Save();
        };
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
            var largest = Math.Min(256, PetSprites.ProbeBaseMaxSide(_store, item.Def));

            var size = item.Def.Size > 0 ? item.Def.Size : largest;
            var speed = item.Def.Speed > 0 ? item.Def.Speed : PetWindow.DefaultSpeed;

            var saved = await new SettingsWindow(_store, item.Def, size, speed).ShowDialog<bool>(this);
            if (saved)
            {
                item.RefreshName();
                PetsChanged?.Invoke();
                Status.Text = $"{item.Name} settings saved";
            }
        }
        catch (Exception ex) { Status.Text = $"Settings failed: {ex.Message}"; }
    }

    void RefreshRunning()
    {
        foreach (var item in _items)
            item.IsRunning = _pets.Any(p => p.Def == item.Def);
    }

    void RunSelected()
    {
        if (PetList.SelectedItem is not PetItem item) return;
        PetSprites? sprites = null;
        try
        {
            var size = item.Def.Size > 0 ? item.Def.Size : Math.Min(256, PetSprites.ProbeBaseMaxSide(_store, item.Def));
            var scaling = Screens.ScreenFromWindow(this)?.Scaling ?? 1.0;
            var shrink = ((App)Application.Current!).Prefs.ShrinkFrames;
            sprites = PetSprites.Acquire(_store, item.Def, shrink ? (int)Math.Ceiling(size * scaling) : 0);
            var speed = item.Def.Speed > 0 ? item.Def.Speed : PetWindow.DefaultSpeed;

            var win = new PetWindow(sprites, size, item.Def.WalkOverTaskbar, item.Def.Gravity, speed, item.Def.WalkUrge, item.Def.SitUrge, item.Def.LayUrge, item.Def.SitSame, item.Def.LaySame, item.Def.ClimbEnabled, item.Def.ClimbUrge, item.Def.ClimbMode, item.Def.SlopeSteepness, item.Def.Directional, item.Def.SlightGravity);
            _pets.Add((item.Def, win));
            win.Closed += (_, _) =>
            {
                _pets.RemoveAll(p => p.Window == win);
                RefreshRunning();
                Status.Text = $"{_pets.Count} pet(s) running";
                PetsChanged?.Invoke();
                if (_pets.Count == 0)
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                }
            };
            win.Show();
            RefreshRunning();
            Status.Text = $"{_pets.Count} pet(s) running";
            PetsChanged?.Invoke();
        }
        catch (Exception ex)
        {
            sprites?.Release();
            Status.Text = $"Run failed: {ex.Message}";
        }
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
