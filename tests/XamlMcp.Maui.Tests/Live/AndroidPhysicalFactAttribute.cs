using Xunit;

namespace XamlMcp.Maui.Tests.Live;

public sealed class AndroidPhysicalFactAttribute : FactAttribute
{
    public AndroidPhysicalFactAttribute()
        => Skip = AndroidLivePrerequisites.GetSkipReason(requirePhysical: true);
}
