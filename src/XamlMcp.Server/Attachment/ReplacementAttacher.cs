using System.Text.Json;
using ModelContextProtocol;
using XamlMcp.Protocol;
using XamlMcp.Server.Catalog;

namespace XamlMcp.Server.Attachment;

internal sealed class ReplacementAttacher(CompositeAgentCatalog catalog)
{
    private static readonly TimeSpan s_pollDelay = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan s_probeTimeout = TimeSpan.FromSeconds(5);

    public async Task<ReplacementConnection> WaitAsync(
        ReplacementAnchor anchor,
        int timeoutMs,
        CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(timeoutMs));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            timeout.Token);
        var observations = new Dictionary<string, ReplacementCandidate>(StringComparer.Ordinal);
        var pollCount = 0;
        IReadOnlyList<AgentCatalogItem> lastCatalog = [];
        try
        {
            while (true)
            {
                lastCatalog = await catalog.ListAsync(deadline.Token).ConfigureAwait(false);
                pollCount++;
                var matches = lastCatalog.Where(anchor.Matches).ToArray();
                foreach (var item in matches)
                {
                    var state = anchor.BaselineInstanceIds.Contains(item.InstanceId)
                        ? "baseline-instance"
                        : observations.TryGetValue(item.InstanceId, out var previous)
                            ? previous.State
                            : "discovered";
                    observations[item.InstanceId] = ReplacementCandidate.From(
                        item,
                        state);
                }

                var eligible = matches
                    .Where(item => !anchor.BaselineInstanceIds.Contains(item.InstanceId))
                    .ToArray();
                if (eligible.Length > 1)
                {
                    throw ReplacementErrors.Ambiguous(
                        timeoutMs,
                        pollCount,
                        observations.Count,
                        Ordered(observations));
                }

                if (eligible.Length == 1)
                {
                    var item = eligible[0];
                    AgentClient? client = null;
                    try
                    {
                        client = await AgentClient.ConnectAsync(
                            item.Connector,
                            item.Token,
                            $"agent '{item.InstanceId}'",
                            deadline.Token).ConfigureAwait(false);
                        if (ProtocolInfo.DescribeMismatch(client.Capabilities.ProtocolVersion) is not null)
                        {
                            observations[item.InstanceId] = ReplacementCandidate.From(
                                item,
                                "authentication-failed");
                            await client.DisposeAsync().ConfigureAwait(false);
                            client = null;
                        }
                        else
                        {
                            var scope = client.Capabilities.Tools.TryGetValue("tree.logical", out var logical)
                                && logical
                                    ? "logical"
                                    : "visual";
                            var originalCallTimeout = client.CallTimeout;
                            try
                            {
                                client.CallTimeout = s_probeTimeout;
                                var probe = await client.CallAsync(
                                    ProtocolMethods.GetTree,
                                    new TreeRequest { Scope = scope, Depth = 0, MaxNodes = 1 },
                                    deadline.Token).ConfigureAwait(false);
                                ValidateProbe(probe);
                            }
                            finally
                            {
                                client.CallTimeout = originalCallTimeout;
                            }
                            return new ReplacementConnection(item, client, lastCatalog);
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        observations[item.InstanceId] = ReplacementCandidate.From(
                            item,
                            client is null ? "connection-failed" : "unresponsive");
                        if (client is not null)
                        {
                            await client.DisposeAsync().ConfigureAwait(false);
                        }
                        throw;
                    }
                    catch (Exception exception)
                    {
                        observations[item.InstanceId] = ReplacementCandidate.From(
                            item,
                            client is not null
                                ? "unresponsive"
                                : exception is McpException
                                    ? "authentication-failed"
                                    : "connection-failed");
                        if (client is not null)
                        {
                            await client.DisposeAsync().ConfigureAwait(false);
                        }
                    }
                }

                await Task.Delay(s_pollDelay, deadline.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (
            timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw ReplacementErrors.Timeout(
                timeoutMs,
                pollCount,
                observations.Count,
                Ordered(observations));
        }
    }

    private static IReadOnlyList<ReplacementCandidate> Ordered(
        IReadOnlyDictionary<string, ReplacementCandidate> observations)
        => observations.Values
            .OrderBy(candidate => StatePriority(candidate.State))
            .ThenBy(candidate => candidate.InstanceId, StringComparer.Ordinal)
            .ToArray();

    private static int StatePriority(string state)
        => state switch
        {
            "unresponsive" => 0,
            "authentication-failed" => 1,
            "connection-failed" => 2,
            "discovered" => 3,
            "baseline-instance" => 4,
            _ => 5,
        };

    private static void ValidateProbe(JsonElement probe)
    {
        TreeResult? tree;
        try
        {
            tree = probe.Deserialize<TreeResult>(InspectorJson.Options);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The readiness tree response was malformed.", exception);
        }

        if (tree is null
            || tree.SnapshotId <= 0
            || tree.Roots is null
            || tree.Roots.Count > 1
            || tree.TotalNodes is < 0 or > 1
            || tree.TotalNodes != tree.Roots.Count
            || tree.OmittedNodes < 0)
        {
            throw new InvalidDataException("The readiness tree response was malformed.");
        }
    }
}
