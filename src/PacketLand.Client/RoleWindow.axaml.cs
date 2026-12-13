using Avalonia.Controls;

namespace PacketLand.Client;

public partial class RoleWindow : Window {
    public RoleWindow() : this("Unknown") { }

    public RoleWindow(string role) {
        InitializeComponent();
        Title = $"PacketLand · {role}";
        RoleLabel.Text = $"You are: {role}";
    }
}