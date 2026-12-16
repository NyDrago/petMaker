using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace PetMaker;

public sealed class PetWindow : Window
{
    public const int DefaultSpeed = 70;
    const double GravityPull = 2000;

    readonly Random _rng = new();
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    readonly Stopwatch _clock = new();
    readonly ScaleTransform _flip = new(1, 1);
    readonly PetSprites _sprites;
    readonly Image _image;
    readonly double _scale;
    readonly double _boxW;
    readonly double _boxH;
    readonly double _speed;
    readonly double _urge;
    readonly double _sitUrge;
    readonly double _layUrge;
    readonly bool _sitSame;
    readonly bool _laySame;
    readonly bool _coverTaskbar;
    readonly bool _gravity;
    readonly bool _climbOn;
    readonly double _climbUrge;
    readonly string _climbMode;
    readonly double _slope;
    readonly double _maxAngle;
    readonly bool _directional;
    readonly bool _slightGravity;

    readonly Dictionary<string, byte[]?> _masks = new();
    IntPtr _xid;
    Clip? _shapeClip;
    int _shapeFrame = -1;
    bool _shapeFlip;
    byte[]? _shapeBits;
    PixelRect? _areaCache;
    long _areaStamp;

    Clip _clip;
    int _frame;
    double _frameTime;

    double _x;
    double _y;
    double _vy;
    double _dx = 1;
    double _dy;
    bool _walking = true;
    bool _faceLeft;
    bool _falling;
    string _pose = "idle";
    bool _dragging;
    double _timeLeft;
    Point _grab;
    PixelPoint _mouse;
    string _climbSlot = "";
    int _climbDir;
    bool _climbReverse;
    bool _reverse;
    bool _directionClip;
    bool _dropping;
    double _dropTarget;

    public PetWindow(PetSprites sprites, int size, bool coverTaskbar, bool gravity, int speed, int walkUrge = 60, int sitUrge = 0, int layUrge = 0, bool sitSame = true, bool laySame = true, bool climbEnabled = false, int climbUrge = 30, string climbMode = "separate", int slope = 60, bool directional = false, bool slightGravity = false)
    {
        _directional = directional;
        _slightGravity = slightGravity && !gravity;
        _climbOn = climbEnabled;
        _climbUrge = Math.Clamp(climbUrge, 0, 100) / 100.0;
        _climbMode = climbMode;
        _slope = Math.Clamp(slope, 0, 100) / 100.0;
        _maxAngle = _slope * Math.PI / 2;
        _sitSame = sitSame;
        _laySame = laySame;
        _sitUrge = Math.Clamp(sitUrge, 0, 100) / 100.0;
        _layUrge = Math.Clamp(layUrge, 0, 100) / 100.0;
        _urge = Math.Clamp(walkUrge, 0, 100) / 100.0;
        _sprites = sprites;
        _coverTaskbar = coverTaskbar;
        _gravity = gravity;
        _speed = speed;

        Title = "petmaker-pet";
        SystemDecorations = SystemDecorations.None;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        CanResize = false;
        SizeToContent = SizeToContent.WidthAndHeight;

        _scale = (double)size / Math.Max(1, sprites.BaseMaxSide);
        _boxW = Math.Max(1, Math.Round(sprites.MaxWidth * _scale));
        _boxH = Math.Max(1, Math.Round(sprites.MaxHeight * _scale));

        _image = new Image
        {
            Stretch = Stretch.Fill,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            RenderTransform = _flip,
        };
        Content = new Grid { Width = _boxW, Height = _boxH, Children = { _image } };

        _clip = sprites.Get("idle");
        ShowFrame();

        var close = new MenuItem { Header = "Close this pet" };
        close.Click += (_, _) => Close();
        var open = new MenuItem { Header = "Open Pet Maker" };
        open.Click += (_, _) => (Application.Current as App)?.ShowMain();
        ContextMenu = new ContextMenu { Items = { open, close } };

        PointerPressed += (_, e) =>
        {
            var point = e.GetCurrentPoint(this);
            if (!point.Properties.IsLeftButtonPressed) return;
            _climbDir = 0;
            _dragging = true;
            _grab = point.Position;
            _mouse = ScreenPoint(point.Position);
            e.Pointer.Capture(this);
        };

        PointerMoved += (_, e) =>
        {
            if (!_dragging) return;
            var pos = e.GetPosition(this);
            _mouse = ScreenPoint(pos);
            if (AnchorPx("drag") is { } hold)
            {
                Position = new PixelPoint(
                    _mouse.X - (int)Math.Round(hold.X),
                    _mouse.Y - (int)Math.Round(hold.Y));
                return;
            }

            var delta = pos - _grab;
            Position = new PixelPoint(
                Position.X + (int)Math.Round(delta.X * RenderScaling),
                Position.Y + (int)Math.Round(delta.Y * RenderScaling));
        };

        PointerReleased += (_, e) =>
        {
            if (!_dragging) return;
            _dragging = false;
            e.Pointer.Capture(null);
            _x = Position.X;
            _y = Position.Y;
            _vy = 0;
            _walking = false;
            _pose = "idle";
            _timeLeft = 0.6;
            _clock.Restart();
            if (_slightGravity) BeginDrop();
        };

        _timer.Tick += (_, _) => Step();
        Opened += (_, _) =>
        {
            _xid = InputShape.WindowId(this);
            if (WalkArea() is { } area)
            {
                var (w, h) = WindowPixels();
                _x = area.X + _rng.NextDouble() * Math.Max(0, area.Width - w);
                _y = _gravity
                    ? area.Bottom - h
                    : area.Y + _rng.NextDouble() * Math.Max(0, area.Height - h);
            }
            _clock.Restart();
            _timer.Start();
        };
        Closed += (_, _) =>
        {
            _timer.Stop();
            _sprites.Release();
        };
    }

    byte[]? MaskFor(string path, bool flip, int width, int height)
    {
        var key = $"{path}|{flip}|{width}|{height}";
        if (_masks.TryGetValue(key, out var cached)) return cached;

        var alpha = InputShape.LoadAlpha(path);
        if (alpha is null)
        {
            _masks[key] = null;
            return null;
        }

        foreach (var mirrored in new[] { false, true })
            _masks[$"{path}|{mirrored}|{width}|{height}"] = InputShape.BuildMask(alpha, width, height, mirrored);
        return _masks[key];
    }

    void UpdateShape()
    {
        if (_xid == IntPtr.Zero || _frame >= _clip.Paths.Length) return;

        var flip = _flip.ScaleX < 0;
        if (ReferenceEquals(_clip, _shapeClip) && _frame == _shapeFrame && flip == _shapeFlip) return;
        _shapeClip = _clip;
        _shapeFrame = _frame;
        _shapeFlip = flip;

        var path = _clip.Paths[_frame];
        if (string.IsNullOrEmpty(path))
        {
            _shapeBits = null;
            InputShape.Clear(_xid);
            return;
        }

        var width = Math.Max(1, (int)Math.Round(_image.Width * RenderScaling));
        var height = Math.Max(1, (int)Math.Round(_image.Height * RenderScaling));
        if (MaskFor(path, flip, width, height) is not { } bits) return;
        if (_shapeBits is not null && bits.AsSpan().SequenceEqual(_shapeBits)) return;

        _shapeBits = bits;
        var (w, h) = WindowPixels();
        InputShape.Apply(_xid, bits, width, height, (w - width) / 2, h - height);
    }

    PixelPoint ScreenPoint(Point p) => new(
        Position.X + (int)Math.Round(p.X * RenderScaling),
        Position.Y + (int)Math.Round(p.Y * RenderScaling));

    Point? AnchorPx(string slot)
    {
        if (!ReferenceEquals(_clip, _sprites.Get(slot))) return null;
        if (_frame >= _clip.Anchors.Length || _clip.Anchors[_frame] is not { } anchor) return null;

        var bitmap = _clip.Frames[_frame];
        var imgW = Math.Max(1, Math.Round(bitmap.PixelSize.Width * _scale));
        var imgH = Math.Max(1, Math.Round(bitmap.PixelSize.Height * _scale));
        var ax = _flip.ScaleX < 0 ? 1 - anchor.X : anchor.X;
        var x = (_boxW - imgW) / 2 + ax * imgW;
        var y = _boxH - imgH + anchor.Y * imgH;
        return new Point(x * RenderScaling, y * RenderScaling);
    }

    double? RestOffset()
    {
        if (_walking || _falling) return null;
        if (_pose != "sit" && _pose != "lay") return null;
        return AnchorPx(_pose)?.Y;
    }

    void ApplyFlip() => _flip.ScaleX = ((!_directionClip && _faceLeft) ^ _clip.Mirror) ? -1 : 1;

    void ShowFrame()
    {
        var bitmap = _clip.Frames[_frame];
        _image.Source = bitmap;
        ApplyFlip();
        _image.Width = Math.Max(1, Math.Round(bitmap.PixelSize.Width * _scale));
        _image.Height = Math.Max(1, Math.Round(bitmap.PixelSize.Height * _scale));
    }

    void UpdateAnimation(string slot, double dt, bool reverse = false)
    {
        var next = _sprites.Get(slot);
        if (!ReferenceEquals(next, _clip) || reverse != _reverse)
        {
            if (_clip.Rotated || next.Rotated)
            {
                var from = _clip.Frames[Math.Min(_frame, _clip.Frames.Length - 1)].PixelSize.Height / 2.0;
                var to = next.Frames[reverse ? next.Frames.Length - 1 : 0].PixelSize.Height / 2.0;
                _y += (to - from) * _scale * RenderScaling;
            }

            _clip = next;
            _reverse = reverse;
            _directionClip = AnimationSlots.IsDirection(slot) && _sprites.Has(slot);
            _frame = reverse ? next.Frames.Length - 1 : 0;
            _frameTime = 0;
            ShowFrame();
            return;
        }

        if (_clip.Frames.Length < 2) return;

        var interval = 1.0 / _clip.Fps;
        _frameTime += dt;
        if (_frameTime < interval) return;

        var advance = (int)(_frameTime / interval);
        _frameTime -= advance * interval;
        var count = _clip.Frames.Length;
        _frame = reverse
            ? (((_frame - advance) % count) + count) % count
            : (_frame + advance) % count;
        ShowFrame();
    }

    PixelRect? WalkArea()
    {
        var now = Environment.TickCount64;
        if (_areaCache is { } cached && now - _areaStamp < 500) return cached;

        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null) return null;
        _areaStamp = now;
        _areaCache = _coverTaskbar ? screen.Bounds : screen.WorkingArea;
        return _areaCache;
    }

    (int, int) WindowPixels()
    {
        var w = Bounds.Width > 0 ? Bounds.Width : _boxW;
        var h = Bounds.Height > 0 ? Bounds.Height : _boxH;
        return ((int)Math.Round(w * RenderScaling), (int)Math.Round(h * RenderScaling));
    }

    void SetHeading(double dx, double dy)
    {
        _dx = dx;
        _dy = dy;
        if (Math.Abs(dx) <= 0.05) return;
        _faceLeft = dx < 0;
        ApplyFlip();
    }

    string DirectionSlot()
    {
        var angle = Math.Atan2(_dy, _dx) * 180 / Math.PI;
        var key = (int)Math.Round(angle / 45.0) switch
        {
            -3 => "walkupleft",
            -2 => "walkup",
            -1 => "walkupright",
            1 => "walkdownright",
            2 => "walkdown",
            3 => "walkdownleft",
            _ => "walk",
        };
        return _sprites.Has(key) ? key : "walk";
    }

    bool StartClimb(double minY, double maxY)
    {
        var room = 60 * RenderScaling;
        var canUp = _climbMode != "down" && _y - minY > room;
        var canDown = _climbMode != "up" && maxY - _y > room;
        if (!canUp && !canDown) return false;

        var dir = canUp && canDown ? (_rng.NextDouble() < 0.5 ? -1 : 1) : canUp ? -1 : 1;
        _climbDir = dir;
        _climbReverse = dir == 1 && _climbMode == "reversed";
        _climbSlot = dir == -1 || _climbMode == "reversed" ? "climbup" : "climbdown";

        _walking = true;
        _pose = "idle";
        _timeLeft = 2 + _rng.NextDouble() * 3;
        SetHeading(0, dir);
        return true;
    }

    bool ClimbFinished()
    {
        if (_timeLeft > 0) return false;
        var count = _clip.Frames.Length;
        if (count < 2) return true;
        var last = _reverse ? 0 : count - 1;
        return _frame == last || _timeLeft < -(count / _clip.Fps + 0.5);
    }

    void EndClimb()
    {
        if (AnchorPx(_climbSlot) is { } end)
        {
            _x += end.X - _boxW / 2 * RenderScaling;
            _y += end.Y - _boxH * RenderScaling;
        }

        _climbDir = 0;
        _walking = false;
        _pose = "idle";
        _timeLeft = 0.4;
    }

    void NextState(bool canRest, bool onTaskbar, double minY, double maxY)
    {
        if (!_gravity && _climbOn && _climbUrge > 0 && _rng.NextDouble() < _climbUrge && StartClimb(minY, maxY)) return;

        if (_urge <= 0 || (_walking && _rng.NextDouble() < 1 - _urge))
        {
            _walking = false;
            _pose = "idle";
            if (canRest)
            {
                var roll = _rng.NextDouble();
                if (roll < _sitUrge)
                    _pose = onTaskbar || _sitSame || !_sprites.Has("sitfree") ? "sit" : "sitfree";
                else if (roll < _sitUrge + _layUrge)
                    _pose = onTaskbar || _laySame || !_sprites.Has("layfree") ? "lay" : "layfree";
            }

            _timeLeft = _pose switch
            {
                "sit" or "sitfree" => 4 + _rng.NextDouble() * 6,
                "lay" or "layfree" => 6 + _rng.NextDouble() * 8,
                _ => (1 + _rng.NextDouble() * 2) * Math.Max(0.3, (1 - _urge) / 0.4),
            };
            return;
        }

        _pose = "idle";
        _walking = true;
        var walkScale = _urge / 0.6;
        _timeLeft = Math.Max(0.5, (2 + _rng.NextDouble() * 4) * walkScale);
        if (_gravity)
        {
            SetHeading(_rng.NextDouble() < 0.5 ? -1 : 1, 0);
        }
        else if (_directional)
        {
            var angle = _rng.NextDouble() * 2 * Math.PI;
            SetHeading(Math.Cos(angle), Math.Sin(angle));
        }
        else
        {
            var tilt = _rng.NextDouble() * _maxAngle;
            var side = _rng.NextDouble() < 0.5 ? -1 : 1;
            var rise = _rng.NextDouble() < 0.5 ? -1 : 1;
            SetHeading(side * Math.Cos(tilt), rise * Math.Sin(tilt));
        }
    }

    void StepGravity(double dt, double minX, double maxX, double floorY)
    {
        if (_y < floorY - 0.5)
        {
            _falling = true;
            _vy += GravityPull * RenderScaling * dt;
            _y += _vy * dt;
            if (_y >= floorY)
            {
                _y = floorY;
                _vy = 0;
                _falling = false;
            }
            return;
        }

        _falling = false;
        _y = floorY;
        _vy = 0;
        if (!_walking) return;

        _x += _dx * _speed * RenderScaling * dt;
        if (_x <= minX) { _x = minX; SetHeading(1, 0); }
        else if (_x >= maxX) { _x = maxX; SetHeading(-1, 0); }
    }

    void StepFree(double dt, double minX, double maxX, double minY, double maxY)
    {
        _falling = false;
        if (!_walking) return;

        _x += _dx * _speed * RenderScaling * dt;
        _y += _dy * _speed * RenderScaling * dt;

        if (_x <= minX) { _x = minX; SetHeading(Math.Abs(_dx), _dy); }
        else if (_x >= maxX) { _x = maxX; SetHeading(-Math.Abs(_dx), _dy); }

        if (_y <= minY)
        {
            _y = minY;
            if (_climbDir != 0) _timeLeft = Math.Min(_timeLeft, 0);
            else _dy = Math.Abs(_dy);
        }
        else if (_y >= maxY)
        {
            _y = maxY;
            if (_climbDir != 0) _timeLeft = Math.Min(_timeLeft, 0);
            else _dy = -Math.Abs(_dy);
        }
    }

    void BeginDrop()
    {
        if (WalkArea() is not { } area) return;

        var (_, h) = WindowPixels();
        var floor = Math.Max(area.Y, area.Bottom - h);
        var remaining = floor - _y;
        if (remaining < 1) return;

        var minimum = Math.Min(remaining, Math.Max(60 * RenderScaling, remaining * 0.2));
        _dropTarget = _y + minimum + _rng.NextDouble() * (remaining - minimum);
        _dropping = true;
        _falling = true;
        _vy = 0;
    }

    void StepDrop(double dt)
    {
        _falling = true;
        _vy += GravityPull * RenderScaling * dt;
        _y += _vy * dt;
        if (_y < _dropTarget) return;

        _y = _dropTarget;
        _vy = 0;
        _falling = false;
        _dropping = false;
        _walking = false;
        _pose = "idle";
        _timeLeft = 0.5;
    }

    void Step()
    {
        var dt = Math.Min(_clock.Elapsed.TotalSeconds, 0.1);
        _clock.Restart();

        if (_dragging)
        {
            UpdateAnimation("drag", dt);
            if (AnchorPx("drag") is { } hold)
                Position = new PixelPoint(
                    _mouse.X - (int)Math.Round(hold.X),
                    _mouse.Y - (int)Math.Round(hold.Y));
            UpdateShape();
            return;
        }
        if (WalkArea() is not { } area) return;

        var (w, h) = WindowPixels();
        var minX = area.X;
        var maxX = Math.Max(minX, area.Right - w);
        var minY = area.Y;
        var maxY = Math.Max(minY, area.Bottom - h);

        _timeLeft -= dt;
        if (_climbDir != 0)
        {
            if (ClimbFinished()) EndClimb();
        }
        else if (_timeLeft <= 0 && !_dropping)
        {
            var grounded = !_gravity || (!_falling && _y >= maxY - 0.5);
            NextState(grounded, _gravity && !_coverTaskbar && grounded, minY, maxY);
        }

        double lowY = maxY;
        var resting = false;
        if (_gravity && !_coverTaskbar && RestOffset() is { } offset)
        {
            var screenBottom = (Screens.ScreenFromWindow(this) ?? Screens.Primary)?.Bounds.Bottom ?? area.Bottom;
            lowY = Math.Max(maxY, Math.Min(area.Bottom - offset, screenBottom - h));
            resting = true;
        }

        if (_dropping) StepDrop(dt);
        else if (resting)
        {
            _falling = false;
            _vy = 0;
            _y = lowY;
        }
        else if (_gravity) StepGravity(dt, minX, maxX, maxY);
        else StepFree(dt, minX, maxX, minY, maxY);

        _x = Math.Clamp(_x, minX, maxX);
        _y = Math.Clamp(_y, minY, lowY);

        var target = new PixelPoint((int)Math.Round(_x), (int)Math.Round(_y));
        if (target != Position) Position = target;

        var climbing = _climbDir != 0;
        var hasClimbClip = climbing && _sprites.Has(_climbSlot);
        var slot = _falling ? "fall" : climbing ? (hasClimbClip ? _climbSlot : "walk") : _walking ? (_directional ? DirectionSlot() : "walk") : _pose;
        UpdateAnimation(slot, dt, hasClimbClip && _climbReverse);
        UpdateShape();
    }
}
