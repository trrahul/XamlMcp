using Android.App;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.LifecycleEvents;
using MauiApplication = Microsoft.Maui.Controls.Application;

namespace XamlMcp.Maui.Platforms.Android;

/// <summary>Tracks Android activities and starts/stops the private loopback agent idempotently.</summary>
internal static class AndroidMauiLifecycle
{
    public static void Configure(MauiAppBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ConfigureLifecycleEvents(events => events.AddAndroid(android => android
            .OnCreate((activity, _) =>
            {
                AndroidMauiComposition.Activities.Created(activity);
                AndroidMauiComposition.Journal.Record("activity-created", "/android/activity");
                PostEnsureStarted(activity);
            })
            .OnResume(activity =>
            {
                AndroidMauiComposition.Activities.Resumed(activity);
                AndroidMauiComposition.Journal.Record("activity-resumed", "/android/activity");
                PostEnsureStarted(activity);
            })
            .OnPause(activity =>
            {
                AndroidMauiComposition.Activities.Paused(activity);
                AndroidMauiComposition.Journal.Record("activity-paused", "/android/activity");
            })
            .OnStop(activity =>
            {
                AndroidMauiComposition.Activities.Stopped(activity);
                AndroidMauiComposition.Journal.Record("activity-stopped", "/android/activity");
            })
            .OnDestroy(activity =>
            {
                AndroidMauiComposition.Journal.Record("activity-destroyed", "/android/activity");
                if (AndroidMauiComposition.Activities.Destroyed(activity).StopAgent)
                {
                    MauiAgentRuntime.Stop();
                }
            })));
    }

    private static void PostEnsureStarted(Activity activity)
    {
        void StartWhenReady()
        {
            if (AndroidMauiComposition.Activities.ActivityCount == 0)
            {
                return;
            }
            var application = MauiApplication.Current;
            if (application?.Windows.Any(window => window.Handler?.PlatformView is not null) == true)
            {
                AndroidMauiComposition.Journal.Record("window-ready", "/android/window");
                AndroidMauiComposition.Activities.TryStartAgent(
                    MauiAgentRuntime.EnsureStarted,
                    _ => AndroidMauiComposition.Journal.Record(
                        "agent-start-failed", "/android/agent"));
            }
        }

        var decor = activity.Window?.DecorView;
        if (decor is null || !decor.Post(StartWhenReady))
        {
            StartWhenReady();
        }
    }
}
