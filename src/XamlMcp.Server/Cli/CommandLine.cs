namespace XamlMcp.Server.Cli;

internal enum ServerCommandKind
{
    Serve,
    Doctor,
    Init,
    Run,
    Version,
    Help,
}

internal sealed record ServerCommandInvocation(ServerCommandKind Kind, string[] Arguments);

internal static class CommandLine
{
    public static ServerCommandInvocation Parse(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args.Length == 0 || args[0].StartsWith("-", StringComparison.Ordinal)
            && args[0] is not "--version" and not "--help" and not "-h")
        {
            return new ServerCommandInvocation(ServerCommandKind.Serve, args);
        }

        return args[0] switch
        {
            "serve" => Command(ServerCommandKind.Serve, args),
            "doctor" => Command(ServerCommandKind.Doctor, args),
            "init" => Command(ServerCommandKind.Init, args),
            "run" => Command(ServerCommandKind.Run, args),
            "--version" => new(ServerCommandKind.Version, args[1..]),
            "--help" or "-h" => new(ServerCommandKind.Help, args[1..]),
            _ => throw new ArgumentException($"unknown command '{args[0]}'"),
        };
    }

    private static ServerCommandInvocation Command(ServerCommandKind kind, string[] args)
        => new(kind, args[1..]);
}
