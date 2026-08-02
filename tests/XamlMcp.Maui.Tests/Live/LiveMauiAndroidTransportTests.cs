using Xunit;

namespace XamlMcp.Maui.Tests.Live;

[Collection(AndroidLiveCollection.Name)]
public sealed class LiveMauiAndroidTransportTests(AndroidAdbFixture fixture)
{
    [AndroidLiveFact]
    public async Task Emulator_Should_Authenticate_Reconnect_And_Replace_The_Instance_On_Restart()
    {
        Assert.True(fixture.ApiLevel >= 24);
        Assert.Equal(1, fixture.Descriptor.SchemaVersion);
        Assert.Equal("maui", fixture.Descriptor.FrameworkId);

        var wrong = await fixture.ProbeAuthenticationAsync("wrong-token");
        Assert.Equal("unauthenticated",
            wrong.GetProperty("error").GetProperty("data").GetProperty("code").GetString());

        await fixture.ConnectAsync();
        Assert.Equal("maui", (await fixture.CallResultAsync("getCapabilities"))
            .GetProperty("frameworkId").GetString());
        var foregroundPid = fixture.Descriptor.DevicePid;
        await fixture.BackgroundAsync();
        Assert.Equal("maui", (await fixture.CallResultAsync("getCapabilities"))
            .GetProperty("frameworkId").GetString());
        await fixture.ResumeAsync();
        Assert.Equal(foregroundPid, fixture.Descriptor.DevicePid);
        Assert.NotEmpty((await fixture.CallResultAsync(
            "getTree", new XamlMcp.Protocol.TreeRequest { Scope = "logical" }))
            .GetProperty("roots").EnumerateArray());
        await fixture.DisconnectAsync();

        await fixture.ConnectAsync();
        Assert.Equal("maui", (await fixture.CallResultAsync("getCapabilities"))
            .GetProperty("frameworkId").GetString());
        await fixture.DisconnectAsync();

        var previous = fixture.Descriptor;
        var replacement = await fixture.RestartAsync();
        Assert.NotEqual(previous.DevicePid, replacement.DevicePid);
        Assert.NotEqual(previous.ProcessStartMarker, replacement.ProcessStartMarker);
        Assert.NotEqual(previous.Token, replacement.Token);

        await fixture.ConnectAsync();
        await fixture.ReconnectDeviceAsync();
        Assert.False(await fixture.HasOwnedForwardAsync());
        await fixture.ConnectAsync();
        Assert.Equal("maui", (await fixture.CallResultAsync("getCapabilities"))
            .GetProperty("frameworkId").GetString());
        await fixture.DisconnectAsync();
        Assert.False(await fixture.HasOwnedForwardAsync());
    }
}
