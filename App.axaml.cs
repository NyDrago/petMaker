using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;

namespace PetMaker;

public partial class App : Application
{
    IClassicDesktopStyleApplicationLifetime? _desktop;
    MainWindow? _main;
    TrayIcon? _tray;
    NativeMenuItem? _kill;

    public AppPrefs Prefs { get; private set; } = new();
    public bool Exiting { get; private set; }
    public bool TrayVisible => _tray?.IsVisible == true;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        Prefs = AppPrefs.Load();
        ApplyTheme();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _desktop = desktop;
            desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
            _main = new MainWindow();

            var icon = LoadIcon();
            _main.Icon = icon;
            BuildTray(icon);
            Start(desktop.Args?.Contains(Autostart.Flag) == true);
        }
        base.OnFrameworkInitializationCompleted();
    }

    void Start(bool atStartup)
    {
        var petRunning = atStartup && _main!.RunStartupPet();
        var hidden = atStartup && Prefs.StartInBackground && (TrayVisible || petRunning);
        if (!hidden)
        {
            _desktop!.MainWindow = _main;
            return;
        }

        // With no tray icon and no window, closing the last pet would leave an unreachable app.
        _main!.PetsChanged += () =>
        {
            if (!Exiting && !_main.IsVisible && !TrayVisible && _main.RunningPets.Count == 0)
                Dispatcher.UIThread.Post(ExitApp);
        };
    }

    public void ApplyTheme() =>
        RequestedThemeVariant = Prefs.Dark ? ThemeVariant.Dark : ThemeVariant.Light;

    public void ApplyTray()
    {
        if (_tray is not null) _tray.IsVisible = !Prefs.HideTray;
    }

    public void ShowMain()
    {
        if (_main is null || _desktop is null) return;
        _desktop.MainWindow ??= _main;
        _main.Show();
        if (_main.WindowState == WindowState.Minimized) _main.WindowState = WindowState.Normal;
        _main.Activate();
    }

    public void ExitApp()
    {
        Exiting = true;
        _main?.StopAll();
        if (_tray is not null)
        {
            _tray.IsVisible = false;
            _tray.Dispose();
        }
        _desktop?.Shutdown();
    }

    void BuildTray(WindowIcon icon)
    {
        try
        {
            var open = new NativeMenuItem("Open Pet Maker");
            open.Click += (_, _) => ShowMain();

            _kill = new NativeMenuItem("Kill") { Menu = new NativeMenu() };

            var exit = new NativeMenuItem("Exit");
            exit.Click += (_, _) => ExitApp();

            var menu = new NativeMenu();
            menu.Items.Add(open);
            menu.Items.Add(_kill);
            menu.Items.Add(new NativeMenuItemSeparator());
            menu.Items.Add(exit);

            _tray = new TrayIcon
            {
                Icon = icon,
                ToolTipText = "Pet Maker",
                Menu = menu,
                IsVisible = !Prefs.HideTray,
            };
            _tray.Clicked += (_, _) => ShowMain();
            TrayIcon.SetIcons(this, new TrayIcons { _tray });

            if (_main is not null) _main.PetsChanged += RebuildKillMenu;
            RebuildKillMenu();
        }
        catch
        {
            _tray = null;
        }
    }

    void RebuildKillMenu()
    {
        if (_kill?.Menu is not { } menu || _main is null) return;

        menu.Items.Clear();
        var running = _main.RunningPets;
        if (running.Count == 0)
        {
            menu.Items.Add(new NativeMenuItem("No pets running") { IsEnabled = false });
            return;
        }

        var counts = new Dictionary<string, int>();
        foreach (var (def, window) in running)
        {
            counts[def.Name] = counts.GetValueOrDefault(def.Name) + 1;
            var total = running.Count(r => r.Def.Name == def.Name);
            var item = new NativeMenuItem(total > 1 ? $"{def.Name} #{counts[def.Name]}" : def.Name);
            var target = window;
            item.Click += (_, _) => target.Close();
            menu.Items.Add(item);
        }

        menu.Items.Add(new NativeMenuItemSeparator());
        var all = new NativeMenuItem("Kill all");
        all.Click += (_, _) => _main?.StopAll();
        menu.Items.Add(all);
    }

    static WindowIcon LoadIcon()
    {
        var uri = new Uri("avares://PetMaker/Assets/tray.png");
        try
        {
            if (AssetLoader.Exists(uri))
            {
                using var stream = AssetLoader.Open(uri);
                return new WindowIcon(stream);
            }
        }
        catch { }
        return new WindowIcon(FallbackIcon());
    }

    static Bitmap FallbackIcon()
    {
        var dot = new Border
        {
            Width = 64,
            Height = 64,
            CornerRadius = new CornerRadius(32),
            Background = Brushes.MediumPurple,
        };
        dot.Measure(new Size(64, 64));
        dot.Arrange(new Rect(0, 0, 64, 64));
        var bitmap = new RenderTargetBitmap(new PixelSize(64, 64));
        bitmap.Render(dot);
        return bitmap;
    }
}
