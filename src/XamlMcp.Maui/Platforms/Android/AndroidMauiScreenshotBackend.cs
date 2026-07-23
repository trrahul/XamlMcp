using System.Globalization;
using Android.Graphics;
using Android.Views;
using XamlMcp.Maui.Platform;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using Color = Android.Graphics.Color;
using View = Android.Views.View;
using AndroidWindow = Android.Views.Window;
using AndroidRect = Android.Graphics.Rect;

namespace XamlMcp.Maui.Platforms.Android;

/// <summary>Captures an Android activity root or attached MAUI handler view as bounded PNG.</summary>
internal sealed class AndroidMauiScreenshotBackend : IMauiScreenshotBackend
{
    public async Task<ScreenshotResult> CaptureAsync(
        MauiPlatformViewLease? target,
        ScreenshotRequest request,
        CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            throw new InspectorRpcException(
                InspectorErrorCode.UnsupportedCapability,
                "Android screenshots require API 26 or later.");
        }

        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        if (request.MaxBytes <= 0) { throw Invalid("maxBytes must be positive"); }

        var owner = target?.Owner as AndroidMauiViewOwner;
        var activity = owner?.Activity ?? AndroidMauiComposition.CurrentActivity
            ?? throw Invalid("the MAUI application has no current Android activity");
        var window = owner?.Window ?? activity.Window
            ?? throw Invalid("the current Android activity has no window");
        var decor = owner?.DecorView ?? window.DecorView
            ?? throw Invalid("the current Android window has no decor view");
        var view = target?.PlatformView as View ?? decor;
        if (target is not null) { target.EnsureCurrent(); }
        if (!view.IsAttachedToWindow || view.Visibility != ViewStates.Visible
            || view.Width <= 0 || view.Height <= 0)
        {
            throw Invalid("the requested MAUI node is detached, hidden, or has no rendered bounds");
        }

        var rect = WindowRect(view, decor);
        EnsureSize(rect.Width, rect.Height);
        using var bitmap = Bitmap.CreateBitmap(
            rect.Width,
            rect.Height,
            Bitmap.Config.Argb8888!)
            ?? throw Invalid("Android could not allocate the screenshot bitmap");
        var status = await CopyAsync(window, rect, bitmap, cancellationToken).ConfigureAwait(true);
        if (status != AndroidPixelCopyOutcome.Success)
        {
            if (target is not null && AndroidScreenshotPolicy.CanUseCanvasFallback(IsSurfaceBacked(view)))
            {
                DrawFallback(view, bitmap);
            }
            else
            {
                throw PixelCopyFailure(status);
            }
        }
        if (target is not null) { target.EnsureCurrent(); }

        using var finalBitmap = request.Background is { } background
            ? Composite(bitmap, ParseColor(background))
            : null;
        var encoded = Encode(finalBitmap ?? bitmap);
        var cap = Math.Min(request.MaxBytes, MauiResponseLimits.MaxBytes);
        if (encoded.Length > cap)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.TooLarge,
                $"MAUI screenshot is {encoded.Length.ToString(CultureInfo.InvariantCulture)} bytes, exceeding maxBytes {cap.ToString(CultureInfo.InvariantCulture)}");
        }
        cancellationToken.ThrowIfCancellationRequested();
        var scale = activity.Resources?.DisplayMetrics?.Density ?? 1f;
        return new ScreenshotResult("png", bitmap.Width, bitmap.Height, scale, encoded);
    }

    private static AndroidPixelRect WindowRect(View view, View decor)
    {
        if (ReferenceEquals(view, decor))
        {
            return new AndroidPixelRect(0, 0, decor.Width, decor.Height);
        }
        var viewScreen = new int[2];
        var decorScreen = new int[2];
        view.GetLocationOnScreen(viewScreen);
        decor.GetLocationOnScreen(decorScreen);
        var screen = new AndroidPixelRect(
            viewScreen[0],
            viewScreen[1],
            checked(viewScreen[0] + view.Width),
            checked(viewScreen[1] + view.Height));
        var result = AndroidScreenshotPolicy.ToWindowRect(
            screen, decorScreen[0], decorScreen[1], decor.Width, decor.Height);
        if (result.Width <= 0 || result.Height <= 0)
        {
            throw Invalid("the requested MAUI node has no visible window intersection");
        }
        return result;
    }

    private static async Task<AndroidPixelCopyOutcome> CopyAsync(
        AndroidWindow window,
        AndroidPixelRect source,
        Bitmap bitmap,
        CancellationToken cancellationToken)
    {
        using var listener = new PixelCopyListener();
        using var rect = new AndroidRect(source.Left, source.Top, source.Right, source.Bottom);
        var handler = window.DecorView?.Handler
            ?? throw Invalid("the Android window has no main-thread handler");
        if (!OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            throw new InspectorRpcException(
                InspectorErrorCode.UnsupportedCapability,
                "Android screenshots require API 26 or later.");
        }
        PixelCopy.Request(window, rect, bitmap, listener, handler);
        // Once requested, PixelCopy owns the destination until its callback. Do not abandon and
        // dispose the bitmap on caller cancellation while Android may still be writing into it.
        var result = await listener.Completion.ConfigureAwait(true);
        if (cancellationToken.IsCancellationRequested)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.OutcomeIndeterminate,
                "Android PixelCopy was requested before cancellation; its outcome is indeterminate.");
        }
        return AndroidScreenshotPolicy.MapStatus(result);
    }

    private static void DrawFallback(View view, Bitmap bitmap)
    {
        try
        {
            using var canvas = new Canvas(bitmap);
            view.Draw(canvas);
        }
        catch (Exception)
        {
            throw Invalid("Android could not draw this ordinary MAUI view");
        }
    }

    private static bool IsSurfaceBacked(View view)
    {
        if (view is SurfaceView or TextureView) { return true; }
        if (view is not ViewGroup group) { return false; }
        for (var index = 0; index < group.ChildCount; index++)
        {
            if (group.GetChildAt(index) is { } child && IsSurfaceBacked(child)) { return true; }
        }
        return false;
    }

    private static Bitmap Composite(Bitmap source, Color background)
    {
        var result = Bitmap.CreateBitmap(source.Width, source.Height, Bitmap.Config.Argb8888!)
            ?? throw Invalid("Android could not allocate the composited screenshot bitmap");
        using var canvas = new Canvas(result);
        canvas.DrawColor(background);
        canvas.DrawBitmap(source, 0, 0, null);
        return result;
    }

    private static Color ParseColor(string text)
    {
        if (text.Length is not (7 or 9) || text[0] != '#')
        {
            throw Invalid("background must be #RRGGBB or #AARRGGBB");
        }
        try { return Color.ParseColor(text); }
        catch (ArgumentException) { throw Invalid("background must be #RRGGBB or #AARRGGBB"); }
    }

    private static byte[] Encode(Bitmap bitmap)
    {
        using var stream = new MemoryStream();
        if (!bitmap.Compress(Bitmap.CompressFormat.Png!, 100, stream))
        {
            throw Invalid("Android could not encode the screenshot as PNG");
        }
        return stream.ToArray();
    }

    private static void EnsureSize(int width, int height)
    {
        var outcome = AndroidScreenshotPolicy.ValidateSize(
            width, height, MauiResponseLimits.MaxSidePixels, MauiResponseLimits.MaxTotalPixels);
        if (outcome == AndroidScreenshotSizeOutcome.Valid) { return; }
        if (outcome == AndroidScreenshotSizeOutcome.Empty)
        {
            throw Invalid("Android returned empty screenshot bounds");
        }
        throw new InspectorRpcException(
            InspectorErrorCode.TooLarge,
            "MAUI screenshot dimensions exceed the configured pixel cap");
    }

    private static InspectorRpcException PixelCopyFailure(AndroidPixelCopyOutcome status)
        => status == AndroidPixelCopyOutcome.Timeout
            ? new InspectorRpcException(
                InspectorErrorCode.AppUnresponsive,
                "Android PixelCopy timed out before producing a screenshot.")
            : Invalid($"Android PixelCopy could not capture this surface ({status}).");

    private static InspectorRpcException Invalid(string message)
        => new(InspectorErrorCode.InvalidQuery, message);

    private sealed class PixelCopyListener : Java.Lang.Object, PixelCopy.IOnPixelCopyFinishedListener
    {
        private readonly TaskCompletionSource<int> _completion =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<int> Completion => _completion.Task;
        void PixelCopy.IOnPixelCopyFinishedListener.OnPixelCopyFinished(int copyResult)
            => _completion.TrySetResult(copyResult);
    }
}
