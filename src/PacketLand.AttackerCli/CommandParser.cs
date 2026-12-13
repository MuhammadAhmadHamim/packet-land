using PacketLand.Core.Messages;
using PacketLand.Core.Model;

namespace PacketLand.AttackerCli;

public enum CommandKind { Intent, Help, Status, Quit, Invalid }

public sealed record ParsedCommand(CommandKind Kind, Envelope? Intent, string? Error);

public static class CommandParser {
    public static ParsedCommand Parse(string line) {
        var tokens = line.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0) return new(CommandKind.Invalid, null, "Empty input.");

        return tokens[0].ToLowerInvariant() switch {
            "help"                          => new(CommandKind.Help, null, null),
            "status"                        => new(CommandKind.Status, null, null),
            "quit" or "exit"                => new(CommandKind.Quit, null, null),
            "syn-flood"                     => ParseSynFlood(tokens),
            "poison-dns"                    => ParsePoisonDns(tokens),
            "degrade" or "degrade-link"     => ParseDegrade(tokens),
            _                               => new(CommandKind.Invalid, null, $"Unknown command '{tokens[0]}'.")
        };
    }

    private static ParsedCommand ParseSynFlood(string[] tokens) {
        int? rate = null;
        bool spoof = false;

        for (int i = 1; i < tokens.Length; i++) {
            if (tokens[i] == "--rate" && i + 1 < tokens.Length) {
                if (!int.TryParse(tokens[i + 1], out var r))
                    return new(CommandKind.Invalid, null, "Rate must be a number.");
                rate = r;
                i++;
            }
            else if (tokens[i] == "--spoof") {
                spoof = true;
            }
            else {
                return new(CommandKind.Invalid, null, $"Unexpected token '{tokens[i]}'.");
            }
        }

        if (rate is null) return new(CommandKind.Invalid, null, "syn-flood requires --rate N.");

        var envelope = Envelope.Create(
            MessageTypes.Intent, 0,
            new SynFloodIntent(rate.Value, spoof),
            IntentActions.SynFlood);
        return new(CommandKind.Intent, envelope, null);
    }

    private static ParsedCommand ParsePoisonDns(string[] tokens) {
        if (tokens.Length != 3)
            return new(CommandKind.Invalid, null, "Usage: poison-dns <domain> <fake-ip>");

        var envelope = Envelope.Create(
            MessageTypes.Intent, 0,
            new PoisonDnsIntent(tokens[1], tokens[2]),
            IntentActions.PoisonDns);
        return new(CommandKind.Intent, envelope, null);
    }

    private static ParsedCommand ParseDegrade(string[] tokens) {
        if (tokens.Length != 2)
            return new(CommandKind.Invalid, null, "Usage: degrade <linkId>");

        var envelope = Envelope.Create(
            MessageTypes.Intent, 0,
            new DegradeLinkIntent(tokens[1]),
            IntentActions.DegradeLink);
        return new(CommandKind.Intent, envelope, null);
    }
}