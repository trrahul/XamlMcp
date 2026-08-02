using XamlMcp.Server.Cli;

return await ServerApplication.CreateDefault()
    .RunAsync(args, Console.Out, Console.Error, CancellationToken.None);
