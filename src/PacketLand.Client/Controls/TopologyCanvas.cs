using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using PacketLand.Client.Themes;
using PacketLand.Core.Messages;
using PacketLand.Core.Model;

namespace PacketLand.Client.Controls;

public sealed class TopologyCanvas : Control {

    private DispatcherTimer? _timer;
    private DateTime _lastSnapshotAt = DateTime.UtcNow;
    public static readonly StyledProperty<SnapshotMessage?> SnapshotProperty =
        AvaloniaProperty.Register<TopologyCanvas, SnapshotMessage?>(nameof(Snapshot));

    public static readonly StyledProperty<RoleTheme?> ColorThemeProperty =
        AvaloniaProperty.Register<TopologyCanvas, RoleTheme?>(nameof(ColorTheme));

    public RoleTheme? ColorTheme {
        get => GetValue(ColorThemeProperty);
        set => SetValue(ColorThemeProperty, value);
    }

    static TopologyCanvas() {
        AffectsRender<TopologyCanvas>(SnapshotProperty, ColorThemeProperty);
    }
    public SnapshotMessage? Snapshot {
        get => GetValue(SnapshotProperty);
        set => SetValue(SnapshotProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) {
        base.OnPropertyChanged(change);
        if (change.Property == SnapshotProperty)
            _lastSnapshotAt = DateTime.UtcNow;   // ← reset baseline on each new snapshot
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) {
        base.OnAttachedToVisualTree(e);
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };   // 60fps
        _timer.Tick += (_, _) => InvalidateVisual();
        _timer.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) {
        base.OnDetachedFromVisualTree(e);
        _timer?.Stop();
        _timer = null;
    }

    // Normalized coordinates (0..1). Multiplied by Bounds at render time.
    private static readonly Dictionary<string, Point> Positions = new() {
        ["CLIENT"] = new(0.08, 0.55),
        ["R1"]     = new(0.25, 0.55),
        ["R2"]     = new(0.42, 0.28),
        ["R3"]     = new(0.42, 0.82),
        ["FW"]     = new(0.60, 0.55),
        ["WEB"]    = new(0.82, 0.55),
        ["DNS"]    = new(0.25, 0.92),
        ["ATK"]    = new(0.25, 0.15),
    };

    private const double NodeRadius = 22;
    private const double PacketRadius = 7;

    public override void Render(DrawingContext ctx) {
        base.Render(ctx);
        var snap = Snapshot;
        var theme = ColorTheme;
        if (snap is null || theme is null) return;

        // 1. Links
        var upPen = new Pen(new SolidColorBrush(theme.LinkUp), 2);
        var downPen = new Pen(new SolidColorBrush(theme.LinkDown), 2) { DashStyle = DashStyle.Dash };

        foreach (var link in snap.Links) {
            if (!Positions.TryGetValue(link.A, out var a)) continue;
            if (!Positions.TryGetValue(link.B, out var b)) continue;
            var pen = link.Up ? upPen : downPen;
            ctx.DrawLine(pen, Scale(a), Scale(b));
        }

        // 2. Nodes
        var nodeFill = new SolidColorBrush(theme.NodeFill);
        var nodeStroke = new Pen(new SolidColorBrush(theme.Accent), 2);
        var labelBrush = new SolidColorBrush(theme.Accent);
        var typeface = new Typeface("Segoe UI");

        foreach (var node in snap.Nodes) {
            if (!Positions.TryGetValue(node.Id, out var raw)) continue;
            var center = Scale(raw);
            ctx.DrawEllipse(nodeFill, nodeStroke, center, NodeRadius, NodeRadius);

            var ft = new FormattedText(
                node.Id,
                CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                typeface,
                11,
                labelBrush);
            ctx.DrawText(ft, new Point(center.X - ft.Width / 2, center.Y + NodeRadius + 4));
        }

        // 3. Packets
        foreach (var p in snap.Packets) {
            if (p.Dropped) continue;
            if (!Positions.TryGetValue(p.From, out var fromRaw)) continue;
            if (!Positions.TryGetValue(p.To, out var toRaw)) continue;

            var from = Scale(fromRaw);
            var to   = Scale(toRaw);
            var link = snap.Links.FirstOrDefault(l => l.Id == p.LinkId);
            var latencyMs = link?.LatencyMs ?? 200;
            var elapsedMs = (DateTime.UtcNow - _lastSnapshotAt).TotalMilliseconds;
            var renderProgress = Math.Clamp(p.Progress + elapsedMs / latencyMs, 0.0, 1.0);

            var x = from.X + (to.X - from.X) * renderProgress;
            var y = from.Y + (to.Y - from.Y) * renderProgress;

            var color = p.Suspicious                 ? theme.PacketSuspicious
                      : p.Protocol == Protocol.Tcp   ? theme.PacketTcp
                      : theme.PacketUdp;

            ctx.DrawEllipse(new SolidColorBrush(color), null, new Point(x, y), PacketRadius, PacketRadius);
        }
    }

    private Point Scale(Point normalized) =>
        new(normalized.X * Bounds.Width, normalized.Y * Bounds.Height);
}