using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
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
    readonly CheckBox _slight;
    readonly CheckBox _directional;
    readonly TextBlock _slopeNote;
    readonly Dictionary<string, ComboBox> _dirSource = new();
    readonly Dictionary<string, NumericUpDown> _dirRotation = new();
    readonly Dictionary<string, CheckBox> _dirFlipX = new();
    readonly Dictionary<string, CheckBox> _dirFlipY = new();
    readonly Dictionary<string, List<string>> _dirKeys = new();
    readonly Dictionary<string, Action> _dirRefresh = new();
    readonly Dictionary<string, Bitmap?> _previewBitmaps = new();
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
        _slight = new CheckBox { IsChecked = pet.SlightGravity && !pet.Gravity };
        _directional = new CheckBox { IsChecked = pet.Directional };
        _slopeNote = new TextBlock
        {
            Text = "Locked: directional walking allows every direction.",
            Opacity = 0.7,
            VerticalAlignment = VerticalAlignment.Center,
            IsVisible = false,
        };
        _slight.IsEnabled = _gravity.IsChecked != true;
        _gravity.IsEnabled = _slight.IsChecked != true;
        _gravity.IsCheckedChanged += (_, _) =>
        {
            if (_gravity.IsChecked == true) _slight.IsChecked = false;
            _slight.IsEnabled = _gravity.IsChecked != true;
        };
        _slight.IsCheckedChanged += (_, _) =>
        {
            if (_slight.IsChecked == true) _gravity.IsChecked = false;
            _gravity.IsEnabled = _slight.IsChecked != true;
        };
        _error = new TextBlock { Foreground = Brushes.IndianRed, TextWrapping = TextWrapping.Wrap };

        var grid = NewForm();
        AddFormRow(grid, "Name", _name);
        AddFormRow(grid, "Size (px, largest frame)", _size);
        AddFormRow(grid, "Walk speed (px/second)", _speed);
        AddFormRow(grid, "Walk urge (0 = always idle, 100 = always walking)", _urge);
        AddFormRow(grid, "Slope steepness (how steeply walking can go up or down, 0 = flat)", new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { _slope, _slopeNote },
        });
        AddFormRow(grid, "Can cover the taskbar", _taskbar);
        AddFormRow(grid, "Gravity (falls and stays on the bottom)", _gravity);

        var info = new Button
        {
            Content = "i",
            Width = 28,
            Height = 28,
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Flyout = new Flyout
            {
                Content = new TextBlock
                {
                    Text = "Slight gravity: when you pick a pet up and let go, it falls with its fall animation, but only part of the way. It lands on a random lower spot, never too close to where you dropped it. After landing it walks around the whole screen again as usual, with no floor. It can't be combined with normal gravity, which makes pets fall all the way and stay on the bottom, so turning one on turns the other off.",
                    MaxWidth = 340,
                    TextWrapping = TextWrapping.Wrap,
                },
            },
        };
        AddFormRow(grid, "Slight gravity (dropped pets fall part of the way)", new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { _slight, info },
        });

        AddSpanned(grid, new TextBlock
        {
            Text = "Animations",
            FontWeight = FontWeight.Bold,
            Margin = new Thickness(0, 8, 0, 0),
        });

        foreach (var (key, label) in AnimationSlots.All)
            if (!AnimationSlots.IsRest(key) && !AnimationSlots.IsClimb(key) && !AnimationSlots.IsDirection(key))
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

        var general = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new StackPanel { Margin = new Thickness(16), Spacing = 16, Children = { grid } },
        };

        var directional = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new StackPanel { Margin = new Thickness(16), Spacing = 16, Children = { BuildDirectionalTab() } },
        };

        var tabs = new TabControl();
        tabs.Items.Add(new TabItem { Header = "General", Content = general });
        tabs.Items.Add(new TabItem { Header = "Directional walking", Content = directional });

        _error.Margin = new Thickness(16, 0);
        var root = new Grid { RowDefinitions = new RowDefinitions("*,Auto,Auto") };
        Grid.SetRow(tabs, 0);
        Grid.SetRow(_error, 1);
        Grid.SetRow(buttons, 2);
        root.Children.Add(tabs);
        root.Children.Add(_error);
        root.Children.Add(buttons);
        Content = root;

        Closed += (_, _) =>
        {
            foreach (var bitmap in _previewBitmaps.Values) bitmap?.Dispose();
        };
    }

    Control BuildDirectionalTab()
    {
        var form = NewForm();
        AddFormRow(form, "Enable directional walking (needs gravity off)", _directional);

        var intro = new TextBlock
        {
            Text = "When this is on, pets walk in every direction and play the animation that matches. Slope steepness is locked because every direction is allowed. Left and right use the normal walk animation. For each direction use its own frames, or copy another animation rotated and mirrored. The arrow shows which way the pet moves, and the preview shows how a copied animation will look.",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.7,
        };

        var cards = new StackPanel { Spacing = 12 };
        foreach (var (key, label, arrow, angle) in AnimationSlots.Directions)
            cards.Children.Add(BuildDirection(key, label, arrow, angle));

        void Refresh()
        {
            var on = _directional.IsChecked == true;
            cards.IsEnabled = on;
            _slope.IsEnabled = !on;
            _slopeNote.IsVisible = on;
        }

        _directional.IsCheckedChanged += (_, _) => Refresh();
        Refresh();

        return new StackPanel { Spacing = 12, Children = { form, intro, cards } };
    }

    Control BuildDirection(string key, string label, string arrow, double angle)
    {
        var own = BuildSlot(key);

        var keys = new List<string> { "own", "walk" };
        keys.AddRange(AnimationSlots.Directions.Select(d => d.Key).Where(k => k != key));
        _dirKeys[key] = keys;
        var names = keys.Select(k => k switch
        {
            "own" => "Own frames",
            "walk" => "Copy of Walk (left and right)",
            _ => "Copy of " + AnimationSlots.Directions.First(d => d.Key == k).Label,
        }).ToArray();

        _pet.Directions.TryGetValue(key, out var saved);
        var source = new ComboBox
        {
            ItemsSource = names,
            SelectedIndex = Math.Max(0, keys.IndexOf(saved?.Source ?? "own")),
            MinWidth = 260,
        };
        var rotation = new NumericUpDown
        {
            Minimum = -180,
            Maximum = 180,
            Increment = 5,
            Value = (decimal)(saved?.Rotation ?? 0),
            FormatString = "0",
            MinWidth = 120,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        var flipX = new CheckBox { Content = "Mirror left-right", IsChecked = saved?.FlipX == true };
        var flipY = new CheckBox { Content = "Mirror up-down", IsChecked = saved?.FlipY == true };
        _dirSource[key] = source;
        _dirRotation[key] = rotation;
        _dirFlipX[key] = flipX;
        _dirFlipY[key] = flipY;

        var preview = new Image { Width = 88, Height = 88, Stretch = Stretch.Uniform };
        var copyPanel = new StackPanel
        {
            Spacing = 6,
            Children = { Labeled("Rotate (degrees)", rotation), flipX, flipY },
        };

        void Refresh()
        {
            var copy = source.SelectedIndex > 0;
            own.IsVisible = !copy;
            copyPanel.IsVisible = copy;

            var sourceKey = copy ? keys[source.SelectedIndex] : key;
            _previewBitmaps.TryGetValue(key, out var old);
            Bitmap? bitmap = null;
            if (FirstFramePath(sourceKey) is { } path)
            {
                try { bitmap = new Bitmap(path); }
                catch { }
            }
            preview.Source = bitmap;
            _previewBitmaps[key] = bitmap;
            old?.Dispose();

            preview.RenderTransform = new TransformGroup
            {
                Children =
                {
                    new ScaleTransform(copy && flipX.IsChecked == true ? -1 : 1, copy && flipY.IsChecked == true ? -1 : 1),
                    new RotateTransform(copy ? (double)(rotation.Value ?? 0) : 0),
                },
            };
        }

        source.SelectionChanged += (_, _) =>
        {
            if (source.SelectedIndex > 0)
            {
                var from = keys[source.SelectedIndex];
                var fromAngle = from == "walk" ? 0 : AnimationSlots.Directions.First(d => d.Key == from).Angle;
                rotation.Value = (decimal)NormalizeAngle(angle - fromAngle);
            }
            Refresh();
        };
        rotation.ValueChanged += (_, _) => Refresh();
        flipX.IsCheckedChanged += (_, _) => Refresh();
        flipY.IsCheckedChanged += (_, _) => Refresh();
        _dirRefresh[key] = Refresh;
        Refresh();

        var arrowBox = new StackPanel
        {
            Spacing = 2,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = arrow, FontSize = 40, HorizontalAlignment = HorizontalAlignment.Center },
                new TextBlock { Text = $"Moves {label.ToLowerInvariant()}", HorizontalAlignment = HorizontalAlignment.Center },
            },
        };
        var previewBox = new Border
        {
            Width = 96,
            Height = 96,
            ClipToBounds = true,
            BorderBrush = Brushes.Gray,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Child = preview,
        };
        var right = new StackPanel { Spacing = 8, Children = { Labeled("Animation", source), own, copyPanel } };

        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*"), ColumnSpacing = 16 };
        Grid.SetColumn(arrowBox, 0);
        Grid.SetColumn(previewBox, 1);
        Grid.SetColumn(right, 2);
        row.Children.Add(arrowBox);
        row.Children.Add(previewBox);
        row.Children.Add(right);

        return new Border
        {
            Padding = new Thickness(12),
            BorderBrush = Brushes.Gray,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Child = row,
        };
    }

    static Control Labeled(string text, Control control) => new StackPanel
    {
        Orientation = Orientation.Horizontal,
        Spacing = 8,
        Children = { new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center }, control },
    };

    static double NormalizeAngle(double degrees)
    {
        degrees %= 360;
        if (degrees > 180) degrees -= 360;
        if (degrees <= -180) degrees += 360;
        return degrees;
    }

    string? FirstFramePath(string sourceKey)
    {
        if (_staged.TryGetValue(sourceKey, out var staged))
            return staged.Count > 0 ? staged[0] : sourceKey == "walk" ? _store.ImagePath(_pet) : null;
        if (_pet.Animations.TryGetValue(sourceKey, out var anim) && anim.Frames.Count > 0)
            return _store.FramePath(anim.Frames[0]);
        return sourceKey == "walk" ? _store.ImagePath(_pet) : null;
    }

    void RefreshDirections()
    {
        foreach (var refresh in _dirRefresh.Values) refresh();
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
            Text = "Climbs go straight up or down, for pets that can't walk steeply. Use Set point… on a climb animation to mark where the pet should stand when the climb ends. The pet moves there when the animation finishes so nothing jumps. Mark the last frame, and the first frame too when one animation is played backwards. Frames without a point leave the pet where it is.",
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
            RefreshDirections();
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
            RefreshDirections();
        }
        catch (Exception ex) { _error.Text = $"Couldn't open frames: {ex.Message}"; }
    }

    void Apply()
    {
        try
        {
            foreach (var (key, label, _, _) in AnimationSlots.Directions)
            {
                var chosen = _dirKeys[key][Math.Max(0, _dirSource[key].SelectedIndex)];
                if (chosen is "own" or "walk" || _dirSource[chosen].SelectedIndex <= 0) continue;
                var chosenLabel = AnimationSlots.Directions.First(d => d.Key == chosen).Label;
                _error.Text = $"{label} copies {chosenLabel}, which is itself a copy. Copy a direction that has its own frames.";
                return;
            }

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
            _pet.Directional = _directional.IsChecked == true;
            _pet.SlightGravity = _slight.IsChecked == true && _gravity.IsChecked != true;
            foreach (var (key, _, _, _) in AnimationSlots.Directions)
            {
                _pet.Directions[key] = new DirectionDef
                {
                    Source = _dirKeys[key][Math.Max(0, _dirSource[key].SelectedIndex)],
                    Rotation = (double)(_dirRotation[key].Value ?? 0),
                    FlipX = _dirFlipX[key].IsChecked == true,
                    FlipY = _dirFlipY[key].IsChecked == true,
                };
            }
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
