using System.Collections.ObjectModel;
using System.Net.Sockets;
using Avalonia.Threading;
using PacketLand.Client.Themes;
using PacketLand.ClientCore;
using PacketLand.Core.Messages;
using PacketLand.Core.Model;

namespace PacketLand.Client.ViewModels;

// One RoleViewModel exists per window (Client, Router, Firewall, DNS).
// It does four jobs:
//   1. connects to the server and joins with this window's role,
//   2. keeps listening for messages and turns them into properties the window shows,
//   3. offers commands (buttons) that send "intents" to the server,
//   4. keeps a heartbeat going so the server does not drop the connection.
public sealed class RoleViewModel : ViewModelBase{
    // ------------------------------------------------------------------
    // 1. Fixed values
    // ------------------------------------------------------------------
    private const string WebNet = "203.0.113.0/24";    // the web server's address block
    private const string ClientNet = "10.0.0.0/24";    // the client's address block
    private const int MaxLogLines = 100;

    // ------------------------------------------------------------------
    // 2. Private state (the window cannot see these directly)
    // ------------------------------------------------------------------
    private readonly IServerConnection _connection;
    private readonly string _endpoint;                           // e.g. "192.168.1.20:5000"
    private readonly CancellationTokenSource _cts = new();       // Stop() cancels everything
    private readonly SemaphoreSlim _sendLock = new(1, 1);        // lets only one send happen at a time
    private long _seq = 10;                                      // counter for message numbers
    private int _tickMs = 100;                                   // real value arrives in WELCOME
    private volatile bool _joined;                               // true once the server sent WELCOME

    private string _statusLine;
    private long _tick;
    private string _phase = "—";
    private string _score = "0 / 0";
    private SnapshotMessage? _snapshot;
    private RoundEndMessage? _roundEnd;
    private string _errorMessage = "";
    private string _ruleIdText = "";

    // ------------------------------------------------------------------
    // 3. Properties the window shows (change them, and the screen updates)
    // ------------------------------------------------------------------
    public string StatusLine { get => _statusLine; private set => SetProperty(ref _statusLine, value); }
    public long   Tick       { get => _tick;       private set => SetProperty(ref _tick, value); }
    public string Phase      { get => _phase;      private set => SetProperty(ref _phase, value); }
    public string Score      { get => _score;      private set => SetProperty(ref _score, value); }

    // Where this window is connected, e.g. "192.168.1.20:5000". Never changes.
    public string ServerAddress { get; }

    // The newest snapshot from the server: everything this player is allowed to see.
    public SnapshotMessage? Snapshot{
        get => _snapshot;
        private set{
            if (SetProperty(ref _snapshot, value)){
                RaisePropertyChanged(nameof(ActivePanel));
                RaisePropertyChanged(nameof(IsRoundRunning));
            }
        }
    }

    // Only the receiver's own panel is filled in a snapshot, so this returns whichever one exists.
    public object? ActivePanel{
        get{
            if (Snapshot is null) return null;
            if (Snapshot.Client is not null) return Snapshot.Client;
            if (Snapshot.Router is not null) return Snapshot.Router;
            if (Snapshot.Firewall is not null) return Snapshot.Firewall;
            return Snapshot.Dns;
        }
    }

    // Set when the round ends: the result, final scores and the text trace.
    public RoundEndMessage? RoundEnd{
        get => _roundEnd;
        private set{
            if (SetProperty(ref _roundEnd, value))
                RaisePropertyChanged(nameof(IsRoundEnded));
        }
    }
    public bool IsRoundEnded => RoundEnd is not null;

    public string ErrorMessage{
        get => _errorMessage;
        private set => SetProperty(ref _errorMessage, value);
    }

    // The text typed in the "rule number" box on the Firewall window.
    public string RuleIdText{
        get => _ruleIdText;
        set => SetProperty(ref _ruleIdText, value);
    }

    // Newest line first. Holds events, alerts and server error messages.
    public ObservableCollection<string> LogLines { get; } = new();

    public string RoleName { get; }
    public RoleTheme Theme { get; }

    public bool IsClient   => RoleName == "Client";
    public bool IsRouter   => RoleName == "Router";
    public bool IsFirewall => RoleName == "Firewall";
    public bool IsDns      => RoleName == "Dns";

    // Buttons are only enabled while the round runs, because the server rejects
    // intents sent before the round starts or after it ends (ROUND_NOT_RUNNING).
    public bool IsRoundRunning => Snapshot?.Round.Phase == RoundPhase.Running;

    // ------------------------------------------------------------------
    // 4. Commands (what the buttons run)
    // ------------------------------------------------------------------
    public RelayCommand SendStartRequestCommand { get; }
    public RelayCommand RetryCommand { get; }

    public RelayCommand ToggleL2Command { get; }
    public RelayCommand ToggleL2CostCommand { get; }

    public RelayCommand AllowlistDefenceCommand { get; }
    public RelayCommand RateLimitSynCommand { get; }
    public RelayCommand DefaultDenyCommand { get; }
    public RelayCommand DefaultAllowCommand { get; }
    public RelayCommand RemoveTopRuleCommand { get; }
    public RelayCommand RemoveRuleByIdCommand { get; }

    public RelayCommand FlushDnsCommand { get; }
    public RelayCommand ToggleDnsValidationCommand { get; }

    // endpoint is only used for display ("192.168.1.20:5000"); the connection itself is already built.
    public RoleViewModel(string roleName, IServerConnection connection, string endpoint = ""){
        RoleName = roleName;
        _connection = connection;
        _endpoint = endpoint;
        ServerAddress = endpoint;
        _statusLine = endpoint.Length == 0 ? "Connecting…" : $"Connecting to {endpoint}…";
        Theme = RoleTheme.For(roleName);

        // Client
        SendStartRequestCommand = new RelayCommand(async () =>
            await SendIntentAsync(IntentActions.StartRequest, new StartRequestIntent("example.com")));

        RetryCommand = new RelayCommand(async () =>
            await SendEmptyIntentAsync(IntentActions.Retry));

        // Router: flip link L2 up or down, or flip its cost between 1 and 10
        ToggleL2Command = new RelayCommand(async () =>{
            var up = Snapshot?.Links.FirstOrDefault(l => l.Id == LinkIds.L2)?.Up ?? true;
            await SendIntentAsync(IntentActions.SetLinkState, new SetLinkStateIntent(LinkIds.L2, !up));
        });

        ToggleL2CostCommand = new RelayCommand(async () =>{
            var cost = Snapshot?.Links.FirstOrDefault(l => l.Id == LinkIds.L2)?.Cost ?? 1;
            await SendIntentAsync(IntentActions.SetLinkCost, new SetLinkCostIntent(LinkIds.L2, cost == 1 ? 10 : 1));
        });

        // Firewall
        // New rules go on TOP of the list on the server. So the Deny is sent first and the
        // Allow second: the Allow ends up above it and is checked first.
        AllowlistDefenceCommand = new RelayCommand(async () =>{
            await AddFirewallRuleAsync(new FirewallRuleDto(
                0, Protocol.Tcp, null, WebNet, 443, true, FirewallAction.Deny, 0));
            await AddFirewallRuleAsync(new FirewallRuleDto(
                0, Protocol.Tcp, ClientNet, WebNet, 443, true, FirewallAction.Allow, 0));
        });

        RateLimitSynCommand = new RelayCommand(async () =>
            await AddFirewallRuleAsync(new FirewallRuleDto(
                0, Protocol.Tcp, null, WebNet, 443, true, FirewallAction.RateLimit, 20)));

        DefaultDenyCommand = new RelayCommand(async () =>
            await SendIntentAsync(IntentActions.SetDefault, new SetDefaultIntent(FirewallAction.Deny)));

        DefaultAllowCommand = new RelayCommand(async () =>
            await SendIntentAsync(IntentActions.SetDefault, new SetDefaultIntent(FirewallAction.Allow)));

        RemoveTopRuleCommand = new RelayCommand(async () =>{
            var top = Snapshot?.Firewall?.Rules.FirstOrDefault();
            if (top is null){
                _ = FlashErrorAsync("There is no rule to remove.");
                return;
            }
            await SendIntentAsync(IntentActions.RemoveRule, new RemoveRuleIntent(top.Id));
        });

        RemoveRuleByIdCommand = new RelayCommand(async () =>{
            if (!int.TryParse(RuleIdText, out var id)){
                _ = FlashErrorAsync("Type a rule number first.");
                return;
            }
            await SendIntentAsync(IntentActions.RemoveRule, new RemoveRuleIntent(id));
        });

        // DNS
        FlushDnsCommand = new RelayCommand(async () =>
            await SendEmptyIntentAsync(IntentActions.FlushCache));

        ToggleDnsValidationCommand = new RelayCommand(async () =>{
            var enabled = Snapshot?.Dns?.ValidationEnabled ?? false;
            await SendIntentAsync(IntentActions.SetValidation, new SetValidationIntent(!enabled));
        });
    }

    // ------------------------------------------------------------------
    // 5. The connection loop (started once by RoleWindow)
    // ------------------------------------------------------------------
    public async Task RunAsync(){
        try{
            await _connection.ConnectAsync(_cts.Token);

            if (!Enum.TryParse<RoleType>(RoleName, ignoreCase: true, out var roleType)){
                StatusLine = $"Unknown role: {RoleName}";
                return;
            }

            // Step 1: tell the server which role this window plays.
            await SendAsync(Envelope.Create(MessageTypes.Join, 0, new JoinMessage(RoleName, roleType)));

            // Step 2: start the heartbeat in the background.
            _ = HeartbeatAsync();

            // Step 3: read messages forever and hand each one to Apply on the UI thread.
            while (!_cts.IsCancellationRequested){
                var envelope = await _connection.ReceiveAsync(_cts.Token);
                if (envelope is null) break;                 // the server closed the connection
                await Dispatcher.UIThread.InvokeAsync(() => Apply(envelope));
            }
        }
        catch (OperationCanceledException){
            // Stop() was called: normal shutdown.
        }
        catch (Exception ex){
            var where = _endpoint.Length == 0 ? "the server" : _endpoint;
            var text = ex is SocketException or IOException
                ? $"Could not stay connected to {where}: {ex.Message}"
                : $"Connection error: {ex.Message}";

            if (!_joined)
                text += " Check the address, that the server is running, and that its firewall allows the port.";

            await Dispatcher.UIThread.InvokeAsync(() => ErrorMessage = text);
        }
        finally{
            var status = _endpoint.Length == 0 ? "Disconnected" : $"Disconnected from {_endpoint}";
            await Dispatcher.UIThread.InvokeAsync(() => StatusLine = status);
        }
    }

    public void Stop() => _cts.Cancel();

    // The server disconnects any client that is silent for 15 seconds, so send a PING every 5.
    private async Task HeartbeatAsync(){
        long seq = 1000;
        try{
            while (!_cts.IsCancellationRequested){
                await Task.Delay(TimeSpan.FromSeconds(5), _cts.Token);
                await SendAsync(Envelope.Empty(MessageTypes.Ping, seq++));
            }
        }
        catch{
            // The connection is gone or we are shutting down: nothing to do.
        }
    }

    // ------------------------------------------------------------------
    // 6. Sending
    // ------------------------------------------------------------------

    // Every send goes through here. The lock matters: the heartbeat and a button click
    // could otherwise write to the socket at the same moment and corrupt each other's bytes.
    private async Task SendAsync(Envelope envelope){
        await _sendLock.WaitAsync(_cts.Token);
        try{
            await _connection.SendAsync(envelope, _cts.Token);
        }
        finally{
            _sendLock.Release();
        }
    }

    // An intent that carries data, e.g. SET_LINK_COST { linkId, cost }.
    public async Task SendIntentAsync<T>(string action, T payload){
        try{
            var seq = Interlocked.Increment(ref _seq);
            await SendAsync(Envelope.Create(MessageTypes.Intent, seq, payload, action));
        }
        catch (OperationCanceledException) { }
        catch (Exception ex){
            ErrorMessage = $"Send failed: {ex.Message}";
        }
    }

    // An intent with no data, e.g. RETRY or FLUSH_CACHE.
    public async Task SendEmptyIntentAsync(string action){
        try{
            var seq = Interlocked.Increment(ref _seq);
            await SendAsync(Envelope.Empty(MessageTypes.Intent, seq, action));
        }
        catch (OperationCanceledException) { }
        catch (Exception ex){
            ErrorMessage = $"Send failed: {ex.Message}";
        }
    }

    private Task AddFirewallRuleAsync(FirewallRuleDto rule) =>
        SendIntentAsync(IntentActions.AddRule, new AddRuleIntent(rule));

    // ------------------------------------------------------------------
    // 7. Receiving: one small method per message type
    // ------------------------------------------------------------------
    private void Apply(Envelope envelope){
        switch (envelope.Type){
            case MessageTypes.Welcome:  OnWelcome(envelope.ReadPayload<WelcomeMessage>()); break;
            case MessageTypes.Snapshot: OnSnapshot(envelope.ReadPayload<SnapshotMessage>()); break;
            case MessageTypes.Event:    OnEvent(envelope.ReadPayload<EventMessage>()); break;
            case MessageTypes.Alert:    OnAlert(envelope.ReadPayload<AlertMessage>()); break;
            case MessageTypes.Error:    OnError(envelope.ReadPayload<ErrorMessage>()); break;
            case MessageTypes.RoundEnd: OnRoundEnd(envelope.ReadPayload<RoundEndMessage>()); break;
            // PONG and anything unknown are ignored.
        }
    }

    private void OnWelcome(WelcomeMessage welcome){
        _joined = true;
        _tickMs = welcome.TickMs;
        StatusLine = $"Joined as {welcome.Role}";
    }

    private void OnSnapshot(SnapshotMessage snap){
        Tick = snap.Tick;
        Phase = snap.Round.Phase.ToString();
        Score = $"{snap.Score.Defenders} / {snap.Score.Attacker}";
        Snapshot = snap;

        // If the server starts a new round, hide the old results.
        var newRoundStarting = snap.Round.Phase == RoundPhase.Waiting || snap.Round.Phase == RoundPhase.Countdown;
        if (newRoundStarting && RoundEnd is not null)
            RoundEnd = null;

        StatusLine = snap.Client is not null   ? $"Client: {snap.Client.Status}"
                   : snap.Router is not null   ? $"Router: {snap.Router.Routes.Count} routes"
                   : snap.Firewall is not null ? $"FW: {snap.Firewall.Rules.Count} rules"
                   : snap.Dns is not null      ? $"DNS: {snap.Dns.Cache.Count} cached"
                   : "Waiting…";
    }

    private void OnEvent(EventMessage ev) => AddLog($"[{FormatTick(ev.Tick)}] {ev.Text}");

    private void OnAlert(AlertMessage alert) =>
        AddLog($"[{FormatTick(alert.Tick)}] ALERT {alert.Kind}: {alert.Text}");

    private void OnError(ErrorMessage error){
        var text = $"! {error.Code}: {error.Text}";
        AddLog(text);
        _ = FlashErrorAsync(text);
    }

    private void OnRoundEnd(RoundEndMessage end){
        RoundEnd = end;
        StatusLine = "Round ended";
    }

    // ------------------------------------------------------------------
    // 8. Small helpers
    // ------------------------------------------------------------------
    private string FormatTick(long tick) =>
        TimeSpan.FromMilliseconds(tick * _tickMs).ToString(@"mm\:ss");

    private void AddLog(string line){
        LogLines.Insert(0, line);                                   // newest on top
        while (LogLines.Count > MaxLogLines)
            LogLines.RemoveAt(LogLines.Count - 1);
    }

    // Show a message in red for 3 seconds, then clear it (unless a newer one replaced it).
    private async Task FlashErrorAsync(string message){
        ErrorMessage = message;
        await Task.Delay(3000);
        if (ErrorMessage == message) ErrorMessage = "";
    }
}