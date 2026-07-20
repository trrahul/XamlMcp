namespace XamlMcp.Maui.Platforms.Android;

internal readonly record struct AndroidLifecycleDecision(
    bool EnsureStarted = false,
    bool StopAgent = false);

/// <summary>SDK-free activity state policy shared by Android callbacks and host tests.</summary>
internal sealed class AndroidMauiLifecyclePolicy<TActivity> where TActivity : class
{
    private readonly object _gate = new();
    private readonly HashSet<TActivity> _activities = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<TActivity> _resumed = new(ReferenceEqualityComparer.Instance);
    private TActivity? _current;
    private bool _startRequested;

    public int ActivityCount
    {
        get { lock (_gate) { return _activities.Count; } }
    }

    public TActivity? CurrentActivity
    {
        get { lock (_gate) { return _current; } }
    }

    public AndroidLifecycleDecision Created(TActivity activity)
    {
        ArgumentNullException.ThrowIfNull(activity);
        lock (_gate)
        {
            _activities.Add(activity);
            _current ??= activity;
            return default;
        }
    }

    public AndroidLifecycleDecision Resumed(TActivity activity)
    {
        ArgumentNullException.ThrowIfNull(activity);
        lock (_gate)
        {
            _activities.Add(activity);
            var firstResume = _resumed.Add(activity);
            _current = activity;
            var ensureStarted = firstResume && !_startRequested;
            _startRequested |= ensureStarted;
            return new AndroidLifecycleDecision(EnsureStarted: ensureStarted);
        }
    }

    public AndroidLifecycleDecision Paused(TActivity activity)
    {
        ArgumentNullException.ThrowIfNull(activity);
        lock (_gate)
        {
            _resumed.Remove(activity);
            return default;
        }
    }

    public void AgentStarted()
    {
        lock (_gate) { _startRequested = true; }
    }

    public bool TryStartAgent(Action startAgent, Action<Exception> reportFailure)
    {
        ArgumentNullException.ThrowIfNull(startAgent);
        ArgumentNullException.ThrowIfNull(reportFailure);
        try
        {
            startAgent();
            AgentStarted();
            return true;
        }
        catch (Exception exception)
        {
            try { reportFailure(exception); }
            catch (Exception) { }
            return false;
        }
    }

    public AndroidLifecycleDecision Stopped(TActivity activity)
    {
        ArgumentNullException.ThrowIfNull(activity);
        return default;
    }

    public AndroidLifecycleDecision Destroyed(TActivity activity)
    {
        ArgumentNullException.ThrowIfNull(activity);
        lock (_gate)
        {
            _resumed.Remove(activity);
            var removed = _activities.Remove(activity);
            if (ReferenceEquals(_current, activity))
            {
                _current = _resumed.FirstOrDefault() ?? _activities.FirstOrDefault();
            }
            var stop = removed && _activities.Count == 0 && _startRequested;
            if (stop) { _startRequested = false; }
            return new AndroidLifecycleDecision(StopAgent: stop);
        }
    }
}
