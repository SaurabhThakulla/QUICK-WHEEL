using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using QuickWheel.Models;
using QuickWheel.Services;

namespace QuickWheel.Controls;

public sealed class RadialWheelControl : FrameworkElement
{
    private static readonly DependencyProperty SelectionPulseProperty = DependencyProperty.Register(
        nameof(SelectionPulse), typeof(double), typeof(RadialWheelControl),
        new FrameworkPropertyMetadata(1d, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty ChildRevealProperty = DependencyProperty.Register(
        nameof(ChildReveal), typeof(double), typeof(RadialWheelControl),
        new FrameworkPropertyMetadata(1d, FrameworkPropertyMetadataOptions.AffectsRender));

    private double SelectionPulse { get => (double)GetValue(SelectionPulseProperty); set => SetValue(SelectionPulseProperty, value); }
    private double ChildReveal { get => (double)GetValue(ChildRevealProperty); set => SetValue(ChildRevealProperty, value); }
    private const double OuterChildSegmentDegrees = 36;
    private const double OuterArcMinSweepDegrees = 48;
    private const double OuterArcMaxSweepDegrees = 150;

    private readonly IconService _iconService = new();
    private WheelDefinition? _wheel;
    private IReadOnlyList<WheelSlot>? _activeSlots;
    private WheelSlot? _activeParent;
    private int _activeParentIndex = -1;
    private AppearanceSettings _appearance = new();
    private SlotRing? _selectedRing;
    private int _selectedIndex = -1;
    private int _wheelPosition = 1;
    private int _wheelCount = 1;
    private Point? _pointerPoint;
    private int _hoveredHubAction;
    private bool _playSelectionSound;
    private bool _centerActsAsBack;
    private string _previousWheelName = string.Empty;
    private string _nextWheelName = string.Empty;

    public event Action<WheelSlot?>? SlotClicked;
    public event Action? CancelRequested;
    public event Action<int>? WheelSwitchRequested;
    public event Action<string>? PointerDiagnosticsChanged;
    public event Action? SelectionChanged;

    public int SelectedIndex => _selectedIndex;
    public SlotRing? SelectedRing => _selectedRing;

    public RadialWheelControl()
    {
        SnapsToDevicePixels = true;
        Focusable = true;
        MouseMove += OnMouseMove;
        MouseLeftButtonUp += OnMouseLeftButtonUp;
    }

    public void SetWheel(
        WheelDefinition wheel,
        AppearanceSettings appearance,
        double? diameterOverride = null,
        int wheelPosition = 1,
        int wheelCount = 1,
        bool playSelectionSound = false,
        string? previousWheelName = null,
        string? nextWheelName = null)
    {
        _wheel = wheel;
        _wheel.Normalize();
        _appearance = appearance;
        _selectedRing = null;
        _selectedIndex = -1;
        _wheelPosition = Math.Max(1, wheelPosition);
        _wheelCount = Math.Max(1, wheelCount);
        _playSelectionSound = playSelectionSound;
        _previousWheelName = previousWheelName ?? string.Empty;
        _nextWheelName = nextWheelName ?? string.Empty;
        _iconService.ClearCache();
        _activeSlots = wheel.Slots;
        _activeParent = null;
        _activeParentIndex = -1;

        var diameter = diameterOverride ?? appearance.WheelDiameter;
        Width = diameter;
        Height = diameter;
        InvalidateVisual();
    }

    public WheelSlot? GetSelectedSlot()
    {
        if (_wheel is null || _selectedRing is null || _selectedIndex < 0)
        {
            return null;
        }

        var slots = _selectedRing == SlotRing.Main
            ? (_activeSlots ?? _wheel.Slots)
            : (_activeParent?.Children ?? _wheel.OuterSlots);
        return _selectedIndex < slots.Count ? slots[_selectedIndex] : null;
    }

    public void SetSelectionFromVector(double x, double y)
    {
        if (_wheel is null || Math.Sqrt(x * x + y * y) < _appearance.CenterDeadZone * 1.5)
        {
            SetSelection(null, -1);
            return;
        }

        var degrees = NormalizeDegrees(Math.Atan2(y, x) * 180 / Math.PI + 90);
        var slots = _activeSlots ?? _wheel.Slots;
        var index = (int)(degrees / (360d / slots.Count));
        SetSelection(SlotRing.Main, Math.Clamp(index, 0, slots.Count - 1));
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);

        if (_wheel is null || _wheel.Slots.Count == 0)
        {
            return;
        }

        var diameter = Math.Min(ActualWidth, ActualHeight);
        if (diameter <= 0)
        {
            return;
        }

        var scale = diameter / 720d;
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        var hubRadius = diameter * _appearance.CenterDeadZone;
        var mainOuterRadius = diameter * 0.355;
        var outerInnerRadius = diameter * 0.385;
        var outerOuterRadius = diameter * 0.485;
        // GTA-style HUD palette: almost-black translucent wheel with a warm
        // amber/yellow active wedge instead of the old blue neon treatment.
        var accent = _appearance.ColorBlindFriendly
            ? Color.FromRgb(0, 174, 239)
            : Color.FromRgb(255, 193, 7);

        if (_appearance.ShowCursorGuide && _pointerPoint is Point pointer && _selectedRing is not null)
        {
            drawingContext.DrawLine(
                new Pen(new SolidColorBrush(Color.FromArgb(155, accent.R, accent.G, accent.B)), 2 * scale),
                center,
                pointer);
        }

        // The child/outer ring is opt-in: an empty ring must not appear around
        // the parent wheel just because the configured slot count is non-zero.
        if (_activeParent is not null && _activeParent.Children.Any(slot => !slot.IsEmpty))
        {
            DrawOuterRing(
                drawingContext,
                center,
                outerInnerRadius,
                outerOuterRadius,
                accent,
                scale);
        }

        DrawMainRing(
            drawingContext,
            center,
            hubRadius,
            mainOuterRadius,
            accent,
            scale);

        DrawCenterHub(drawingContext, center, hubRadius, accent, scale);
    }

    private void DrawMainRing(
        DrawingContext drawingContext,
        Point center,
        double innerRadius,
        double outerRadius,
        Color accent,
        double scale)
    {
        if (_wheel is null)
        {
            return;
        }

        var slots = _activeSlots ?? _wheel.Slots;
        var sectorDegrees = 360d / slots.Count;
        for (var index = 0; index < slots.Count; index++)
        {
            var selected = (_selectedRing == SlotRing.Main && index == _selectedIndex) ||
                           (_selectedRing == SlotRing.Outer && index == _activeParentIndex);
            var start = -90 + index * sectorDegrees;
            var end = -90 + (index + 1) * sectorDegrees;
            var selectedOuter = selected ? outerRadius + (5 + 4 * SelectionPulse) * scale : outerRadius;
            var selectedInner = selected ? Math.Max(12, innerRadius - 4 * scale) : innerRadius;
            var geometry = CreateRingSegment(
                center,
                selectedInner,
                selectedOuter,
                start,
                end,
                SweepDirection.Clockwise);

            if (selected)
            {
                drawingContext.DrawGeometry(
                    null,
                    new Pen(new SolidColorBrush(Color.FromArgb(90, accent.R, accent.G, accent.B)), 15 * scale),
                    geometry);
            }

            var fill = selected
                ? CreateSelectedBrush(accent)
                : CreateSegmentBrush(218);
            var outline = new Pen(
                new SolidColorBrush(selected
                    ? Color.FromArgb(255, 255, 244, 190)
                    : Color.FromArgb(125, 235, 235, 235)),
                selected ? 2.2 * scale : 1.15 * scale);

            drawingContext.DrawGeometry(fill, outline, geometry);
            DrawSlotContent(
                drawingContext,
                slots[index],
                index,
                center,
                selectedInner,
                selectedOuter,
                start,
                end,
                selected,
                scale,
                compact: false);
        }
    }

    private void DrawOuterRing(
        DrawingContext drawingContext,
        Point center,
        double innerRadius,
        double outerRadius,
        Color accent,
        double scale)
    {
        var slots = _activeParent?.Children ?? [];
        if (_wheel is null || slots.Count == 0)
        {
            return;
        }

        var arcSweep = GetOuterArcSweepDegrees(slots.Count);
        var arcStart = GetOuterArcStartDegrees(arcSweep);
        var segmentSweep = arcSweep / slots.Count;
        var reveal = Math.Clamp(ChildReveal, 0, 1);
        innerRadius -= (1 - reveal) * 28 * scale;
        outerRadius -= (1 - reveal) * 48 * scale;
        drawingContext.PushOpacity(reveal);
        for (var index = 0; index < slots.Count; index++)
        {
            var selected = _selectedRing == SlotRing.Outer && index == _selectedIndex;
            var start = arcStart - index * segmentSweep;
            var end = arcStart - (index + 1) * segmentSweep;
            var selectedOuter = selected ? outerRadius + 10 * scale : outerRadius;
            var selectedInner = selected ? innerRadius - 3 * scale : innerRadius;
            var geometry = CreateRingSegment(
                center,
                selectedInner,
                selectedOuter,
                start,
                end,
                SweepDirection.Counterclockwise);

            if (selected)
            {
                drawingContext.DrawGeometry(
                    null,
                    new Pen(new SolidColorBrush(Color.FromArgb(78, accent.R, accent.G, accent.B)), 13 * scale),
                    geometry);
            }

            var fill = selected
                ? CreateSelectedBrush(accent)
                : new LinearGradientBrush(
                    Color.FromArgb(190, 10, 24, 41),
                    Color.FromArgb(168, 5, 14, 26),
                    new Point(0, 0),
                    new Point(1, 1));
            var outline = new Pen(
                new SolidColorBrush(selected
                    ? Color.FromArgb(255, 255, 244, 190)
                    : Color.FromArgb(105, 235, 235, 235)),
                selected ? 2.0 * scale : 1.0 * scale);

            drawingContext.DrawGeometry(fill, outline, geometry);
            DrawSlotContent(
                drawingContext,
                slots[index],
                index,
                center,
                selectedInner,
                selectedOuter,
                start,
                end,
                selected,
                scale,
                compact: true);
        }
        drawingContext.Pop();
    }

    private static Brush CreateSegmentBrush(byte opacity) =>
        new LinearGradientBrush(
            Color.FromArgb(opacity, 67, 67, 67),
            Color.FromArgb((byte)Math.Max(0, opacity - 28), 24, 24, 24),
            new Point(0, 0),
            new Point(1, 1));

    private static Brush CreateSelectedBrush(Color accent) =>
        new LinearGradientBrush(
            Color.FromArgb(248, 255, 224, 92),
            Color.FromArgb(238, 224, 143, 0),
            new Point(0, 0),
            new Point(1, 1));

    private void DrawCenterHub(
        DrawingContext drawingContext,
        Point center,
        double innerRadius,
        Color accent,
        double scale)
    {
        if (_wheel is null)
        {
            return;
        }

        drawingContext.DrawEllipse(
            new RadialGradientBrush
            {
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(250, 62, 62, 62), 0),
                    new GradientStop(Color.FromArgb(250, 12, 12, 12), 1)
                }
            },
            new Pen(new SolidColorBrush(Color.FromArgb(180, 235, 235, 235)), 1.35 * scale),
            center,
            innerRadius - 3 * scale,
            innerRadius - 3 * scale);

        var selectedSlot = GetSelectedSlot();
        var title = selectedSlot is null
            ? _wheel.Name
            : selectedSlot.IsEmpty
                ? "Empty slot"
                : GetSlotName(selectedSlot);

        DrawCenteredText(
            drawingContext,
            string.IsNullOrWhiteSpace(title) ? "QuickWheel" : TrimLabel(title, 22),
            new Point(center.X, center.Y - 24 * scale),
            23 * scale,
            Brushes.White,
            (innerRadius - 20 * scale) * 2,
            FontWeights.SemiBold);

        var indicator = _selectedRing switch
        {
            SlotRing.Main => $"{(_activeParent is null ? "Main" : TrimLabel(_activeParent.DisplayName, 12))}  {_selectedIndex + 1} / {(_activeSlots ?? _wheel.Slots).Count}",
            SlotRing.Outer => $"{TrimLabel(_activeParent?.DisplayName ?? "Child", 12)}  {_selectedIndex + 1} / {_activeParent?.Children.Count ?? 0}",
            _ => _wheelCount > 1 ? $"Wheel {_wheelPosition} / {_wheelCount}" : "Ready"
        };

        DrawCenteredText(
            drawingContext,
            indicator,
            new Point(center.X, center.Y + 7 * scale),
            13.5 * scale,
            new SolidColorBrush(Color.FromArgb(225, accent.R, accent.G, accent.B)),
            (innerRadius - 22 * scale) * 2,
            FontWeights.SemiBold);

        var controlY = center.Y + 39 * scale;
        if (_wheelCount > 1)
        {
            DrawCenteredText(drawingContext, TrimLabel(_previousWheelName, 10), new Point(center.X - 61 * scale, center.Y + 68 * scale), 8.5 * scale, Brushes.White, 92 * scale, FontWeights.Medium);
            DrawCenteredText(drawingContext, TrimLabel(_nextWheelName, 10), new Point(center.X + 61 * scale, center.Y + 68 * scale), 8.5 * scale, Brushes.White, 92 * scale, FontWeights.Medium);
        }
        if (_wheelCount > 1)
        {
            DrawHubArrow(drawingContext, new Point(center.X - 61 * scale, controlY), "‹", accent, scale, _hoveredHubAction == -1);
            DrawHubArrow(drawingContext, new Point(center.X + 61 * scale, controlY), "›", accent, scale, _hoveredHubAction == 1);
        }

        DrawCenteredText(
            drawingContext,
            _centerActsAsBack ? "BACK" : "CANCEL",
            new Point(center.X, controlY),
            10.5 * scale,
            new SolidColorBrush(Color.FromArgb(225, 235, 235, 235)),
            62 * scale,
            FontWeights.Bold);
    }

    private static void DrawHubArrow(
        DrawingContext drawingContext,
        Point center,
        string glyph,
        Color accent,
        double scale,
        bool hovered)
    {
        drawingContext.DrawEllipse(
            new SolidColorBrush(Color.FromArgb(hovered ? (byte)150 : (byte)42, accent.R, accent.G, accent.B)),
            new Pen(new SolidColorBrush(Color.FromArgb(hovered ? (byte)245 : (byte)150, accent.R, accent.G, accent.B)), (hovered ? 2 : 1.1) * scale),
            center,
            18 * scale,
            18 * scale);
        DrawCenteredText(drawingContext, glyph, center, 19 * scale, Brushes.White, 30 * scale, FontWeights.Bold);
    }

    private void DrawSlotContent(
        DrawingContext drawingContext,
        WheelSlot slot,
        int index,
        Point center,
        double innerRadius,
        double outerRadius,
        double startDegrees,
        double endDegrees,
        bool selected,
        double scale,
        bool compact)
    {
        var middleDegrees = (startDegrees + endDegrees) / 2;
        var middleRadians = middleDegrees * Math.PI / 180d;
        var contentRadius = innerRadius + (outerRadius - innerRadius) * (compact ? 0.55 : 0.57);
        var contentCenter = new Point(
            center.X + Math.Cos(middleRadians) * contentRadius,
            center.Y + Math.Sin(middleRadians) * contentRadius);

        var icon = _iconService.GetIcon(slot);
        var iconSize = (compact ? (selected ? 31d : 27d) : (selected ? 47d : 42d)) * scale * _appearance.IconScale;
        var iconCenterY = contentCenter.Y - (compact ? 9 : 16) * scale;

        if (icon is not null)
        {
            drawingContext.DrawImage(
                icon,
                new Rect(
                    contentCenter.X - iconSize / 2,
                    iconCenterY - iconSize / 2,
                    iconSize,
                    iconSize));
        }
        else
        {
            DrawCenteredText(
                drawingContext,
                slot.IsEmpty ? "+" : GetFallbackGlyph(slot.LaunchType),
                new Point(contentCenter.X, iconCenterY),
                (slot.IsEmpty ? (compact ? 21 : 30) : (compact ? 17 : 23)) * scale,
                selected
                    ? Brushes.White
                    : new SolidColorBrush(Color.FromArgb(225, 225, 235, 247)),
                (compact ? 58 : 76) * scale,
                FontWeights.SemiBold);
        }

        var label = slot.IsEmpty ? "Empty" : GetSlotName(slot);
        DrawCenteredText(
            drawingContext,
            TrimLabel(label, compact ? 13 : 16),
            new Point(contentCenter.X, contentCenter.Y + (compact ? 20 : 30) * scale),
            (compact ? 9.5 : selected ? 13 : 12) * scale * _appearance.TextScale,
            selected
                ? Brushes.White
                : new SolidColorBrush(Color.FromArgb(224, 229, 237, 248)),
            (compact ? 94 : 112) * scale,
            FontWeights.SemiBold);

        if (!compact)
        {
            DrawCenteredText(
                drawingContext,
                (index + 1).ToString(CultureInfo.InvariantCulture),
                new Point(contentCenter.X, contentCenter.Y + 49 * scale),
                10.5 * scale,
                selected
                    ? new SolidColorBrush(Color.FromArgb(230, 255, 255, 255))
                    : new SolidColorBrush(Color.FromArgb(165, 170, 190, 214)),
                46 * scale,
                FontWeights.Normal);

            var childCount = slot.Children.Count(child => !child.IsEmpty);
            if (childCount > 0)
            {
                var badgeCenter = new Point(contentCenter.X + 31 * scale, contentCenter.Y - 35 * scale);
                drawingContext.DrawEllipse(
                    new SolidColorBrush(Color.FromArgb(245, 20, 20, 20)),
                    new Pen(new SolidColorBrush(Color.FromArgb(230, 255, 193, 7)), 1.1 * scale),
                    badgeCenter,
                    13 * scale,
                    13 * scale);
                DrawCenteredText(drawingContext, $"+{childCount}", badgeCenter, 9 * scale,
                    Brushes.White, 24 * scale, FontWeights.Bold);
            }
        }
    }

    public void SetSelectionFromPoint(Point point)
    {
        if (_wheel is null)
        {
            return;
        }

        _pointerPoint = point;
        var diameter = Math.Min(ActualWidth, ActualHeight);
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        var dx = point.X - center.X;
        var dy = point.Y - center.Y;
        var radius = Math.Sqrt(dx * dx + dy * dy);
        var hubRadius = diameter * _appearance.CenterDeadZone;
        var mainOuterRadius = diameter * 0.365;
        var outerInnerRadius = diameter * 0.375;
        var outerOuterRadius = diameter * 0.50;
        var angle = NormalizeDegrees(Math.Atan2(dy, dx) * 180 / Math.PI);
        PointerDiagnosticsChanged?.Invoke($"Angle {angle:0}°  •  Distance {radius / Math.Max(1, diameter):0.00}  •  {(_selectedRing?.ToString() ?? "Center")}");

        if (radius < hubRadius)
        {
            _centerActsAsBack = _centerActsAsBack || _selectedRing == SlotRing.Outer;
            var scale = diameter / 720d;
            var controlY = center.Y + 39 * scale;
            var hoveredAction = _wheelCount > 1 && Distance(point, new Point(center.X - 61 * scale, controlY)) <= 25 * scale
                ? -1
                : _wheelCount > 1 && Distance(point, new Point(center.X + 61 * scale, controlY)) <= 25 * scale
                    ? 1
                    : 0;
            if (_hoveredHubAction != hoveredAction)
            {
                _hoveredHubAction = hoveredAction;
                InvalidateVisual();
            }
            if (!_centerActsAsBack)
            {
                _activeParent = null;
                _activeParentIndex = -1;
            }
            SetSelection(null, -1);
            return;
        }

        _centerActsAsBack = false;

        if (_hoveredHubAction != 0)
        {
            _hoveredHubAction = 0;
            InvalidateVisual();
        }

        if (_activeParent is not null &&
            _activeParent.Children.Any(slot => !slot.IsEmpty) &&
            radius >= outerInnerRadius &&
            radius <= outerOuterRadius)
        {
            var arcSweep = GetOuterArcSweepDegrees(_activeParent.Children.Count);
            var arcStart = GetOuterArcStartDegrees(arcSweep);
            var distance = NormalizeDegrees(arcStart - angle);
            if (distance <= arcSweep)
            {
                var segmentSweep = arcSweep / _activeParent.Children.Count;
                var index = (int)(distance / segmentSweep);
                SetSelection(SlotRing.Outer, Math.Clamp(index, 0, _activeParent.Children.Count - 1));
                return;
            }
        }

        // Main-slot selection is based only on the angle from the wheel
        // center. The pointer may be anywhere on the full-screen overlay.
        if (radius >= hubRadius)
        {
            var degrees = NormalizeDegrees(angle + 90);
            var slots = _activeSlots ?? _wheel.Slots;
            var index = (int)(degrees / (360d / slots.Count));
            index = Math.Clamp(index, 0, slots.Count - 1);
            var sectorDegrees = 360d / slots.Count;
            var degreesInsideSector = degrees - index * sectorDegrees;
            var boundaryGuard = Math.Min(3.5, sectorDegrees * 0.12);
            if (_selectedRing == SlotRing.Main && _selectedIndex != index && (degreesInsideSector < boundaryGuard || degreesInsideSector > sectorDegrees - boundaryGuard))
            {
                return;
            }
            var hovered = slots[index];
            var hasChildren = hovered.Children.Any(child => !child.IsEmpty);

            // The outer ring always belongs to the main wedge currently under
            // the pointer. Switching main wedges replaces the outer contents;
            // hovering a wedge without children closes the previous child ring.
            if (hasChildren)
            {
                var changedParent = !ReferenceEquals(_activeParent, hovered);
                _activeParent = hovered;
                _activeParentIndex = index;
                _activeSlots = _wheel.Slots;
                if (changedParent)
                {
                    AnimateChildReveal();
                }
                SetSelection(SlotRing.Main, index);
                return;
            }

            _activeParent = null;
            _activeParentIndex = -1;
            SetSelection(SlotRing.Main, index);
            return;
        }

        _activeParent = null;
        _activeParentIndex = -1;
        SetSelection(null, -1);
    }

    private void OnMouseMove(object sender, MouseEventArgs e) =>
        SetSelectionFromPoint(e.GetPosition(this));

    private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        var point = e.GetPosition(this);
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        var dx = point.X - center.X;
        var dy = point.Y - center.Y;
        var diameter = Math.Min(ActualWidth, ActualHeight);

        if (Math.Sqrt(dx * dx + dy * dy) < diameter * _appearance.CenterDeadZone)
        {
            var scale = diameter / 720d;
            var controlY = center.Y + 39 * scale;
            var previousCenter = new Point(center.X - 61 * scale, controlY);
            var nextCenter = new Point(center.X + 61 * scale, controlY);

            if (_wheelCount > 1 && Distance(point, previousCenter) <= 24 * scale)
            {
                WheelSwitchRequested?.Invoke(-1);
                e.Handled = true;
                return;
            }

            if (_wheelCount > 1 && Distance(point, nextCenter) <= 24 * scale)
            {
                WheelSwitchRequested?.Invoke(1);
                e.Handled = true;
                return;
            }

            if (_centerActsAsBack && _activeParentIndex >= 0)
            {
                _centerActsAsBack = false;
                SetSelection(SlotRing.Main, _activeParentIndex);
            }
            else
            {
                CancelRequested?.Invoke();
            }
            e.Handled = true;
            return;
        }

        var slot = GetSelectedSlot();
        if (slot is not null)
        {
            SlotClicked?.Invoke(slot);
            e.Handled = true;
        }
    }

    private void SetSelection(SlotRing? ring, int index)
    {
        if (_selectedRing == ring && _selectedIndex == index)
        {
            return;
        }

        _selectedRing = ring;
        _selectedIndex = index;
        AnimateSelection();
        if (_playSelectionSound && ring is not null)
        {
            WheelSoundService.PlayHover();
        }
        SelectionChanged?.Invoke();
        InvalidateVisual();
    }

    private void AnimateSelection()
    {
        BeginAnimation(SelectionPulseProperty, null);
        if (_appearance.ReduceMotion)
        {
            SelectionPulse = 1;
            return;
        }

        BeginAnimation(SelectionPulseProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(115))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
    }

    private void AnimateChildReveal()
    {
        BeginAnimation(ChildRevealProperty, null);
        if (_appearance.ReduceMotion)
        {
            ChildReveal = 1;
            return;
        }

        BeginAnimation(ChildRevealProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(145))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
    }

    private static Geometry CreateRingSegment(
        Point center,
        double innerRadius,
        double outerRadius,
        double startDegrees,
        double endDegrees,
        SweepDirection sweepDirection)
    {
        var startOuter = Polar(center, outerRadius, startDegrees);
        var endOuter = Polar(center, outerRadius, endDegrees);
        var startInner = Polar(center, innerRadius, startDegrees);
        var endInner = Polar(center, innerRadius, endDegrees);
        var span = Math.Abs(endDegrees - startDegrees);
        var largeArc = span > 180;
        var reverseSweep = sweepDirection == SweepDirection.Clockwise
            ? SweepDirection.Counterclockwise
            : SweepDirection.Clockwise;

        var figure = new PathFigure
        {
            StartPoint = startOuter,
            IsClosed = true,
            IsFilled = true
        };

        figure.Segments.Add(
            new ArcSegment(
                endOuter,
                new Size(outerRadius, outerRadius),
                0,
                largeArc,
                sweepDirection,
                true));
        figure.Segments.Add(new LineSegment(endInner, true));
        figure.Segments.Add(
            new ArcSegment(
                startInner,
                new Size(innerRadius, innerRadius),
                0,
                largeArc,
                reverseSweep,
                true));

        var geometry = new PathGeometry([figure]);
        geometry.Freeze();
        return geometry;
    }

    private static Point Polar(Point center, double radius, double degrees)
    {
        var radians = degrees * Math.PI / 180;
        return new Point(
            center.X + Math.Cos(radians) * radius,
            center.Y + Math.Sin(radians) * radius);
    }

    private static double Distance(Point first, Point second)
    {
        var dx = first.X - second.X;
        var dy = first.Y - second.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static void DrawCenteredText(
        DrawingContext drawingContext,
        string text,
        Point center,
        double fontSize,
        Brush brush,
        double maxWidth,
        FontWeight fontWeight)
    {
        var formatted = new FormattedText(
            text,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI Variable"), FontStyles.Normal, fontWeight, FontStretches.Normal),
            Math.Max(8, fontSize),
            brush,
            1.0)
        {
            MaxTextWidth = Math.Max(20, maxWidth),
            MaxTextHeight = Math.Max(16, fontSize * 1.55),
            TextAlignment = TextAlignment.Center,
            Trimming = TextTrimming.CharacterEllipsis
        };

        drawingContext.DrawText(
            formatted,
            new Point(center.X - maxWidth / 2, center.Y - formatted.Height / 2));
    }

    private static Color ParseColor(string value, Color fallback)
    {
        try
        {
            return (Color)ColorConverter.ConvertFromString(value);
        }
        catch
        {
            return fallback;
        }
    }

    private static string GetSlotName(WheelSlot slot)
    {
        if (!string.IsNullOrWhiteSpace(slot.DisplayName))
        {
            return slot.DisplayName;
        }

        if (slot.LaunchType == LaunchType.Url &&
            Uri.TryCreate(slot.Target, UriKind.Absolute, out var uri))
        {
            return uri.Host.Replace("www.", string.Empty, StringComparison.OrdinalIgnoreCase);
        }

        var name = Path.GetFileNameWithoutExtension(slot.Target);
        return string.IsNullOrWhiteSpace(name) ? slot.LaunchType.ToString() : name;
    }

    private static string GetFallbackGlyph(LaunchType type) => type switch
    {
        LaunchType.Application => "▦",
        LaunchType.Shortcut => "↗",
        LaunchType.Folder => "▱",
        LaunchType.Url => "◎",
        LaunchType.Steam => "◉",
        LaunchType.Command => ">_",
        _ => "▤"
    };

    private static double NormalizeDegrees(double degrees)
    {
        degrees %= 360;
        return degrees < 0 ? degrees + 360 : degrees;
    }

    private static double GetOuterArcSweepDegrees(int childCount) =>
        Math.Clamp(
            childCount * OuterChildSegmentDegrees,
            OuterArcMinSweepDegrees,
            OuterArcMaxSweepDegrees);

    private double GetOuterArcStartDegrees(double arcSweep)
    {
        if (_wheel is null || _activeParentIndex < 0)
        {
            return -90 + arcSweep / 2;
        }

        var slots = _activeSlots ?? _wheel.Slots;
        var sectorDegrees = 360d / slots.Count;
        var parentMiddle = -90 + (_activeParentIndex + 0.5) * sectorDegrees;
        return parentMiddle + arcSweep / 2;
    }

    private static string TrimLabel(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..(maxLength - 1)] + "…";
}
