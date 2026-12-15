using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace PetMaker;

public sealed class SettingsWindow : Window
{
    readonly PetStore _store;
    readonly PetDef _pet;
    readonly Dictionary<string, List<string>> _staged = new();
    readonly Dictionary<string, TextBlock> _counts = new();
    readonly Dictionary<string, List<AnchorPoint?>> _anchors = new();
    readonly Dictionary<string, NumericUpDown> _fps = new();
    readonly Dictionary<string, CheckBox> _mirror = new();
    static readonly string[] ClimbModes = { "separate", "reversed", "up", "down" };

    readonly TextBox _name;
    readonly NumericUpDown _size;
    readonly NumericUpDown _speed;
    readonly NumericUpDown _urge;
    readonly NumericUpDown _sitUrge;
    readonly NumericUpDown _layUrge;
    readonly CheckBox _taskbar;
    readonly CheckBox _gravity;
    readonly CheckBox _sitSame;
    readonly CheckBox _laySame;
    readonly CheckBox _climbOn;
    readonly ComboBox _climbMode;
    readonly NumericUpDown _climbUrge;
    readonly NumericUpDown _slope;
    readonly TextBlock _error;

    public SettingsWindow(PetStore store, PetDef pet, int size, int speed)
    {
        _store = store;
        _pet = pet;

        Title = $"{pet.Name} settings";
        Width = 760;
        Height = 680;
        MinWidth = 520;
        MinHeight = 360;
        CanResize = true;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        _name = new TextBox { Text = pet.Name, MinWidth = 240, MaxLength = 60 };
        _size = Number(16, 1024, 8, size);
        _speed = Number(5, 600, 5, speed);
        _urge = Number(0, 100, 5, Math.Clamp(pet.WalkUrge, 0, 100));
        _sitUrge = Number(0, 100, 5, Math.Clamp(pet.SitUrge, 0, 100));
        _layUrge = Number(0, 100, 5, Math.Clamp(pet.LayUrge, 0, 100));
        _taskbar = new CheckBox { IsChecked = pet.WalkOverTaskbar };
        _gravity = new CheckBox { IsChecked = pet.Gravity };
        _sitSame = new CheckBox { IsChecked = pet.SitSame };
        _laySame = new CheckBox { IsChecked = pet.LaySame };
        _climbOn = new CheckBox { IsChecked = pet.ClimbEnabled };
        _climbUrge = Number(0, 100, 5, Math.Clamp(pet.ClimbUrge, 0, 100));
        _slope = Number(0, 100, 5, Math.Clamp(pet.SlopeSteepness, 0, 100));
        _climbMode = new ComboBox
        {
            ItemsSource = new[]
            {
                "Separate up and down animations",
                "One animation, played backwards for the other direction",
                "Up only",
                "Down only",
            },
            SelectedIndex = Math.Max(0, Array.IndexOf(ClimbModes, pet.ClimbMode)),
            MinWidth = 340,
        };
        _error = new TextBlock { Foreground = Brushes.IndianRed, TextWrapping = TextWrapping.Wrap };

        var grid = NewForm();
        AddFormRow(grid, "Name", _name);
        AddFormRow(grid, "Size (px, largest frame)", _size);
        AddFormRow(grid, "Walk speed (px/second)", _speed);
        AddFormRow(grid, "Walk urge (0 = always idle, 100 = always walking)", _urge);
        AddFormRow(grid, "Slope steepness (how steeply they walk up or down: 0 = flat, 100 = straight)", _slope);
        AddFormRow(grid, "Can cover the taskbar", _taskbar);
        AddFormRow(grid, "Gravity (falls and stays on the bottom)", _gravity);

        AddSpanned(grid, new TextBlock
        {
            Text = "Animations",
            FontWeight = FontWeight.Bold,
            Margin = new Thickness(0, 8, 0, 0),
        });

        foreach (var (key, label) in AnimationSlots.All)
            if (!AnimationSlots.IsRest(key) && !AnimationSlots.IsClimb(key))
                AddFormRow(grid, label, BuildSlot(key));

        AddSpanned(grid, BuildGroup("Sitting", _sitUrge, "sit", "sitfree", _sitSame));
        AddSpanned(grid, BuildGroup("Laying", _layUrge, "lay", "layfree", _laySame));
        AddSpanned(grid, BuildClimbGroup());

        var save = new Button { Content = "Save" };
        save.Click += (_, _) => Apply();

        var cancel = new Button { Content = "Cancel" };
        cancel.Click += (_, _) => Close(false);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(16, 8, 16, 16),
            Children = { cancel, save },
        };

        var scroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new StackPanel
            {
                Margin = new Thickness(16),
                Spacing = 16,
                Children = { grid, _error },
            },
        };

        var root = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
        Grid.SetRow(scroll, 0);
        Grid.SetRow(buttons, 1);
        root.Children.Add(scroll);
        root.Children.Add(buttons);
        Content = root;
    }

    static Grid NewForm() => new()
    {
        ColumnDefinitions = new ColumnDefinitions("Auto,*"),
        ColumnSpacing = 16,
        RowSpacing = 12,
    };

    static TextBlock AddFormRow(Grid form, string label, Control control)
    {
        var row = form.RowDefinitions.Count;
        form.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var text = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetRow(text, row);
        Grid.SetColumn(text, 0);
        Grid.SetRow(control, row);
        Grid.SetColumn(control, 1);
        form.Children.Add(text);
        form.Children.Add(control);
        return text;
    }

    static void AddSpanned(Grid form, Control control)
    {
        var row = form.RowDefinitions.Count;
        form.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Grid.SetRow(control, row);
        Grid.SetColumnSpan(control, 2);
        form.Children.Add(control);
    }

    Control BuildGroup(string title, NumericUpDown urge, string deskKey, string awayKey, CheckBox same)
    {
        var away = BuildSlot(awayKey);
        away.IsEnabled = same.IsChecked != true;
        same.IsCheckedChanged += (_, _) => away.IsEnabled = same.IsChecked != true;

        var form = NewForm();
        form.Margin = new Thickness(8);
        AddFormRow(form, "Urge (0 = never, 100 = always)", urge);
        AddFormRow(form, "Animation (on taskbar)", BuildSlot(deskKey));
        AddFormRow(form, "Use the same animation away from the taskbar", same);
        AddFormRow(form, "Animation (away from taskbar)", away);

        return new Expander
        {
            Header = title,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Content = form,
        };
    }

    Control BuildClimbGroup()
    {
        var up = BuildSlot("climbup");
        var down = BuildSlot("climbdown");

        var form = NewForm();
        form.Margin = new Thickness(8);
        AddFormRow(form, "Use climbing (needs gravity off)", _climbOn);
        AddFormRow(form, "Climb urge (0 = never, 100 = always)", _climbUrge);
        AddFormRow(form, "Up and down", _climbMode);
        var upLabel = AddFormRow(form, "Climb up animation", up);
        var downLabel = AddFormRow(form, "Climb down animation", down);
        AddSpanned(form, new TextBlock
        {
            Text = "Climbs use the slope steepness from the main settings. Use Set point… on a climb animation to mark where the pet should stand when the climb ends. The pet moves there when the animation finishes so nothing jumps. Mark the last frame, and the first frame too when one animation is played backwards. Frames without a point leave the pet where it is.",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.7,
        });

        void Refresh()
        {
            var on = _climbOn.IsChecked == true;
            var mode = ClimbModes[Math.Max(0, _climbMode.SelectedIndex)];
            var showUp = mode != "down";
            var showDown = mode is "separate" or "down";

            _climbUrge.IsEnabled = on;
            _climbMode.IsEnabled = on;
            up.IsEnabled = on;
            down.IsEnabled = on;

            upLabel.IsVisible = showUp;
            up.IsVisible = showUp;
            downLabel.IsVisible = showDown;
            down.IsVisible = showDown;
            upLabel.Text = mode == "reversed" ? "Climb animation (played backwards to go down)" : "Climb up animation";
        }

        _climbOn.IsCheckedChanged += (_, _) => Refresh();
        _climbMode.SelectionChanged += (_, _) => Refresh();
        Refresh();

        return new Expander
        {
            Header = "Climbing",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Content = form,
        };
    }

    static NumericUpDown Number(int min, int max, int step, int value) => new()
    {
        Minimum = min,
        Maximum = max,
        Increment = step,
        Value = value,
        FormatString = "0",
        MinWidth = 120,
        HorizontalAlignment = HorizontalAlignment.Left,
    };

    static NumericUpDown Rate(double value) => new()
    {
        Minimum = 0.1m,
        Maximum = 60,
        Increment = 0.5m,
        Value = (decimal)Math.Clamp(value, 0.1, 60),
        FormatString = "0.0",
        MinWidth = 90,
        HorizontalAlignment = HorizontalAlignment.Left,
    };

    Control BuildSlot(string key)
    {
        var fps = _pet.Animations.TryGetValue(key, out var existing) ? existing.Fps : 8;

        var count = new TextBlock { VerticalAlignment = VerticalAlignment.Center, MinWidth = 80 };
        _counts[key] = count;

        var fpsBox = Rate(fps);
        _fps[key] = fpsBox;

        var mirror = new CheckBox
        {
            Content = "Mirror",
            IsChecked = _pet.Animations.TryGetValue(key, out var saved) && saved.Mirror,
        };
        _mirror[key] = mirror;

        var pick = new Button { Content = "Frames…" };
        pick.Click += async (_, _) => await EditFramesAsync(key);

        var clear = new Button { Content = "Clear" };
        clear.Click += (_, _) =>
        {
            _staged[key] = new List<string>();
            _anchors.Remove(key);
            RefreshCount(key);
        };

        RefreshCount(key);

        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children =
            {
                count,
                new TextBlock { Text = "FPS", VerticalAlignment = VerticalAlignment.Center },
                fpsBox,
                mirror,
                pick,
                clear,
            },
        };

        if (key is "drag" or "sit" or "lay" or "climbup" or "climbdown")
        {
            var point = new Button { Content = "Set point…" };
            point.Click += async (_, _) => await PickAnchorsAsync(key);
            panel.Children.Add(point);
        }

        return panel;
    }

    async Task PickAnchorsAsync(string key)
    {
        try
        {
            var paths = _staged.TryGetValue(key, out var staged)
                ? staged
                : _pet.Animations.TryGetValue(key, out var anim)
                    ? anim.Frames.Select(_store.FramePath).ToList()
                    : new List<string>();
            if (paths.Count == 0)
            {
                _error.Text = "Set frames for this animation first.";
                return;
            }
            _error.Text = "";

            var existing = _anchors.TryGetValue(key, out var chosen)
                ? chosen
                : staged is null && _pet.Animations.TryGetValue(key, out var current)
                    ? current.Anchors
                    : new List<AnchorPoint?>();

            var hint = key == "drag"
                ? "Click the point on each frame where the mouse should hold the pet. Frames without a point keep the spot you grabbed."
                : AnimationSlots.IsClimb(key)
                    ? "Click the spot where the pet's feet should end up when the climb finishes. Mark the last frame, and the first frame too if this animation is also played backwards. Frames without a point leave the pet where it is."
                    : "Click the point on each frame that should touch the top of the taskbar. Anything below it overlaps the taskbar. Frames without a point rest on their bottom edge.";

            var result = await new AnchorWindow($"{key} point", hint, paths, existing)
                .ShowDialog<List<AnchorPoint?>?>(this);
            if (result is not null) _anchors[key] = result;
        }
        catch (Exception ex) { _error.Text = $"Couldn't open frames: {ex.Message}"; }
    }

    void RefreshCount(string key)
    {
        var frames = _staged.TryGetValue(key, out var staged)
            ? staged.Count
            : _pet.Animations.TryGetValue(key, out var anim) ? anim.Frames.Count : 0;
        _counts[key].Text = frames == 0 ? "no frames" : $"{frames} frame(s)";
    }

    (List<string> Paths, List<AnchorPoint?> Anchors) CurrentFrames(string key)
    {
        if (_staged.TryGetValue(key, out var staged))
            return (staged.ToList(), _anchors.TryGetValue(key, out var chosen) ? chosen.ToList() : new List<AnchorPoint?>());
        if (_pet.Animations.TryGetValue(key, out var anim))
            return (anim.Frames.Select(_store.FramePath).ToList(), anim.Anchors.ToList());
        return (new List<string>(), new List<AnchorPoint?>());
    }

    async Task EditFramesAsync(string key)
    {
        try
        {
            var (paths, anchors) = CurrentFrames(key);
            var label = AnimationSlots.All.First(s => s.Key == key).Label;
            var result = await new FramesWindow($"{label} frames", paths, anchors).ShowDialog<FrameEdit?>(this);
            if (result is null) return;

            _staged[key] = result.Paths;
            _anchors[key] = result.Anchors;
            RefreshCount(key);
        }
        catch (Exception ex) { _error.Text = $"Couldn't open frames: {ex.Message}"; }
    }

    void Apply()
    {
        try
        {
            var name = _name.Text?.Trim();
            if (!string.IsNullOrEmpty(name)) _pet.Name = name;
            _pet.Size = (int)(_size.Value ?? 0);
            _pet.Speed = (int)(_speed.Value ?? 0);
            _pet.WalkUrge = (int)(_urge.Value ?? 60);
            _pet.SitUrge = (int)(_sitUrge.Value ?? 0);
            _pet.LayUrge = (int)(_layUrge.Value ?? 0);
            _pet.SitSame = _sitSame.IsChecked == true;
            _pet.LaySame = _laySame.IsChecked == true;
            _pet.WalkOverTaskbar = _taskbar.IsChecked == true;
            _pet.Gravity = _gravity.IsChecked == true;
            _pet.ClimbEnabled = _climbOn.IsChecked == true;
            _pet.ClimbUrge = (int)(_climbUrge.Value ?? 0);
            _pet.SlopeSteepness = (int)(_slope.Value ?? 60);
            _pet.ClimbMode = ClimbModes[Math.Max(0, _climbMode.SelectedIndex)];

            foreach (var (key, _) in AnimationSlots.All)
            {
                var fps = (double)(_fps[key].Value ?? 8m);
                var mirror = _mirror[key].IsChecked == true;
                _anchors.TryGetValue(key, out var anchors);
                if (_staged.TryGetValue(key, out var paths))
                    _store.SetAnimation(_pet, key, paths, fps, anchors, mirror);
                else if (_pet.Animations.TryGetValue(key, out var anim))
                {
                    anim.Fps = fps;
                    anim.Mirror = mirror;
                    if (anchors is not null) anim.Anchors = anchors;
                }
            }

            _store.Save();
            Close(true);
        }
        catch (Exception ex)
        {
            _error.Text = $"Couldn't save: {ex.Message}";
        }
    }
}
