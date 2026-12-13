using Avalonia.Threading;
using PacketLand.Client.Themes;
using PacketLand.ClientCore;
using PacketLand.Core.Messages;
using PacketLand.Core.Model;

namespace PacketLand.Client.ViewModels;

public sealed class RoleViewModel : ViewModelBase {
    private readonly IServerConnection _connection;
    private readonly CancellationTokenSource _cts = new();

    private string _statusLine = "Connecting…";
    private long _tick;
    private string _phase = "—";
    private string _score = "0 / 0";
    private SnapshotMessage? _snapshot;
    private RoundEndMessage? _roundEnd;
    private string _errorMessage = "";
    private long _seq = 10;

    public string StatusLine { get => _statusLine; private set => SetProperty(ref _statusLine, value); }
    public long   Tick       { get => _tick;       private set => SetProperty(ref _tick, value); }
    public string Phase      { get => _phase;      private set => SetProperty(ref _phase, value); }
    public string Score      { get => _score;      private set => SetProperty(ref _score, value); }

    public SnapshotMessage? Snapshot {
        get => _snapshot;
        private set {
            if (SetProperty(ref _snapshot, value)) {
                RaisePropertyChanged(nameof(ActivePanel));
                RaisePropertyChanged(nameof(IsRoundRunning));
            }
        }
    }

    public object? ActivePanel {
        get {
            if (Snapshot is null) return null;
            if (Snapshot.Client is not null) return Snapshot.Client;
            if (Snapshot.Router is not null) return Snapshot.Router;
            if (Snapshot.Firewall is not null) return Snapshot.Firewall;
            return Snapshot.Dns;
        }
    }

    public RoundEndMessage? RoundEnd {
        get => _roundEnd;
        private set {
            if (SetProperty(ref _roundEnd, value))
                RaisePropertyChanged(nameof(IsRoundEnded));
        }
    }
    public bool IsRoundEnded => RoundEnd is not null;

    public string ErrorMessage {
        get => _errorMessage;
        private set => SetProperty(ref _errorMessage, value);
    }

    public bool IsClient        => RoleName == "Client";
    public bool IsRouter        => RoleName == "Router";
    public bool IsRoundRunning  => Snapshot?.Round.Phase == RoundPhase.Running;

    public string RoleName { get; }
    public RoleTheme Theme { get; }

    public RelayCommand? SendStartRequestCommand { get; }
    public RelayCommand? ToggleL2Command { get; }
    public RelayCommand? ToggleL2CostCommand { get; }

    public RoleViewModel(string roleName, IServerConnection connection) {
        RoleName = roleName;
        _connection = connection;
        Theme = RoleTheme.For(roleName);

        if (RoleName == "Client") {
            SendStartRequestCommand = new RelayCommand(async () => {
                await SendIntentAsync(IntentActions.StartRequest, new StartRequestIntent("example.com"));
            });
        }

        if (RoleName == "Router") {
            ToggleL2Command = new RelayCommand(async () => {
                var current = Snapshot?.Links.FirstOrDefault(l => l.Id == "L2")?.Up ?? true;
                await SendIntentAsync(IntentActions.SetLinkState, new SetLinkStateIntent("L2", !current));
            });

            ToggleL2CostCommand = new RelayCommand(async () => {
                var current = Snapshot?.Links.FirstOrDefault(l => l.Id == "L2")?.Cost ?? 1;
                var next = current == 1 ? 10 : 1;
                await SendIntentAsync(IntentActions.SetLinkCost, new SetLinkCostIntent("L2", next));
            });
        }
    }

    public async Task RunAsync() {
        try {
            await _connection.ConnectAsync(_cts.Token);

            if (!Enum.TryParse<RoleType>(RoleName, ignoreCase: true, out var roleType)) {
                StatusLine = $"Unknown role: {RoleName}";
                return;
            }
            await _connection.SendAsync(
                Envelope.Create(MessageTypes.Join, 0, new JoinMessage(RoleName, roleType)),
                _cts.Token);

            _ = HeartbeatAsync(_cts.Token);

            while (!_cts.IsCancellationRequested) {
                var envelope = await _connection.ReceiveAsync(_cts.Token);
                if (envelope is null) break;
                await Dispatcher.UIThread.InvokeAsync(() => Apply(envelope));
            }
        }
        catch (OperationCanceledException) { }
        finally {
            await Dispatcher.UIThread.InvokeAsync(() => StatusLine = "Disconnected");
        }
    }

    private async Task HeartbeatAsync(CancellationToken ct) {
        long seq = 1000;
        try {
            while (!ct.IsCancellationRequested) {
                await Task.Delay(TimeSpan.FromSeconds(5), ct);
                await _connection.SendAsync(Envelope.Empty(MessageTypes.Ping, seq++), ct);
            }
        }
        catch (OperationCanceledException) { }
        catch { }
    }

    public void Stop() => _cts.Cancel();

    public async Task SendIntentAsync<T>(string action, T payload) {
        try {
            var envelope = Envelope.Create(MessageTypes.Intent, Interlocked.Increment(ref _seq), payload, action);
            await _connection.SendAsync(envelope, _cts.Token);
        }
        catch (Exception ex) {
            ErrorMessage = $"Send failed: {ex.Message}";
        }
    }

    private async Task FlashErrorAsync(string message) {
        ErrorMessage = message;
        await Task.Delay(3000);
        if (ErrorMessage == message) ErrorMessage = "";
    }

    private void Apply(Envelope envelope) {
        if (envelope.Type == MessageTypes.RoundEnd) {
            RoundEnd = envelope.ReadPayload<RoundEndMessage>();
            StatusLine = "Round ended";
            return;
        }

        if (envelope.Type == MessageTypes.Error) {
            var err = envelope.ReadPayload<ErrorMessage>();
            _ = FlashErrorAsync($"! {err.Code}: {err.Text}");
            return;
        }

        if (envelope.Type == MessageTypes.Welcome) {
            var w = envelope.ReadPayload<WelcomeMessage>();
            StatusLine = $"Joined as {w.Role}";
            return;
        }
        if (envelope.Type != MessageTypes.Snapshot) return;

        var snap = envelope.ReadPayload<SnapshotMessage>();
        Tick  = snap.Tick;
        Phase = snap.Round.Phase.ToString();
        Score = $"{snap.Score.Defenders} / {snap.Score.Attacker}";
        Snapshot = snap;

        StatusLine = snap.Client is not null ? $"Client: {snap.Client.Status}"
                   : snap.Router is not null ? $"Router: {snap.Router.Routes.Count} routes"
                   : snap.Firewall is not null ? $"FW: {snap.Firewall.Rules.Count} rules"
                   : snap.Dns is not null ? $"DNS: {snap.Dns.Cache.Count} cached"
                   : snap.Attacker is not null ? $"ATK: risk {snap.Attacker.DetectionRisk}"
                   : "Waiting…";
    }
}