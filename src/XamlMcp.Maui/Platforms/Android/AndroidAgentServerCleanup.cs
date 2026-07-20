namespace XamlMcp.Maui.Platforms.Android;

internal static class AndroidAgentServerCleanup
{
    public static async Task RunAsync(
        Task completion,
        Task stopRequested,
        Action disposeStopping)
    {
        try
        {
            try
            {
                await completion.ConfigureAwait(false);
            }
            catch
            {
                // Completion is the sole public listener-fault channel. Cleanup observes that
                // fault only to prevent a second faulted housekeeping task.
            }

            await stopRequested.ConfigureAwait(false);
        }
        finally
        {
            disposeStopping();
        }
    }
}
