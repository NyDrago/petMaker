using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;

namespace PetMaker;

public sealed record FrameEdit(List<string> Paths, List<AnchorPoint?> Anchors);

public sealed class FramesWindow : Window
{
    sealed class Item
    {
        public Item(string path, Bitmap bitmap, AnchorPoint? anchor)
        {
            Path = path;
            Bitmap = bitmap;
            Anchor = anchor;
        }

        public string Path { get; }
        public Bitmap Bitmap { get; }
        public AnchorPoint? Anchor { get; }
    }

    readonly List<Item> _items = new();
    readonly WrapPanel _panel = new() { Orientation = Orientation.Horizontal };
    readonly TextBlock _info = new() { Opacity = 0.7 };
    readonly TextBlock _error = new() { Foreground = Brushes.IndianRed, TextWrapping = TextWrapping.Wrap };
    readonly Button _left = new() { Content = "‹ Move left" };
    readonly Button _right = new() { Content = "Move right ›" };
    readonly Button _remove = new() { Content = "Remove" };
    int _selected = -1;

    public FramesWindow(string title, IReadOnlyList<string> paths, IReadOnlyList<AnchorPoint?> anchors)
    {
        Title = title;
        Width = 640;
        Height = 480;
        MinWidth = 460;
        MinHeight = 340;
        CanResize = true;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        try
        {
            for (var i = 0; i < paths.Count; i++)
                _items.Add(new Item(paths[i], new Bitmap(paths[i]), i < anchors.Count ? anchors[i] : null));
        }
        catch
        {
            DisposeAll();
            throw;
        }

        var add = new Button { Content = "Add frames…" };
        add.Click += async (_, _) => await AddAsync();
        _left.Click += (_, _) => Move(-1);
        _right.Click += (_, _) => Move(1);
        _remove.Click += (_, _) => RemoveSelected();
        var clear = new Button { Content = "Remove all" };
        clear.Click += (_, _) => RemoveAll();

        var cancel = new Button { Content = "Cancel" };
        cancel.Click += (_, _) => Close(null);
        var ok = new Button { Content = "OK" };
        ok.Click += (_, _) => Close(new FrameEdit(
            _items.Select(i => i.Path).ToList(),
            _items.Select(i => i.Anchor).ToList()));

        var hint = new TextBlock
        {
            Text = "Frames play in this order, left to right and then down. Click a frame to select it, then move or remove it.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(16, 16, 16, 8),
        };

        var scroll = new ScrollViewer
        {
            Margin = new Thickness(12, 0),
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            Content = _panel,
        };

        var tools = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { add, _left, _right, _remove, clear },
        };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Children = { cancel, ok },
        };

        var footer = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 10,
            Children = { _info, _error, tools, buttons },
        };

        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        Grid.SetRow(hint, 0);
        Grid.SetRow(scroll, 1);
        Grid.SetRow(footer, 2);
        root.Children.Add(hint);
        root.Children.Add(scroll);
        root.Children.Add(footer);
        Content = root;

        Closed += (_, _) => DisposeAll();

        Rebuild();
    }

    void DisposeAll()
    {
        foreach (var item in _items) item.Bitmap.Dispose();
    }

    void Rebuild()
    {
        _panel.Children.Clear();
        for (var i = 0; i < _items.Count; i++)
        {
            var index = i;
            var card = new Border
            {
                Width = 104,
                Margin = new Thickness(4),
                Padding = new Thickness(4),
                BorderThickness = new Thickness(2),
                Background = new SolidColorBrush(Color.FromArgb(40, 128, 128, 128)),
                Child = new StackPanel
                {
                    Spacing = 4,
                    Children =
                    {
                        new Image { Source = _items[i].Bitmap, Width = 88, Height = 88, Stretch = Stretch.Uniform },
                        new TextBlock { Text = $"{i + 1}", HorizontalAlignment = HorizontalAlignment.Center },
                    },
                },
            };
            card.PointerPressed += (_, _) =>
            {
                _selected = index;
                UpdateSelection();
            };
            _panel.Children.Add(card);
        }
        UpdateSelection();
    }

    void UpdateSelection()
    {
        for (var i = 0; i < _panel.Children.Count; i++)
            if (_panel.Children[i] is Border card)
                card.BorderBrush = i == _selected ? Brushes.DodgerBlue : Brushes.Transparent;

        _left.IsEnabled = _selected > 0;
        _right.IsEnabled = _selected >= 0 && _selected < _items.Count - 1;
        _remove.IsEnabled = _selected >= 0;
        _info.Text = _items.Count == 0
            ? "No frames yet. Use Add frames… to pick some."
            : $"{_items.Count} frame(s)";
    }

    void Move(int step)
    {
        var target = _selected + step;
        if (_selected < 0 || target < 0 || target >= _items.Count) return;
        (_items[_selected], _items[target]) = (_items[target], _items[_selected]);
        _selected = target;
        Rebuild();
    }

    void RemoveSelected()
    {
        if (_selected < 0 || _selected >= _items.Count) return;
        _items[_selected].Bitmap.Dispose();
        _items.RemoveAt(_selected);
        _selected = Math.Min(_selected, _items.Count - 1);
        Rebuild();
    }

    void RemoveAll()
    {
        DisposeAll();
        _items.Clear();
        _selected = -1;
        Rebuild();
    }

    async Task AddAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Pick frames to add",
            AllowMultiple = true,
            FileTypeFilter = new[] { FilePickerFileTypes.ImageAll },
        });

        var picked = files
            .Select(f => f.TryGetLocalPath())
            .Where(p => p is not null)
            .Select(p => p!)
            .ToList();
        if (picked.Count == 0) return;

        picked.Sort(NaturalCompare);
        _error.Text = "";
        foreach (var path in picked)
        {
            try { _items.Add(new Item(path, new Bitmap(path), null)); }
            catch (Exception ex) { _error.Text = $"Couldn't load {Path.GetFileName(path)}: {ex.Message}"; }
        }

        _selected = _items.Count - 1;
        Rebuild();
    }

    static int NaturalCompare(string left, string right)
    {
        var a = Path.GetFileName(left);
        var b = Path.GetFileName(right);
        int i = 0, j = 0;

        while (i < a.Length && j < b.Length)
        {
            if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
            {
                int si = i, sj = j;
                while (i < a.Length && char.IsDigit(a[i])) i++;
                while (j < b.Length && char.IsDigit(b[j])) j++;
                var na = a[si..i].TrimStart('0');
                var nb = b[sj..j].TrimStart('0');
                if (na.Length != nb.Length) return na.Length - nb.Length;
                var digits = string.CompareOrdinal(na, nb);
                if (digits != 0) return digits;
            }
            else
            {
                var c = char.ToUpperInvariant(a[i]).CompareTo(char.ToUpperInvariant(b[j]));
                if (c != 0) return c;
                i++;
                j++;
            }
        }
        return (a.Length - i) - (b.Length - j);
    }
}
