using Avalonia.Controls;
using PacketLand.Client.ViewModels;
using PacketLand.ClientCore;
using PacketLand.Core.Messages;
using PacketLand.Client.Themes;

namespace PacketLand.Client;

public partial class RoleWindow : Window {
    private RoleViewModel? _viewModel;

    public RoleWindow() : this("Unknown") { }

    public RoleWindow(string role) {
        InitializeComponent();
        var theme = RoleTheme.For(role);
        Background = theme.BackgroundBrush;
        Foreground = theme.AccentBrush;
        Title = $"PacketLand · {role}";

        var connection = CreateConnectionFor(role);
        var address = connection is MockConnection
        ? "offline (recorded data)"
        : ConnectionOptions.Current.Endpoint;
        _viewModel = new RoleViewModel(role, connection, address);
        DataContext = _viewModel;
        Title = $"PacketLand: {role} @ {address}";
        _ = _viewModel.RunAsync();
    }

    protected override void OnClosed(EventArgs e) {
        _viewModel?.Stop();
        base.OnClosed(e);
    }

    private static IServerConnection CreateConnectionFor(string role) {
        // Pass --use-fixtures on the command line to run against fixtures.
        // Without it, connects to the real server via TCP. ahmmmmmm
        var useFixtures = Environment.GetCommandLineArgs().Contains("--use-fixtures");

        if (useFixtures) {
            var path = $"success-round/{role.ToLowerInvariant()}.json";
            try {
                return new MockConnection(FixtureLoader.LoadBundled(path));
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException) {
                throw new InvalidOperationException(
                    $"No fixture for '{role}' at '{path}'.", ex);
            }
        }

        return new TcpConnection(ConnectionOptions.Current.Host, ConnectionOptions.Current.Port);
    }
}