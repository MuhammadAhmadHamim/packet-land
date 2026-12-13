using Avalonia.Media;

namespace PacketLand.Client.Themes;

public sealed record RoleTheme(
    Color Background,
    Color Surface,
    Color Accent,
    Color NodeFill,
    Color LinkUp,
    Color LinkDown,
    Color PacketTcp,
    Color PacketUdp,
    Color PacketSuspicious)
{
    public static RoleTheme For(string role) => role switch {
        "Client" => new(
            Background: Color.Parse("#0a0f0a"),
            Surface: Color.Parse("#121a12"),
            Accent: Color.Parse("#00ff88"),
            NodeFill: Color.Parse("#1a3a1a"),
            LinkUp: Color.Parse("#2a6a3a"),
            LinkDown: Color.Parse("#662a2a"),
            PacketTcp: Color.Parse("#00ff88"),
            PacketUdp: Color.Parse("#88ffcc"),
            PacketSuspicious: Color.Parse("#ff4444")),

        "Router" => new(
            Background: Color.Parse("#0f0f0a"),
            Surface: Color.Parse("#1a1a12"),
            Accent: Color.Parse("#ffcc00"),
            NodeFill: Color.Parse("#3a3a1a"),
            LinkUp: Color.Parse("#6a6a2a"),
            LinkDown: Color.Parse("#662a2a"),
            PacketTcp: Color.Parse("#ffcc00"),
            PacketUdp: Color.Parse("#ffee88"),
            PacketSuspicious: Color.Parse("#ff4444")),

        "Firewall" => new(
            Background: Color.Parse("#0f0a0a"),
            Surface: Color.Parse("#1a1212"),
            Accent: Color.Parse("#ff5555"),
            NodeFill: Color.Parse("#3a1a1a"),
            LinkUp: Color.Parse("#6a2a2a"),
            LinkDown: Color.Parse("#661111"),
            PacketTcp: Color.Parse("#ff5555"),
            PacketUdp: Color.Parse("#ff9999"),
            PacketSuspicious: Color.Parse("#ff0000")),

        "Dns" => new(
            Background: Color.Parse("#0a0a0f"),
            Surface: Color.Parse("#12121a"),
            Accent: Color.Parse("#55aaff"),
            NodeFill: Color.Parse("#1a1a3a"),
            LinkUp: Color.Parse("#2a2a6a"),
            LinkDown: Color.Parse("#662a2a"),
            PacketTcp: Color.Parse("#55aaff"),
            PacketUdp: Color.Parse("#99ccff"),
            PacketSuspicious: Color.Parse("#ff4444")),

        "Attacker" => new(
            Background: Color.Parse("#0a000a"),
            Surface: Color.Parse("#120012"),
            Accent: Color.Parse("#ff44ff"),
            NodeFill: Color.Parse("#3a0a3a"),
            LinkUp: Color.Parse("#6a2a6a"),
            LinkDown: Color.Parse("#662a2a"),
            PacketTcp: Color.Parse("#ff44ff"),
            PacketUdp: Color.Parse("#ffaaee"),
            PacketSuspicious: Color.Parse("#ff0000")),

        _ => new(
            Background: Color.Parse("#111111"),
            Surface: Color.Parse("#1a1a1a"),
            Accent: Color.Parse("#ffffff"),
            NodeFill: Color.Parse("#222222"),
            LinkUp: Color.Parse("#444444"),
            LinkDown: Color.Parse("#662a2a"),
            PacketTcp: Color.Parse("#ffffff"),
            PacketUdp: Color.Parse("#cccccc"),
            PacketSuspicious: Color.Parse("#ff4444"))
    };

    public IBrush BackgroundBrush => new SolidColorBrush(Background);
    public IBrush AccentBrush => new SolidColorBrush(Accent);
    public IBrush SurfaceBrush => new SolidColorBrush(Surface);
    // etc — add as needed
}