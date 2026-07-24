namespace XamlMcp.Driver;

/// Pure baseline-delta logic: new, visible windows whose GW_OWNER chain reaches a baseline window.
public static class DialogMatcher
{
    /// <summary>The Win32 window class name of a native (common dialog / message box) dialog.</summary>
    public const string NativeDialogClassName = "#32770";

    // Spike-observed owner chains (dialog -> combo popup) are shallow; this bounds pathological
    // cycles without ever being hit by real Win32 owner chains.
    private const int MaxOwnerChainHops = 16;

    /// <summary>New owned windows whose class name identifies them as native (#32770) dialogs.</summary>
    public static IReadOnlyList<TopLevelWindow> FindNewOwnedNativeDialogs(
        IReadOnlyList<TopLevelWindow> baseline, IReadOnlyList<TopLevelWindow> current)
        => FindNewOwnedDialogs(baseline, current)
            .Where(w => w.ClassName == NativeDialogClassName)
            .ToList();

    public static IReadOnlyList<TopLevelWindow> FindNewOwnedDialogs(
        IReadOnlyList<TopLevelWindow> baseline, IReadOnlyList<TopLevelWindow> current)
    {
        var baselineHwnds = new HashSet<nint>(baseline.Select(w => w.Hwnd));
        var currentByHwnd = current.ToDictionary(w => w.Hwnd);

        var result = new List<TopLevelWindow>();
        foreach (var window in current)
        {
            if (baselineHwnds.Contains(window.Hwnd)) continue;
            if (!window.IsVisible) continue;
            if (OwnerChainReachesBaseline(window.Owner, currentByHwnd, baselineHwnds))
            {
                result.Add(window);
            }
        }

        return result;
    }

    private static bool OwnerChainReachesBaseline(
        nint owner, IReadOnlyDictionary<nint, TopLevelWindow> currentByHwnd, HashSet<nint> baselineHwnds)
    {
        for (var hop = 0; hop < MaxOwnerChainHops; hop++)
        {
            if (owner == 0) return false;
            if (baselineHwnds.Contains(owner)) return true;
            if (!currentByHwnd.TryGetValue(owner, out var ownerWindow)) return false;
            owner = ownerWindow.Owner;
        }

        return false;
    }
}
