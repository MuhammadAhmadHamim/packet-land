using System.Globalization;

namespace PacketLand.ClientCore;

/// <summary>
/// Where a client connects. Read from --host and --port, so every PC can point at the server's address.
/// Defaults: 127.0.0.1 port 5000.
/// </summary>
public sealed record ConnectionOptions(string Host, int Port){
    public const string DefaultHost = "127.0.0.1";
    public const int DefaultPort = 5000;

    private static readonly Lazy<ConnectionOptions> Cached = new(LoadFromCommandLine);

    /// <summary>The options of this process, read once from its own command line.</summary>
    public static ConnectionOptions Current => Cached.Value;

    /// <summary>For display, e.g. "192.168.1.20:5000".</summary>
    public string Endpoint => $"{Host}:{Port}";

    /// <summary>
    /// Reads --host and --port (also written as --host=value). Every other argument is ignored,
    /// because the programs read their own flags (--roles, --use-fixtures) separately.
    /// Throws ArgumentException with a readable message for bad input.
    /// </summary>
    public static ConnectionOptions Parse(IEnumerable<string> args){
        var list = args.ToList();

        var host = (ReadValue(list, "--host") ?? DefaultHost).Trim();
        if (host.Length == 0)
            throw new ArgumentException("--host needs a value, for example --host 192.168.1.20.");

        var port = DefaultPort;
        var portText = ReadValue(list, "--port");
        if (portText is not null
            && (!int.TryParse(portText, NumberStyles.None, CultureInfo.InvariantCulture, out port)
                || port is < 1 or > 65535)){
            throw new ArgumentException($"--port must be a number from 1 to 65535 (got '{portText}').");
        }

        return new ConnectionOptions(host, port);
    }

    private static string? ReadValue(List<string> args, string name){
        for (var i = 0; i < args.Count; i++){
            var arg = args[i];

            if (arg.StartsWith(name + "=", StringComparison.OrdinalIgnoreCase))
                return arg[(name.Length + 1)..];

            if (string.Equals(arg, name, StringComparison.OrdinalIgnoreCase)){
                var missing = i + 1 >= args.Count || args[i + 1].StartsWith("--", StringComparison.Ordinal);
                if (missing)
                    throw new ArgumentException($"{name} needs a value.");
                return args[i + 1];
            }
        }
        return null;
    }

    private static ConnectionOptions LoadFromCommandLine(){
        try{
            // The first element is the program itself, so skip it.
            return Parse(Environment.GetCommandLineArgs().Skip(1));
        }
        catch (ArgumentException ex){
            Console.Error.WriteLine($"Error: {ex.Message}");
            Environment.Exit(2);
            throw;
        }
    }
}