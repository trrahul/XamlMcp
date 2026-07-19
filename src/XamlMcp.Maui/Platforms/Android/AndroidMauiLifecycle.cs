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
                PostEnsureStarted(activity);
            })
            .OnResume(activity =>
            {
                AndroidMauiComposition.Activities.Resumed(activity);
                PostEnsureStarted(activity);
            })
            .OnPause(activity => AndroidMauiComposition.Activities.Paused(activity))
            .OnStop(activity => AndroidMauiComposition.Activities.Stopped(activity))
            .OnDestroy(activity =>
            {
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
                MauiAgentRuntime.EnsureStarted();
                AndroidMauiComposition.Activities.AgentStarted();
            }
        }

        var decor = activity.Window?.DecorView;
        if (decor is null || !decor.Post(StartWhenReady))
        {
            StartWhenReady();
        }
    }
}
