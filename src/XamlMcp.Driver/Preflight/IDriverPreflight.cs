namespace XamlMcp.Driver.Preflight;

/// <summary>Call-time environment check; null means pass, otherwise the typed error slug.</summary>
public interface IDriverPreflight
{
    string? Check(int targetPid);
}
