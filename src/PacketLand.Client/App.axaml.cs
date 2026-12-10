using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace PacketLand.Client;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted() {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) {
            var roles = ParseRoles(desktop.Args);

            if (roles.Count == 0) {
                desktop.MainWindow = new MainWindow();
            } else {
                var windows = roles.Select(r => new RoleWindow(r)).ToList();
                foreach (var w in windows.Skip(1)) w.Show();
                desktop.MainWindow = windows[0];
            }
        }
        base.OnFrameworkInitializationCompleted();
    }

    private static List<string> ParseRoles(string[]? args) {
        var roles = new List<string>();
        if (args is null) return roles;

        for (int i = 0; i < args.Length - 1; i++) {
            if (args[i] == "--roles") {
                foreach (var part in args[i + 1].Split(',')) {
                    var trimmed = part.Trim();
                    if (!string.IsNullOrEmpty(trimmed)) roles.Add(trimmed);
                }
                break;
            }
        }
        return roles;
    }
}