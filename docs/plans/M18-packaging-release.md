# M18 Local Preview Release Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development
> (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use
> checkbox (`- [ ]`) syntax for tracking.

**Goal:** Produce one accepted, fully local `1.0.0-preview.1` candidate that builds, tests, packs,
inspects, consumes, and exercises all eight XamlMcp packages without publishing, tagging, pushing,
or adding CI.

> **Lean execution amendment (2026-07-24):** The approved implementation removes
> `eng/release/Test-ReleaseScripts.ps1`, its test-only process hooks, and Task 11's duplicate
> standalone packaged-Server smoke. Product tests and the seven real package-consumer proofs
> remain. The top-level runner invokes preflight, tests, pack, archive validation, and consumers
> directly.

**Architecture:** A Windows PowerShell harness under `eng/release/` creates a unique run directory,
uses one dependency-ordered package inventory, invokes focused build/test/package/consumer gates,
and writes redacted evidence. Product compatibility changes are implemented and tested before the
harness: WinUI compiles at Windows SDK 19041, and MAUI supports Android API 24+ while advertising
screenshots only on API 26+. A run is accepted only as one uninterrupted transaction; diagnostic
phase commands cannot merge results into a candidate.

**Tech Stack:** PowerShell 7, .NET SDK 10.0.3xx, .NET 8 consumer libraries, .NET 10 Server/Driver
and MAUI 10.0.80, NuGet package archives, xUnit 2.9.3, Avalonia 11.3.18 and 12.1.0, WPF, Windows
App SDK 2.3.1, Android SDK/ADB, ModelContextProtocol 1.4.1, and `dnx`.

## Global Constraints

- The only candidate version is `1.0.0-preview.1`; tracked `Directory.Build.props` stays
  `0.1.0-dev`.
- All work and evidence stay local. Do not add GitHub Actions, push, tag, upload to NuGet, publish
  to the MCP Registry, or promote stable `1.0.0`.
- Produce exactly these packages: `XamlMcp.Protocol`, `XamlMcp.Agent.Hosting`,
  `XamlMcp.Windows.Input`, `XamlMcp.Avalonia`, `XamlMcp.Wpf`, `XamlMcp.WinUI`, `XamlMcp.Maui`,
  and `XamlMcp.Server`.
- Framework-neutral/Avalonia/WPF/WinUI consumer libraries keep .NET 8 floors. The standalone
  Server and private Driver payload keep .NET 10.
- Avalonia compatibility rows are exactly `11.3.18` and `12.1.0`. Release consumers attach through
  `AppBuilder.AttachXamlMcp()` and launch with `XAML_MCP=1`.
- `XamlMcp.WinUI` targets `net8.0-windows10.0.19041.0`, retains runtime minimum
  `10.0.17763.0`, and supports the current Windows App SDK 2.3.1 line.
- WPF functional tests and its fresh consumer run in Debug against Release-built packages.
  Release tests prove the `[Conditional("DEBUG")]` omission contract and invoke the packaged
  method through reflection where method behavior must still be tested.
- `XamlMcp.Maui` stays on MAUI 10.0.80, supports Android API 24+, advertises screenshots only on
  API 26+, and returns `UnsupportedCapability` for screenshot requests on API 24–25.
- API 24 and API 26+ emulator lanes are both mandatory. Physical Android hardware remains optional
  and cannot satisfy either emulator lane.
- Do not add a tracked `global.json`. Release commands use a run-local ephemeral file with SDK
  baseline `10.0.301`, `rollForward: latestPatch`, and `allowPrerelease: false`; preflight accepts
  only a resolved stable SDK `>=10.0.301` and `<10.0.400`.
- The accepted host is Windows x64 in an interactive session. Moving the gate to unattended
  execution or CI requires a new design because mandatory Driver choreography needs an input
  desktop.
- Every package consumer uses the current run's local feed, a run-private NuGet cache, and no
  XamlMcp project reference.
- Every change follows test-first order, Release warnings remain errors, and each task ends in its
  own commit.

## File and responsibility map

| Path | Responsibility |
|---|---|
| `eng/release-packages.json` | Single dependency-ordered package inventory and SDK policy |
| `eng/release/Release.Common.psm1` | Run context, process execution, redaction, result writing, and cleanup |
| `eng/release/Initialize-LocalReleaseEnvironment.ps1` | Explicit workload-mutating bootstrap |
| `eng/release/Test-ReleasePreflight.ps1` | Read-only host, git, SDK, workload, ADB, and inventory checks |
| `eng/release/Invoke-ReleaseTests.ps1` | Mandatory build/test matrix with TRX validation |
| `eng/release/Invoke-ReleasePack.ps1` | Manifest rendering and eight candidate pack operations |
| `eng/release/Test-ReleasePackages.ps1` | Direct nupkg/nuspec/content/dependency verification |
| `eng/release/Invoke-ReleaseConsumers.ps1` | Seven isolated package-consumer rows |
| `eng/release/Invoke-PackagedServerSmoke.ps1` | `dnx`-launched Server plus real MCP client proof |
| `eng/release/Invoke-LocalPreview.ps1` | Only accepted-candidate entry point |
| `eng/release/Test-ReleaseScripts.ps1` | Fast tests for release-script pure behavior |
| `eng/release/templates/server.json` | Version-tokenized MCP Server manifest |
| `tests/XamlMcp.Tests/Packaging/ReleaseInventoryTests.cs` | Product inventory and no-tracked-SDK-pin contract |
| `tests/XamlMcp.Tests/Packaging/ServerPackageMetadataTests.cs` | Server project/template source contract |
| `tests/XamlMcp.WinUI.Tests/Packaging/WinUiPackageTargetTests.cs` | WinUI compile/runtime floor contract |
| `tests/AvaloniaAttachProbe/` | New package-only Avalonia 11/12 Release consumer |
| `tests/WpfAttachProbe/run-consumer-proof.ps1` | New package-only WPF Debug consumer proof |
| `tests/PackageServerSmoke/` | Source-independent real MCP client for the packaged Server |
| Existing `tests/*AttachProbe/run-consumer-proof.ps1` files | Parameterized WinUI/MAUI consumers; no packing |

---

### Task 1: Establish the package inventory and harness-local SDK policy

**Files:**

- Create: `eng/release-packages.json`
- Create: `tests/XamlMcp.Tests/Packaging/ReleaseInventoryTests.cs`
- Modify: `docs/roadmap.md`

**Interfaces:**

- Produces: JSON properties `schemaVersion`, `candidateVersion`, `sdk.version`,
  `sdk.rollForward`, `sdk.allowPrerelease`, and ordered `packages[]` entries with `id`,
  `project`, and `frameworks`.
- Consumed by: Tasks 6–12 through `Read-ReleaseInventory -Path $inventoryPath`.

- [ ] **Step 1: Write the failing inventory tests**

Create `ReleaseInventoryTests.cs` with repository-root discovery matching the existing packaging
tests and these assertions:

```csharp
[Fact]
public void Release_Inventory_Should_Match_Every_Packable_Source_Project()
{
    var root = RepoRoot();
    using var document = JsonDocument.Parse(File.ReadAllBytes(
        Path.Combine(root, "eng", "release-packages.json")));
    var packages = document.RootElement.GetProperty("packages").EnumerateArray()
        .Select(item => (
            Id: item.GetProperty("id").GetString()!,
            Project: item.GetProperty("project").GetString()!))
        .ToArray();

    var declared = Directory.GetFiles(Path.Combine(root, "src"), "*.csproj",
            SearchOption.AllDirectories)
        .Where(path => XDocument.Load(path).Descendants("IsPackable")
            .Any(value => value.Value == "true"))
        .Select(path => (
            Id: Path.GetFileNameWithoutExtension(path),
            Project: Path.GetRelativePath(root, path).Replace('\\', '/')))
        .OrderBy(item => item.Id, StringComparer.Ordinal)
        .ToArray();

    Assert.Equal(8, packages.Length);
    Assert.Equal(declared, packages.OrderBy(item => item.Id, StringComparer.Ordinal));
    Assert.Equal(packages.Length, packages.Select(item => item.Id).Distinct().Count());
}

[Fact]
public void Release_Sdk_Policy_Should_Be_Run_Local()
{
    var root = RepoRoot();
    Assert.False(File.Exists(Path.Combine(root, "global.json")));
    using var document = JsonDocument.Parse(File.ReadAllBytes(
        Path.Combine(root, "eng", "release-packages.json")));
    var sdk = document.RootElement.GetProperty("sdk");
    Assert.Equal("10.0.301", sdk.GetProperty("version").GetString());
    Assert.Equal("latestPatch", sdk.GetProperty("rollForward").GetString());
    Assert.False(sdk.GetProperty("allowPrerelease").GetBoolean());
}
```

- [ ] **Step 2: Run the focused test and verify RED**

Run:

```powershell
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj -c Release `
  --filter FullyQualifiedName~ReleaseInventoryTests
```

Expected: FAIL because `eng/release-packages.json` does not exist.

- [ ] **Step 3: Add the exact inventory**

Create:

```json
{
  "schemaVersion": 1,
  "candidateVersion": "1.0.0-preview.1",
  "sdk": {
    "version": "10.0.301",
    "rollForward": "latestPatch",
    "allowPrerelease": false
  },
  "packages": [
    { "id": "XamlMcp.Protocol", "project": "src/XamlMcp.Protocol/XamlMcp.Protocol.csproj", "frameworks": ["net8.0"] },
    { "id": "XamlMcp.Agent.Hosting", "project": "src/XamlMcp.Agent.Hosting/XamlMcp.Agent.Hosting.csproj", "frameworks": ["net8.0"] },
    { "id": "XamlMcp.Windows.Input", "project": "src/XamlMcp.Windows.Input/XamlMcp.Windows.Input.csproj", "frameworks": ["net8.0"] },
    { "id": "XamlMcp.Avalonia", "project": "src/XamlMcp.Avalonia/XamlMcp.Avalonia.csproj", "frameworks": ["net8.0"] },
    { "id": "XamlMcp.Wpf", "project": "src/XamlMcp.Wpf/XamlMcp.Wpf.csproj", "frameworks": ["net8.0-windows"] },
    { "id": "XamlMcp.WinUI", "project": "src/XamlMcp.WinUI/XamlMcp.WinUI.csproj", "frameworks": ["net8.0-windows10.0.19041.0"] },
    { "id": "XamlMcp.Maui", "project": "src/XamlMcp.Maui/XamlMcp.Maui.csproj", "frameworks": ["net10.0", "net10.0-windows10.0.19041.0", "net10.0-android"] },
    { "id": "XamlMcp.Server", "project": "src/XamlMcp.Server/XamlMcp.Server.csproj", "frameworks": ["net10.0"] }
  ]
}
```

Update the M18 roadmap cell from `plan written` to
`in progress — local 1.0.0-preview.1 gate; no CI or publication`.

- [ ] **Step 4: Run the focused test and verify GREEN**

Run the Step 2 command.

Expected: PASS, 2 tests, 0 failed.

- [ ] **Step 5: Commit**

```powershell
git add eng/release-packages.json tests/XamlMcp.Tests/Packaging/ReleaseInventoryTests.cs docs/roadmap.md
git commit -m "build(m18): define local preview package inventory"
```

---

### Task 2: Lower and prove the WinUI compile floor

**Files:**

- Create: `tests/XamlMcp.WinUI.Tests/Packaging/WinUiPackageTargetTests.cs`
- Modify: `src/XamlMcp.WinUI/XamlMcp.WinUI.csproj`
- Modify: `tests/WinUiAttachProbe/WinUiAttachProbe.csproj`
- Modify: `tests/WinUiAttachProbe/run-consumer-proof.ps1`

**Interfaces:**

- Produces: product TFM `net8.0-windows10.0.19041.0` with runtime minimum
  `10.0.17763.0`.
- Produces: consumer script parameters `PackageFeed`, `PackageVersion`, `RunDirectory`.

- [ ] **Step 1: Write the failing project-contract test**

```csharp
[Fact]
public void Package_Should_Compile_At_19041_And_Run_From_17763()
{
    var project = XDocument.Load(Path.Combine(
        RepoRoot(), "src", "XamlMcp.WinUI", "XamlMcp.WinUI.csproj"));
    Assert.Equal("net8.0-windows10.0.19041.0",
        project.Descendants("TargetFramework").Single().Value);
    Assert.Equal("10.0.17763.0",
        project.Descendants("SupportedOSPlatformVersion").Single().Value);
    Assert.Equal("10.0.17763.0",
        project.Descendants("TargetPlatformMinVersion").Single().Value);
}
```

- [ ] **Step 2: Verify RED**

```powershell
dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj -c Release `
  --filter FullyQualifiedName~WinUiPackageTargetTests
```

Expected: FAIL; actual product TFM ends in `26100.0`.

- [ ] **Step 3: Lower product and consumer targets**

Change the product project and probe to:

```xml
<TargetFramework>net8.0-windows10.0.19041.0</TargetFramework>
<SupportedOSPlatformVersion>10.0.17763.0</SupportedOSPlatformVersion>
<TargetPlatformMinVersion>10.0.17763.0</TargetPlatformMinVersion>
```

In the probe, replace the literal package version with:

```xml
<XamlMcpPackageVersion Condition="'$(XamlMcpPackageVersion)' == ''">0.1.0-dev</XamlMcpPackageVersion>
<PackageReference Include="XamlMcp.WinUI" Version="$(XamlMcpPackageVersion)" />
```

Give `run-consumer-proof.ps1` this contract:

```powershell
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PackageFeed,
    [Parameter(Mandatory)][ValidatePattern('^1\.0\.0-preview\.1$')][string]$PackageVersion,
    [Parameter(Mandatory)][string]$RunDirectory
)
```

Remove its `dotnet pack` calls and hard-coded `artifacts/m17`/`0.1.0-dev` values. Restore with a
NuGet config whose first source is `$PackageFeed`, use
`$RunDirectory\nuget-packages\winui`, publish with
`-p:XamlMcpPackageVersion=$PackageVersion`, and retain the existing
`WinUiPackageConsumerLiveTests` runtime proof.

- [ ] **Step 4: Prove compile and source tests**

```powershell
dotnet build src/XamlMcp.WinUI/XamlMcp.WinUI.csproj -c Release
dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj -c Release `
  --filter FullyQualifiedName~WinUiPackageTargetTests
```

Expected: both commands succeed with 0 warnings and 0 errors.

- [ ] **Step 5: Commit**

```powershell
git add src/XamlMcp.WinUI tests/XamlMcp.WinUI.Tests tests/WinUiAttachProbe
git commit -m "fix(winui): lower package compile floor to Windows SDK 19041"
```

---

### Task 3: Lower Android to API 24 with typed screenshot degradation

**Files:**

- Modify: `src/XamlMcp.Maui/XamlMcp.Maui.csproj`
- Modify: `src/XamlMcp.Maui/buildTransitive/XamlMcp.Maui.targets`
- Modify: `src/XamlMcp.Maui/Platforms/Android/AndroidScreenshotPolicy.cs`
- Modify: `src/XamlMcp.Maui/Platforms/Android/AndroidMauiComposition.cs`
- Modify: `src/XamlMcp.Maui/Platforms/Android/AndroidMauiScreenshotBackend.cs`
- Modify: `samples/MauiSampleApp/MauiSampleApp.csproj`
- Modify: `tests/MauiAndroidTestHost/MauiAndroidTestHost.csproj`
- Modify: `tests/MauiAndroidAttachProbe/MauiAndroidAttachProbe.csproj`
- Modify: `tests/XamlMcp.Maui.Tests/Android/AndroidScreenshotPolicyTests.cs`
- Modify: `tests/XamlMcp.Maui.Tests/Android/AndroidBackendSourceTests.cs`
- Modify: `tests/XamlMcp.Maui.Tests/Composition/MauiCompositionTests.cs`
- Modify: `tests/XamlMcp.Maui.Tests/Packaging/MauiBuildTransitiveTargetsTests.cs`
- Modify: `docs/framework-feature-matrix.md`

**Interfaces:**

- Produces: `AndroidScreenshotPolicy.IsPixelCopyAvailable(int apiLevel)`.
- Produces: API-aware `MauiPlatformServices.ScreenshotAvailable`.
- Error contract: `InspectorErrorCode.UnsupportedCapability` below API 26.

- [ ] **Step 1: Write failing floor and screenshot-availability tests**

Add:

```csharp
[Theory]
[InlineData(24, false)]
[InlineData(25, false)]
[InlineData(26, true)]
[InlineData(35, true)]
public void PixelCopy_Availability_Should_Start_At_Api_26(int apiLevel, bool expected)
    => Assert.Equal(expected, AndroidScreenshotPolicy.IsPixelCopyAvailable(apiLevel));
```

Change the build-transitive test to `Android_Floor_Target_Should_Reject_23_And_Accept_24`, use
`SupportedOSPlatformVersion` 23 first, assert the error contains `24.0`, then replace 23 with 24
and expect success. Change project/source assertions from 26 to 24 and require these source
fragments:

```csharp
Assert.Contains("OperatingSystem.IsAndroidVersionAtLeast(26)", composition);
Assert.Contains("InspectorErrorCode.UnsupportedCapability", screenshotBackend);
```

- [ ] **Step 2: Verify RED**

```powershell
dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj -c Release -f net10.0 `
  --filter "FullyQualifiedName~AndroidScreenshotPolicyTests|FullyQualifiedName~MauiCompositionTests|FullyQualifiedName~MauiBuildTransitiveTargetsTests|FullyQualifiedName~AndroidBackendSourceTests"
```

Expected: failures for missing policy method, API 26 project/target values, and static screenshot
availability.

- [ ] **Step 3: Implement the API 24 package floor**

Set Android `SupportedOSPlatformVersion` to `24.0` in the product, sample, test host, and attach
probe. Change the build-transitive error to:

```xml
<Error Condition="'$(SupportedOSPlatformVersion)' == '' Or
  $([MSBuild]::VersionLessThan('$(SupportedOSPlatformVersion)', '24.0'))"
  Text="XamlMcp.Maui requires SupportedOSPlatformVersion 24.0 or later for Android." />
```

Add the pure policy:

```csharp
public static bool IsPixelCopyAvailable(int apiLevel) => apiLevel >= 26;
```

Replace the Android composition's static literal with:

```csharp
public static MauiPlatformServices Services { get; } = CreateServices();

private static MauiPlatformServices CreateServices()
{
    var screenshotAvailable = OperatingSystem.IsAndroidVersionAtLeast(26);
    return new MauiPlatformServices(
        s_resolver,
        s_screenshot,
        s_input,
        s_action,
        s_files,
        Journal,
        PackagedFilesAvailable: true,
        ScreenshotAvailable: screenshotAvailable,
        InputAvailable: true,
        PlatformActionsAvailable: true);
}
```

Place this check at the start of `CaptureAsync`, before resolving an Activity, Window, bitmap, or
calling `PixelCopy`:

```csharp
if (!OperatingSystem.IsAndroidVersionAtLeast(26))
{
    throw new InspectorRpcException(
        InspectorErrorCode.UnsupportedCapability,
        "Android screenshots require API 26 or later.");
}
```

Repeat the same `OperatingSystem.IsAndroidVersionAtLeast(26)` guard inside `CopyAsync` immediately
before `PixelCopy.Request`; this local guard is what the platform compatibility analyzer uses to
prove the API-26 call is safe.

- [ ] **Step 4: Align the feature matrix with the implemented split**

Change its three API-26-only claims to:

- platform summary: `Android API 24+ agent; screenshots require API 26+`;
- ADB transport: `API 24+ emulator evidence`;
- MAUI constraint: `Android API 24+ with debuggable ADB attach; PixelCopy screenshots API 26+`.

Do not rewrite completed M19 evidence or its completed implementation plan; they remain evidence of
the original API-26 baseline. The governing design change is already recorded in
`docs/specs/2026-07-19-m19-maui-multiplatform-backbone-design.md`; this task makes the product and
feature matrix match that amendment.

- [ ] **Step 5: Verify GREEN and analyzer guarding**

```powershell
dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj -c Release -f net10.0 `
  --filter "FullyQualifiedName~AndroidScreenshotPolicyTests|FullyQualifiedName~MauiCompositionTests|FullyQualifiedName~MauiBuildTransitiveTargetsTests|FullyQualifiedName~AndroidBackendSourceTests"
dotnet build src/XamlMcp.Maui/XamlMcp.Maui.csproj -c Release -f net10.0-android
```

Expected: focused tests pass; Android build has 0 warnings and 0 errors, including no unguarded
platform-API warning.

- [ ] **Step 6: Commit**

```powershell
git add src/XamlMcp.Maui samples/MauiSampleApp tests/MauiAndroidTestHost `
  tests/MauiAndroidAttachProbe tests/XamlMcp.Maui.Tests docs/framework-feature-matrix.md
git commit -m "feat(maui): support Android API 24 with screenshot gating"
```

---

### Task 4: Make Avalonia and WPF conditional-attach contracts explicit

**Files:**

- Modify: `tests/WpfAttachProbe/Program.cs`
- Modify: `tests/WpfAttachProbe/WpfAttachProbe.csproj`
- Modify: `tests/XamlMcp.Wpf.Tests/Attach/AttachExtensionsTests.cs`
- Create: `tests/WpfAttachProbe/run-consumer-proof.ps1`
- Create: `tests/WpfAttachProbe/Assets/fixture.txt`
- Create: `tests/XamlMcp.Wpf.Tests/Live/WpfPackageConsumerFactAttribute.cs`
- Create: `tests/XamlMcp.Wpf.Tests/Live/WpfPackageConsumerTests.cs`
- Create: `tests/AvaloniaAttachProbe/AvaloniaAttachProbe.csproj`
- Create: `tests/AvaloniaAttachProbe/Program.cs`
- Create: `tests/AvaloniaAttachProbe/App.cs`
- Create: `tests/AvaloniaAttachProbe/MainWindow.cs`
- Create: `tests/AvaloniaAttachProbe/Assets/fixture.txt`
- Create: `tests/AvaloniaAttachProbe/run-consumer-proof.ps1`
- Create: `tests/XamlMcp.Tests/Live/AvaloniaPackageConsumerFactAttribute.cs`
- Create: `tests/XamlMcp.Tests/Live/AvaloniaPackageConsumerTests.cs`

**Interfaces:**

- WPF script parameters: `PackageFeed`, `PackageVersion`, `RunDirectory`.
- Avalonia script parameters: `PackageFeed`, `PackageVersion`, `AvaloniaVersion`,
  `RunDirectory`.
- Avalonia runtime handoff: `XAMLMCP_AVALONIA_CONSUMER_DLL`.

- [ ] **Step 1: Write failing conditional-contract tests**

Change WPF's null test to invoke the public method through reflection so Release compilation cannot
erase the call:

```csharp
[Fact]
public void Attach_Should_Reject_A_Null_Application()
{
    var method = typeof(AttachExtensions).GetMethod(
        nameof(AttachExtensions.AttachXamlMcp),
        BindingFlags.Public | BindingFlags.Static,
        [typeof(Application)]);
    var error = Assert.Throws<TargetInvocationException>(
        () => method!.Invoke(null, [null]));
    Assert.IsType<ArgumentNullException>(error.InnerException);
}
```

Add `[Trait("ReleaseContract", "true")]` to the null, conditional-attribute, and repeated-probe
tests. In `WpfAttachProbe/Program.cs`, assert different compile-time outcomes:

```csharp
application.AttachXamlMcp();
#if DEBUG
var first = File.ReadAllText(discoveryPath);
application.AttachXamlMcp();
if (!string.Equals(first, File.ReadAllText(discoveryPath), StringComparison.Ordinal))
{
    result = 2;
}
#else
if (File.Exists(discoveryPath))
{
    result = 3;
}
#endif
```

- [ ] **Step 2: Verify the current Release contract fails**

```powershell
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj -c Release `
  --filter ReleaseContract=true
```

Expected before the probe change: the repeated attach probe returns nonzero because its Release
call site disappears before it tries to read discovery.

- [ ] **Step 3: Add package-reference switches and the Avalonia probe**

Keep WPF's project reference for ordinary solution builds, but allow a package-only proof:

```xml
<XamlMcpUseProjectReference Condition="'$(XamlMcpUseProjectReference)' == ''">true</XamlMcpUseProjectReference>
<XamlMcpPackageVersion Condition="'$(XamlMcpPackageVersion)' == ''">0.1.0-dev</XamlMcpPackageVersion>
<ItemGroup Condition="'$(XamlMcpUseProjectReference)' == 'true'">
  <ProjectReference Include="..\..\src\XamlMcp.Wpf\XamlMcp.Wpf.csproj" />
</ItemGroup>
<ItemGroup Condition="'$(XamlMcpUseProjectReference)' != 'true'">
  <PackageReference Include="XamlMcp.Wpf" Version="$(XamlMcpPackageVersion)" />
</ItemGroup>
```

The Avalonia probe stays outside `XamlMcp.slnx` and contains only package references:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net8.0</TargetFramework>
    <AvaloniaVersion Condition="'$(AvaloniaVersion)' == ''">11.3.18</AvaloniaVersion>
    <XamlMcpPackageVersion Condition="'$(XamlMcpPackageVersion)' == ''">0.1.0-dev</XamlMcpPackageVersion>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Avalonia.Desktop" Version="$(AvaloniaVersion)" />
    <PackageReference Include="Avalonia.Themes.Simple" Version="$(AvaloniaVersion)" />
    <PackageReference Include="XamlMcp.Avalonia" Version="$(XamlMcpPackageVersion)" />
  </ItemGroup>
  <ItemGroup>
    <AvaloniaResource Include="Assets\fixture.txt" />
  </ItemGroup>
</Project>
```

Its entry point must use the non-conditional path:

```csharp
[STAThread]
public static void Main(string[] args)
    => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .AttachXamlMcp()
        .StartWithClassicDesktopLifetime(args);
```

Both probes expose a window titled with the framework line, a `statusLabel` text element, a
`runButton`, and the framework-native packaged resource `fixture.txt`. The Avalonia window content
is:

```csharp
Content = new StackPanel
{
    Children =
    {
        new TextBlock { Name = "statusLabel", Text = "ready" },
        new Button { Name = "runButton", Content = "Run" },
    },
};
```

`App.Initialize()` adds `new Avalonia.Themes.Simple.SimpleTheme()`, and
`OnFrameworkInitializationCompleted()` assigns `new MainWindow()` to the classic desktop
lifetime before calling the base implementation.

WPF creates the equivalent `System.Windows.Controls.StackPanel`, `TextBlock`, and `Button`, and
declares:

```xml
<Resource Include="Assets\fixture.txt" />
```

`AvaloniaPackageConsumerTests` and `WpfPackageConsumerTests` launch the supplied probe, require one
valid discovery credential, attach, inspect `statusLabel`, set/read its text, capture a screenshot,
exercise one supported action and input path, open `fixture.txt`, and verify discovery cleanup.
Their custom fact attributes require the corresponding consumer environment variable rather than
silently treating a missing package build as a pass.

The two scripts create isolated NuGet configs/caches, never pack, build from the supplied local
feed, set their consumer path environment variable, and invoke the focused existing/new live
tests. WPF first builds/runs a Release package-only probe and requires no discovery credential,
then builds `-c Debug -p:XamlMcpUseProjectReference=false` for its functional workflow. Avalonia
builds `-c Release`, sets `XAML_MCP=1`, and varies only `-p:AvaloniaVersion`.

- [ ] **Step 4: Verify both source contracts**

```powershell
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj -c Debug `
  --filter FullyQualifiedName!~WpfPackageConsumerTests
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj -c Release `
  --filter ReleaseContract=true
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj -c Release `
  --filter FullyQualifiedName~AttachExtensionsTests
```

Expected: Debug functional suite, Release contract, and Avalonia attach source-contract tests pass.
Package-consumer tests compile here but are filter-excluded until Task 10 supplies built consumer
paths.

- [ ] **Step 5: Commit**

```powershell
git add tests/WpfAttachProbe tests/XamlMcp.Wpf.Tests tests/AvaloniaAttachProbe tests/XamlMcp.Tests
git commit -m "test(consumers): encode Avalonia and WPF attach contracts"
```

---

### Task 5: Add the typed MCP Server package manifest

**Files:**

- Create: `eng/release/templates/server.json`
- Create: `tests/XamlMcp.Tests/Packaging/ServerPackageMetadataTests.cs`
- Modify: `src/XamlMcp.Server/XamlMcp.Server.csproj`
- Modify: `src/XamlMcp.Server/Program.cs` only if the test proves the reported product version is
  not sourced from package assembly metadata
- Modify: stale package descriptions in `src/XamlMcp.Protocol/XamlMcp.Protocol.csproj` and
  `src/XamlMcp.Server/XamlMcp.Server.csproj`

**Interfaces:**

- Template token: exactly two occurrences of `__VERSION__`.
- Pack properties: `BuildLocalPreview=true`, `McpServerManifestPath=$renderedManifestPath`.
- Package archive path: `.mcp/server.json`.

- [ ] **Step 1: Write failing source-contract tests**

```csharp
[Fact]
public void Server_Project_Should_Require_A_Rendered_Manifest_For_Local_Preview()
{
    var project = XDocument.Load(Path.Combine(
        RepoRoot(), "src", "XamlMcp.Server", "XamlMcp.Server.csproj"));
    Assert.Equal("true", project.Descendants("PackAsTool").Single().Value);
    Assert.Equal("McpServer", project.Descendants("PackageType").Single().Value);
    Assert.Contains(project.Descendants("None"), item =>
        (string?)item.Attribute("PackagePath") == ".mcp/");
    Assert.Contains(project.Descendants("Error"), item =>
        ((string?)item.Attribute("Text"))?.Contains(
            "McpServerManifestPath", StringComparison.Ordinal) == true);
}

[Fact]
public void Server_Manifest_Template_Should_Have_One_Version_Source()
{
    var text = File.ReadAllText(Path.Combine(
        RepoRoot(), "eng", "release", "templates", "server.json"));
    Assert.Equal(2, Regex.Matches(text, "__VERSION__").Count);
    using var parsed = JsonDocument.Parse(text.Replace("__VERSION__", "1.0.0-preview.1"));
    Assert.Equal("io.github.trrahul/xamlmcp",
        parsed.RootElement.GetProperty("name").GetString());
    Assert.Equal("nuget",
        parsed.RootElement.GetProperty("packages")[0].GetProperty("registryType").GetString());
}
```

- [ ] **Step 2: Verify RED**

```powershell
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj -c Release `
  --filter FullyQualifiedName~ServerPackageMetadataTests
```

Expected: FAIL because the template, `PackageType`, manifest item, and validation target are absent.

- [ ] **Step 3: Add the manifest template**

```json
{
  "$schema": "https://static.modelcontextprotocol.io/schemas/2025-12-11/server.schema.json",
  "name": "io.github.trrahul/xamlmcp",
  "title": "XamlMcp",
  "description": "Inspect and drive Avalonia, WPF, WinUI, and .NET MAUI apps through MCP.",
  "version": "__VERSION__",
  "repository": {
    "url": "https://github.com/trrahul/AvaloniaAiInspector",
    "source": "github"
  },
  "packages": [
    {
      "registryType": "nuget",
      "registryBaseUrl": "https://api.nuget.org/v3/index.json",
      "identifier": "XamlMcp.Server",
      "version": "__VERSION__",
      "runtimeHint": "dnx",
      "transport": { "type": "stdio" }
    }
  ]
}
```

- [ ] **Step 4: Add conditional pack wiring and refresh descriptions**

Inside the Server's first property group:

```xml
<PackAsTool>true</PackAsTool>
<PackageType>McpServer</PackageType>
```

Add:

```xml
<ItemGroup Condition="'$(BuildLocalPreview)' == 'true'">
  <None Include="$(McpServerManifestPath)"
        Pack="true"
        PackagePath=".mcp/"
        Link="server.json" />
</ItemGroup>
<Target Name="ValidateLocalPreviewManifest"
        BeforeTargets="Pack"
        Condition="'$(BuildLocalPreview)' == 'true'">
  <Error Condition="'$(McpServerManifestPath)' == '' Or
                    !Exists('$(McpServerManifestPath)')"
         Text="BuildLocalPreview requires an existing McpServerManifestPath." />
</Target>
```

Replace descriptions that still say WinUI/MAUI are planned with descriptions of the shipped
framework-neutral protocol and the current four-framework Server.

- [ ] **Step 5: Verify GREEN and the failure guard**

```powershell
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj -c Release `
  --filter FullyQualifiedName~ServerPackageMetadataTests
dotnet pack src/XamlMcp.Server/XamlMcp.Server.csproj -c Release `
  -p:BuildLocalPreview=true -p:Version=1.0.0-preview.1
```

Expected: tests pass; the pack command fails with
`BuildLocalPreview requires an existing McpServerManifestPath.`

- [ ] **Step 6: Commit**

```powershell
git add eng/release/templates src/XamlMcp.Server src/XamlMcp.Protocol tests/XamlMcp.Tests
git commit -m "feat(server): add typed local preview package manifest"
```

---

### Task 6: Build and test the release-script primitives

**Files:**

- Create: `eng/release/Release.Common.psm1`
- Create: `eng/release/Test-ReleaseScripts.ps1`

**Interfaces:**

- `Read-ReleaseInventory -Path $inventoryPath -> PSCustomObject`
- `New-ReleaseRunContext -RepoRoot $repoRoot -Version $version -> hashtable`
- `New-ReleaseSdkPin -Context $context -Inventory $inventory -> string`
- `Protect-ReleaseText -Text $text -> string`
- `Assert-ReleasePathBelow -Path $path -Root $root`
- `Invoke-ReleaseProcess -Context $context -Name $gateName -FilePath $executable
  -ArgumentList $arguments [-Environment $environment] [-WorkingDirectory $workingDirectory]
  -> object`
- `Register-ReleaseCleanup -Context $context -Name $cleanupName -Action $action`
- `Register-ReleaseOwnership -RunDirectory $runDirectory -Kind Process|AdbForward
  -Identity $identity`
- `Add-ReleaseFailure -Context $context -Exception $exception`
- `Invoke-ReleaseCleanup -Context $context -> object[]`
- `Write-ReleaseEvidence -Context $context -Status accepted|failed`
- `Write-ReleaseChecksums -Context $context -PackagePaths $packagePaths`

- [ ] **Step 1: Write the failing script tests**

The test script imports the module and exercises pure behavior in a disposable directory:

```powershell
$ErrorActionPreference = 'Stop'
$module = Join-Path $PSScriptRoot 'Release.Common.psm1'
Import-Module $module -Force

$scratch = Join-Path ([IO.Path]::GetTempPath()) ("xamlmcp-release-test-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $scratch | Out-Null
try {
    $inventory = Read-ReleaseInventory (Join-Path $PSScriptRoot '..\release-packages.json')
    if ($inventory.packages.Count -ne 8) { throw 'Expected eight packages.' }
    if (Test-Path (Join-Path (Split-Path $PSScriptRoot -Parent) '..\global.json')) {
        throw 'A tracked global.json is forbidden.'
    }
    $context = New-ReleaseRunContext -RepoRoot $scratch -Version '1.0.0-preview.1'
    if (-not $context.RunRoot.StartsWith($scratch, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Run root escaped the supplied root.'
    }
    $log = Protect-ReleaseText "token=secret serial=emulator-5554 port=43123 C:\private\dir"
    foreach ($secret in 'secret','emulator-5554','43123','C:\private\dir') {
        if ($log.Contains($secret, [StringComparison]::Ordinal)) { throw "Redaction leaked $secret" }
    }
    Assert-ReleasePathBelow -Path (Join-Path $context.RunRoot 'logs') -Root $context.RunRoot
    try { Assert-ReleasePathBelow -Path $scratch -Root $context.RunRoot; throw 'Escape accepted.' }
    catch [System.ArgumentException] {}
}
finally {
    Remove-Item -LiteralPath $scratch -Recurse -Force
}
```

- [ ] **Step 2: Verify RED**

```powershell
pwsh -NoProfile -File eng/release/Test-ReleaseScripts.ps1
```

Expected: FAIL because `Release.Common.psm1` does not exist.

- [ ] **Step 3: Implement focused helpers**

`New-ReleaseRunContext` creates
`artifacts/releases/{version}/{yyyyMMdd-HHmmss}-{8-hex-chars}/` with `staging`, `packages`,
`logs`, `consumer-results`, `nuget-packages`, and `sdk` children and returns:

```powershell
@{
    RepoRoot = $resolvedRepo
    Version = $Version
    RunId = $runId
    RunRoot = $runRoot
    Staging = Join-Path $runRoot 'staging'
    Packages = Join-Path $runRoot 'packages'
    Logs = Join-Path $runRoot 'logs'
    ConsumerResults = Join-Path $runRoot 'consumer-results'
    NuGetPackages = Join-Path $runRoot 'nuget-packages'
    SdkRoot = Join-Path $runRoot 'sdk'
    GitCommit = $null
    SdkVersion = $null
    Results = [Collections.Generic.List[object]]::new()
    Cleanup = [Collections.Generic.Stack[object]]::new()
}
```

`New-ReleaseSdkPin` serializes the inventory's three SDK values to
`$context.SdkRoot/global.json`, parses the file back, and returns its path. It refuses an existing
tracked repository-root `global.json`.

`Invoke-ReleaseProcess` must use `System.Diagnostics.ProcessStartInfo.ArgumentList`, capture stdout
and stderr, redact before writing
`$context.Logs/$ordinal-$safeName.log`, record exit code immediately,
append `{ name, status, exitCode, durationMs, logPath }`, and throw after recording nonzero.
Never use `Invoke-Expression`. Child scripts register every long-lived PID and ADB forward in the
run's ownership file before returning control; `Invoke-ReleaseCleanup` removes only those recorded
resources. `Write-ReleaseChecksums` sorts by package filename and refuses any count other than
eight.

- [ ] **Step 4: Verify GREEN**

```powershell
pwsh -NoProfile -File eng/release/Test-ReleaseScripts.ps1
```

Expected: `Release script tests passed.` and exit code 0.

- [ ] **Step 5: Commit**

```powershell
git add eng/release/Release.Common.psm1 eng/release/Test-ReleaseScripts.ps1
git commit -m "build(release): add local run and evidence primitives"
```

---

### Task 7: Add explicit bootstrap and read-only preflight

**Files:**

- Create: `eng/release/Initialize-LocalReleaseEnvironment.ps1`
- Create: `eng/release/Test-ReleasePreflight.ps1`
- Modify: `eng/release/Test-ReleaseScripts.ps1`

**Interfaces:**

- Bootstrap parameters: `SdkBaseline='10.0.301'`, optional `-WhatIf`.
- Preflight parameters: `Context`, `Inventory`, `MinimumAndroidDevice`,
  `FullAndroidDevice`.
- Pure assertions: `Assert-ReleaseSdkVersion -Version $version` and
  `Assert-ReleaseAndroidPair -Minimum $minimumFacts -Full $fullFacts`.
- Produces: exact SDK version, workload versions, git commit, sanitized API/ABI/model facts.

- [ ] **Step 1: Add failing pure preflight tests**

Add tests for:

```powershell
Assert-ReleaseSdkVersion -Version '10.0.301'
Assert-ReleaseSdkVersion -Version '10.0.399'
try { Assert-ReleaseSdkVersion -Version '10.0.400'; throw '10.0.400 accepted.' }
catch [System.InvalidOperationException] {}
try { Assert-ReleaseSdkVersion -Version '11.0.100-preview.4'; throw 'preview accepted.' }
catch [System.InvalidOperationException] {}

$api24 = @{ Serial='legacy'; State='device'; IsEmulator=$true; Api=24 }
$api26 = @{ Serial='full'; State='device'; IsEmulator=$true; Api=35 }
Assert-ReleaseAndroidPair -Minimum $api24 -Full $api26
```

Also assert swapped, physical, identical, offline, API-23 minimum, and API-25 full devices fail.

- [ ] **Step 2: Verify RED**

```powershell
pwsh -NoProfile -File eng/release/Test-ReleaseScripts.ps1
```

Expected: FAIL because the SDK/device assertion functions are missing.

- [ ] **Step 3: Implement the bootstrap**

The script verifies Windows x64, creates a temporary directory, writes:

```json
{
  "sdk": {
    "version": "10.0.301",
    "rollForward": "latestPatch",
    "allowPrerelease": false
  }
}
```

From that directory, resolve `dotnet --version`, reject outside `10.0.3xx`, then run:

```powershell
dotnet workload install android maui-windows --skip-manifest-update
dotnet workload list
```

`-WhatIf` prints these commands and creates no file outside its temporary directory. The bootstrap
deletes its temporary directory in `finally`. It never starts an emulator.

- [ ] **Step 4: Implement preflight**

Preflight must:

1. acquire `artifacts/releases/.local-preview.lock` with `FileMode.CreateNew` and register its
   disposal/deletion for cleanup;
2. require `git status --porcelain=v1 --untracked-files=all` to be empty before the run directory
   is created, then record `git rev-parse HEAD`;
3. require Windows x64 and `[Environment]::UserInteractive`;
4. render the run-local `sdk/global.json`, invoke `dotnet --version` from `Context.SdkRoot`, and
   validate the stable `10.0.3xx` result;
5. require `android` and `maui-windows` in `dotnet workload list`;
6. locate Java and ADB, query only the two explicit serials, and require API 24 emulator for
   `MinimumAndroidDevice` and API 26+ emulator for `FullAndroidDevice`;
7. compare the inventory to every `src/**/*.csproj` with `IsPackable=true`;
8. reject any candidate version other than `1.0.0-preview.1`.

Return sanitized facts without serials or private paths. Never install a workload, select a device,
or start an emulator.

- [ ] **Step 5: Verify tests and safe diagnostic preflight**

```powershell
pwsh -NoProfile -File eng/release/Test-ReleaseScripts.ps1
pwsh -NoProfile -File eng/release/Initialize-LocalReleaseEnvironment.ps1 -WhatIf
```

Expected: tests pass; bootstrap lists commands without changing workloads.

- [ ] **Step 6: Commit**

```powershell
git add eng/release
git commit -m "build(release): add explicit bootstrap and preflight"
```

---

### Task 8: Pack and inspect exactly eight candidate archives

**Files:**

- Create: `eng/release/Invoke-ReleasePack.ps1`
- Create: `eng/release/Test-ReleasePackages.ps1`
- Modify: `eng/release/Test-ReleaseScripts.ps1`

**Interfaces:**

- `Invoke-ReleasePack -Context -Inventory -> string[]`
- `Test-ReleasePackages -Context -Inventory -PackagePaths -> object[]`
- `Test-ReleasePackageArchive -PackagePath $path -Expected $package -Context $context -> object`
- Rendered manifest: `$context.Staging/server.json`.

- [ ] **Step 1: Add failing archive-verifier tests**

Build two small zip fixtures under the script-test scratch directory: one with a wrong ID/version
and one structurally valid synthetic archive. Assert `Test-ReleasePackageArchive` rejects the first
and returns one result with the expected SHA-256 for the second. Add a
`Test-ReleasePackages` test that nine `.nupkg` paths fail before any archive is read.

The synthetic nuspec must include:

```xml
<metadata>
  <id>XamlMcp.Protocol</id>
  <version>1.0.0-preview.1</version>
  <authors>Rahul TR</authors>
  <license type="expression">Apache-2.0</license>
  <readme>README.md</readme>
  <repository type="git"
              url="https://github.com/trrahul/AvaloniaAiInspector"
              commit="0123456789012345678901234567890123456789" />
</metadata>
```

The valid fixture also contains `README.md`,
`lib/net8.0/XamlMcp.Protocol.dll`, and
`lib/net8.0/XamlMcp.Protocol.xml`; their bytes may be fixed test data because this step tests
archive shape, not assembly validity.

- [ ] **Step 2: Verify RED**

```powershell
pwsh -NoProfile -File eng/release/Test-ReleaseScripts.ps1
```

Expected: FAIL because pack/archive functions are absent.

- [ ] **Step 3: Implement manifest rendering and pack**

Read the template as text, require exactly two `__VERSION__` tokens, replace both with
`Context.Version`, parse the result as JSON, and write it to `Context.Staging/server.json`.
For every inventory entry, set `$projectPath` to its absolute project path and invoke:

```text
dotnet pack $projectPath -c Release --no-restore
  -o $context.Packages
  -p:Version=1.0.0-preview.1
  -p:RepositoryCommit=$context.GitCommit
  -p:ContinuousIntegrationBuild=true
  -p:BuildLocalPreview=true
  -p:McpServerManifestPath=$renderedManifestPath
```

Run from `Context.SdkRoot` so the ephemeral SDK pin applies. Capture one log/result per package.
After each pack, require exactly one new
`$packageId.1.0.0-preview.1.nupkg` and no `.snupkg`.

- [ ] **Step 4: Implement direct archive validation**

Use `System.IO.Compression.ZipFile` and `XDocument`; do not shell out to unzip. Validate:

- exactly eight inventory-matching filenames and nuspec IDs/versions;
- package license/readme/description/repository URL/exact commit;
- every internal `XamlMcp.*` dependency is exactly `1.0.0-preview.1`;
- inventory-declared `lib/$tfm/$packageId.dll` and `$packageId.xml` entries for the seven library
  packages; Server output and XML documentation under `tools/net10.0/any/`;
- MAUI neutral/Windows/Android libs plus `buildTransitive/XamlMcp.Maui.targets`;
- Server nuspec has both `DotnetTool` and `McpServer`, `.mcp/server.json` has both versions equal to
  the candidate, and these Driver files exist under `tools/net10.0/any/driver/`:
  `XamlMcp.Driver.dll`, `FlaUI.Core.dll`, `FlaUI.UIA3.dll`,
  `Interop.UIAutomationClient.dll`, `System.Management.dll`;
- no pack result log contains a warning.

- [ ] **Step 5: Verify script tests**

```powershell
pwsh -NoProfile -File eng/release/Test-ReleaseScripts.ps1
```

Expected: all pure archive tests pass.

- [ ] **Step 6: Commit**

```powershell
git add eng/release
git commit -m "build(release): pack and validate local preview archives"
```

---

### Task 9: Encode the mandatory build and automated-test matrix

**Files:**

- Create: `eng/release/Invoke-ReleaseTests.ps1`
- Modify: `eng/release/Release.Common.psm1`
- Modify: `eng/release/Test-ReleaseScripts.ps1`
- Modify: `tests/XamlMcp.Maui.Tests/Live/AndroidLiveFactAttribute.cs`
- Create: `tests/XamlMcp.Maui.Tests/Live/AndroidScreenshotExpectation.cs`
- Modify: Android live test files that currently require screenshots:
  `LiveMauiAndroidCapabilityTests.cs`, `LiveMauiAndroidMcpTests.cs`, and
  `LiveMauiAndroidPackageConsumerTests.cs`

**Interfaces:**

- `Invoke-ReleaseTestMatrix -Context -MinimumAndroidDevice -FullAndroidDevice`.
- Android environment:
  `XAMLMCP_ANDROID_DEVICE`, `XAMLMCP_ANDROID_LIVE=1`,
  `XAMLMCP_ANDROID_EXPECT_SCREENSHOT=0|1`.
- TRX gate: mandatory invocation must report `failed=0` and `notExecuted=0`.

- [ ] **Step 1: Write failing API-24 live-expectation tests**

Add pure parsing tests:

```csharp
[Theory]
[InlineData("0", false)]
[InlineData("1", true)]
public void Screenshot_Expectation_Should_Be_Explicit(string value, bool expected)
{
    Assert.Equal(expected, AndroidScreenshotExpectation.Parse(value));
}

[Theory]
[InlineData(null)]
[InlineData("")]
[InlineData("true")]
public void Screenshot_Expectation_Should_Reject_Ambiguity(string? value)
{
    Assert.Throws<InvalidOperationException>(
        () => AndroidScreenshotExpectation.Parse(value));
}
```

Change `AndroidLivePrerequisites` from API 26 to API 24. In all mandatory Android live tests,
branch assertions, not test execution:

```csharp
var screenshotExpected = AndroidScreenshotExpectation.Current;
Assert.Equal(
    screenshotExpected,
    capabilities.GetProperty("tools").GetProperty("screenshot").GetBoolean());

if (screenshotExpected)
{
    AssertPng(await fixture.CallResultAsync("screenshot", new ScreenshotRequest()));
}
else
{
    var error = await fixture.CallErrorAsync("screenshot", new ScreenshotRequest());
    Assert.Contains("unsupported-capability", error.ToString(), StringComparison.Ordinal);
}
```

For MCP tool results, assert `IsError == true` and text contains `unsupported-capability` in the
API-24 branch. Do not skip the screenshot assertion.

- [ ] **Step 2: Verify RED then implement the helper**

```powershell
dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj -c Release -f net10.0 `
  --filter FullyQualifiedName~AndroidScreenshotExpectation
```

Expected before implementation: compile failure. Implement:

```csharp
internal static class AndroidScreenshotExpectation
{
    public static bool Current => Parse(
        Environment.GetEnvironmentVariable("XAMLMCP_ANDROID_EXPECT_SCREENSHOT"));

    public static bool Parse(string? value) => value switch
    {
        "0" => false,
        "1" => true,
        _ => throw new InvalidOperationException(
            "XAMLMCP_ANDROID_EXPECT_SCREENSHOT must be exactly 0 or 1."),
    };
}
```

- [ ] **Step 3: Implement the test matrix**

Use `dotnet test --logger "trx;LogFileName=$gateName.trx" --results-directory
$context.ConsumerResults/trx` for every test invocation and parse the TRX counters before
continuing. Execute these gates in order from the run-local SDK directory:

```text
dotnet build XamlMcp.slnx -c Release -p:Version=1.0.0-preview.1
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj -c Release -p:AvaloniaTestVersion=11.3.18 --filter FullyQualifiedName!~AvaloniaPackageConsumerTests
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj -c Release -p:AvaloniaTestVersion=12.1.0 --filter FullyQualifiedName!~AvaloniaPackageConsumerTests
dotnet test tests/XamlMcp.Driver.Tests/XamlMcp.Driver.Tests.csproj -c Release
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj -c Debug --filter FullyQualifiedName!~WpfPackageConsumerTests
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj -c Release --filter ReleaseContract=true
dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj -c Release --filter FullyQualifiedName!~WinUiPackageConsumerLiveTests
dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj -c Release -f net10.0 --filter FullyQualifiedName!~.Live.
dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj -c Release -f net10.0-windows10.0.26100.0 --filter FullyQualifiedName!~LiveMauiWindowsPackageConsumerTests
```

Set `XAMLMCP_DESKTOP_TESTS=1` for shared, WPF, and WinUI interactive invocations and
`XAMLMCP_MAUI_DESKTOP_TESTS=1` for MAUI Windows. The Android source runs invoke the three named
transport/capability/MCP classes; the package-consumer class runs in Task 10, and
`LiveMauiAndroidPhysicalTests` remains optional/out-of-scope.

WinUI tests backed by the Debug-only public sample, including `WinUiDriverLiveTests`, report an
explicit skip in this Release lane. The fresh WinUI Release consumer provides the packaged runtime
proof.

Use a per-run short junction below the OS temporary directory for `NUGET_PACKAGES` and fresh
consumer paths. The junction targets the current run directory, keeping every cache run-private
while avoiding the legacy WinUI XAML compiler's `MAX_PATH` limit. Verify the target before use and
remove generated restore metadata that references the alias plus generated assembly-reference
caches before removing only the junction during cleanup.

The package-consumer classes are filter-excluded here because Task 10 invokes them after the
candidate packages exist. They remain mandatory gates there; they are not recorded as skips.

Repeat this exact cleanup test 20 times as 20 independently recorded gates:

```text
FullyQualifiedName=XamlMcp.WinUI.Tests.Attach.WinUiXamlMcpSessionTests.DisposeAsync_Should_Remove_Discovery_Before_Dispatcher_Cleanup_Completes
```

A failed iteration stops the matrix; never retry the failed iteration as a pass.

- [ ] **Step 4: Add Android API-24 and API-26+ live gates**

For the API-24 serial set `XAMLMCP_ANDROID_EXPECT_SCREENSHOT=0`; for API-26+ set it to `1`. Run the
same filtered live classes against both serials:

```text
LiveMauiAndroidTransportTests
LiveMauiAndroidCapabilityTests
LiveMauiAndroidMcpTests
```

The TRX parser rejects any skipped/not-executed result. The physical-device class is not invoked
and is recorded once in `result.json` as optional/out-of-scope, not as a mandatory skip.

- [ ] **Step 5: Verify deterministic portions**

```powershell
pwsh -NoProfile -File eng/release/Test-ReleaseScripts.ps1
dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj -c Release -f net10.0 `
  --filter FullyQualifiedName~AndroidScreenshotExpectation
```

Expected: all pure tests pass. Live invocations remain for the full candidate run.

- [ ] **Step 6: Commit**

```powershell
git add eng/release tests/XamlMcp.Maui.Tests
git commit -m "test(release): encode mandatory local platform matrix"
```

---

### Task 10: Parameterize and orchestrate all seven fresh consumers

**Files:**

- Create: `eng/release/Invoke-ReleaseConsumers.ps1`
- Create: `tests/PackageConsumerSupport/PackagedServerMcp.cs`
- Modify: `tests/WinUiAttachProbe/run-consumer-proof.ps1`
- Modify: `tests/MauiWindowsAttachProbe/run-consumer-proof.ps1`
- Modify: `tests/MauiAndroidAttachProbe/run-consumer-proof.ps1`
- Modify: `tests/XamlMcp.Tests/XamlMcp.Tests.csproj`
- Modify: `tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj`
- Modify: `tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj`
- Modify: `tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj`
- Modify: `tests/XamlMcp.Tests/Live/AvaloniaPackageConsumerTests.cs`
- Modify: `tests/XamlMcp.Wpf.Tests/Live/WpfPackageConsumerTests.cs`
- Modify: `tests/XamlMcp.WinUI.Tests/Live/WinUiPackageConsumerLiveTests.cs`
- Modify: `tests/XamlMcp.Maui.Tests/Live/LiveMauiWindowsPackageConsumerTests.cs`
- Modify: `tests/XamlMcp.Maui.Tests/Live/LiveMauiAndroidPackageConsumerTests.cs`
- Use the Avalonia/WPF scripts created in Task 4

**Interfaces:**

- `Invoke-ReleaseConsumers -Context -MinimumAndroidDevice -FullAndroidDevice`.
- Every child script returns exit code 0 only after restore, build, runtime workflow, and cleanup.
- Android script adds `DeviceSerial`, `ExpectedApiLevel`, and `ExpectScreenshot`.
- Every row supplies `XAMLMCP_PACKAGE_FEED`, `XAMLMCP_PACKAGE_VERSION`, and
  `XAMLMCP_PACKAGE_NUGET_CONFIG`; its live test attaches through `PackagedServerMcp`.

- [ ] **Step 1: Add script contract tests**

In `Test-ReleaseScripts.ps1`, parse each proof script's AST with
`[System.Management.Automation.Language.Parser]::ParseFile` and assert:

- no parse errors;
- mandatory parameters `PackageFeed`, `PackageVersion`, `RunDirectory`;
- no `dotnet pack`, `0.1.0-dev`, `artifacts\m17`, or `artifacts\m19` token;
- Android additionally has `DeviceSerial`, `ExpectedApiLevel`, and `ExpectScreenshot`.

- [ ] **Step 2: Verify RED**

```powershell
pwsh -NoProfile -File eng/release/Test-ReleaseScripts.ps1
```

Expected: existing scripts fail the parameter and hard-coded-token assertions.

- [ ] **Step 3: Normalize desktop proof scripts**

Each script must:

1. resolve and validate its supplied paths;
2. create a consumer-specific child below `RunDirectory`;
3. import `eng/release/Release.Common.psm1` and register every launched app PID or created ADB
   forward through `Register-ReleaseOwnership`;
4. create `NuGet.Config` with the local feed first and nuget.org only for third-party packages;
5. set `NUGET_PACKAGES` to a consumer-specific directory below `Context.NuGetPackages`;
6. restore the committed probe with `-p:XamlMcpPackageVersion=1.0.0-preview.1`;
7. inspect every restored `xamlmcp.*/1.0.0-preview.1/.nupkg.metadata` and require its normalized
   `source` path to equal `PackageFeed`;
8. build or locally `dotnet publish` the consumer and launch it;
9. invoke its focused package-consumer live test, which must attach through the packaged Server,
   inspect a tree, mutate/read observable state, prove its screenshot contract, exercise supported
   input and action paths, and open the packaged `fixture.txt`;
10. verify discovery-file removal and terminate only its own process in `finally`.

The two Avalonia calls are Release and pass `11.3.18` then `12.1.0`. WPF is Debug against the
Release local feed. WinUI is self-contained unpackaged x64 at 19041. MAUI Windows uses the current
19041 consumer.

- [ ] **Step 4: Add one shared packaged-Server MCP transport**

Define the helper in namespace `XamlMcp.PackageConsumerSupport` and link it into the four test
projects with:

```xml
<Compile Include="..\PackageConsumerSupport\PackagedServerMcp.cs"
         Link="Live\PackagedServerMcp.cs" />
```

The helper reads the three mandatory environment variables, creates a
`StdioClientTransport` after normalizing `serverArguments ??= []`:

```csharp
Name = "xamlmcp-package-consumer",
Command = "dnx",
Arguments =
[
    $"XamlMcp.Server@{version}",
    "--configfile", config,
    ..serverArguments,
],
EnvironmentVariables = new Dictionary<string, string?>
{
    ["XAML_MCP_DIR"] = discoveryDirectory,
},
```

It exposes:

```csharp
public static Task<PackagedServerMcp> CreateAsync(
    string? discoveryDirectory,
    IReadOnlyList<string>? serverArguments = null);
public Task<CallToolResult> CallAsync(string tool, IReadOnlyDictionary<string, object?>? arguments = null);
public Task<string> CallTextAsync(string tool, IReadOnlyDictionary<string, object?>? arguments = null);
public ValueTask DisposeAsync();
```

Each test calls `list-apps`, selects its own process/package, and attaches by opaque instance ID.
The Android row passes
`["--android-package", packageId, "--android-device", serial]` as `serverArguments`; desktop rows
pass a private discovery directory and no extra arguments. Every package-consumer test performs
tree inspection and one mutation through this helper in addition to its direct
protocol/capability assertions. This makes
"attach through the packaged Server" true for all seven rows, not only for the standalone smoke
in Task 11.

- [ ] **Step 5: Normalize the Android proof**

Remove its pack step and API-25 rejection check; Task 3's build-transitive test owns the below-floor
failure. Give it:

```powershell
[Parameter(Mandatory)][string]$DeviceSerial,
[Parameter(Mandatory)][ValidateRange(24,99)][int]$ExpectedApiLevel,
[Parameter(Mandatory)][bool]$ExpectScreenshot
```

Query the selected serial, require an emulator, require API exactly 24 for the minimum lane and
API at least 26 for the full lane, install the same API-24-minimum APK, set:

```powershell
$env:XAMLMCP_ANDROID_LIVE = '1'
$env:XAMLMCP_ANDROID_DEVICE = $DeviceSerial
$env:XAMLMCP_ANDROID_EXPECT_SCREENSHOT = $(if ($ExpectScreenshot) { '1' } else { '0' })
$env:XAMLMCP_MAUI_ANDROID_CONSUMER_PACKAGE = 'dev.xamlmcp.mauiandroidattachprobe'
```

Run `LiveMauiAndroidPackageConsumerTests`. In `finally`, force-stop and clear only that package,
remove only forwards owned by the fixture/run, restore all prior environment values, and verify no
credential remains.

- [ ] **Step 6: Implement the seven-row orchestrator**

Invoke and record, in order:

```text
avalonia-11.3.18
avalonia-12.1.0
wpf-debug-release-package
winui-19041
maui-windows
maui-android-api24
maui-android-api26plus
```

Afterward, require exactly seven passing consumer results and verify each consumer project file
contains no `ProjectReference` to `src/XamlMcp.*`.

- [ ] **Step 7: Verify script tests**

```powershell
pwsh -NoProfile -File eng/release/Test-ReleaseScripts.ps1
```

Expected: all proof scripts parse, expose the required parameters, and contain no packing or stale
candidate literals.

- [ ] **Step 8: Commit**

```powershell
git add eng/release tests/AvaloniaAttachProbe tests/WpfAttachProbe tests/WinUiAttachProbe `
  tests/MauiWindowsAttachProbe tests/MauiAndroidAttachProbe tests/PackageConsumerSupport `
  tests/XamlMcp.Tests tests/XamlMcp.Wpf.Tests tests/XamlMcp.WinUI.Tests tests/XamlMcp.Maui.Tests
git commit -m "test(consumers): orchestrate seven isolated package proofs"
```

---

### Task 11: Prove the Server package through `dnx` and a real MCP client

**Files:**

- Create: `tests/PackageServerSmoke/PackageServerSmoke.csproj`
- Create: `tests/PackageServerSmoke/Program.cs`
- Create: `eng/release/Invoke-PackagedServerSmoke.ps1`
- Modify: `eng/release/Test-ReleaseScripts.ps1`

**Interfaces:**

- Smoke arguments: `--consumer $consumerPath --feed $packageFeed --version
  1.0.0-preview.1 --work $workDirectory`.
- Server launch:
  `dnx XamlMcp.Server@1.0.0-preview.1 --configfile $nugetConfig`, where that config lists the
  current run's package feed first and nuget.org only for third-party dependencies.

- [ ] **Step 1: Add a failing source-independence test**

Add to the inventory tests:

```csharp
[Fact]
public void Packaged_Server_Smoke_Should_Not_Reference_XamlMcp_Projects()
{
    var project = XDocument.Load(Path.Combine(
        RepoRoot(), "tests", "PackageServerSmoke", "PackageServerSmoke.csproj"));
    Assert.Empty(project.Descendants("ProjectReference"));
    Assert.Contains(project.Descendants("PackageReference"), item =>
        (string?)item.Attribute("Include") == "ModelContextProtocol");
}
```

- [ ] **Step 2: Verify RED**

Run the focused test; expect failure because the project is absent.

- [ ] **Step 3: Add the real MCP client**

The project targets `net10.0`, is not packable, and references only
`ModelContextProtocol` 1.4.1. `Program.cs`:

1. creates a private discovery directory;
2. launches the supplied Avalonia 11 package consumer with `XAML_MCP=1` and `XAML_MCP_DIR`;
3. waits for one valid discovery document;
4. creates `StdioClientTransport` whose command is `dnx` and whose arguments select the exact local
   Server package/feed/config;
5. calls `list-apps`, attaches by the returned opaque instance ID, calls `tree`, mutates the probe
   status text with `set-prop`, and reads it back with `props`;
6. disposes the MCP client and consumer;
7. asserts the consumer discovery credential is removed.

Return nonzero for any missing result or cleanup failure. Print only step names; do not print the
token, serial, path, or forwarded port.

- [ ] **Step 4: Add the wrapper**

`Invoke-PackagedServerSmoke.ps1` accepts `Context` and the Avalonia-11 consumer output recorded by
Task 10, runs the smoke project with a run-private NuGet cache/config, verifies the restored
`xamlmcp.server/1.0.0-preview.1/.nupkg.metadata` source is the current local feed, and records one
`packaged-server-mcp` result through `Invoke-ReleaseProcess`.

- [ ] **Step 5: Verify build and source independence**

```powershell
dotnet build tests/PackageServerSmoke/PackageServerSmoke.csproj -c Release
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj -c Release `
  --filter FullyQualifiedName~Packaged_Server_Smoke
pwsh -NoProfile -File eng/release/Test-ReleaseScripts.ps1
```

Expected: build and tests pass; runtime execution remains for the packed candidate.

- [ ] **Step 6: Commit**

```powershell
git add tests/PackageServerSmoke tests/XamlMcp.Tests eng/release
git commit -m "test(server): add dnx package MCP smoke"
```

---

### Task 12: Assemble the one-shot candidate transaction and evidence

**Files:**

- Create: `eng/release/Invoke-LocalPreview.ps1`
- Modify: `eng/release/Release.Common.psm1`
- Modify: `eng/release/Test-ReleaseScripts.ps1`

**Interfaces:**

- Command:

```powershell
pwsh -NoProfile -File eng/release/Invoke-LocalPreview.ps1 `
  -Version 1.0.0-preview.1 `
  -MinimumAndroidDevice $Api24EmulatorSerial `
  -FullAndroidDevice $Api26PlusEmulatorSerial
```

- Produces:
  `artifacts/releases/1.0.0-preview.1/{run-id}/{staging,packages,logs,consumer-results,
  result.json,summary.md,checksums.sha256}`.

- [ ] **Step 1: Add failing orchestration-shape tests**

Parse the top-level script AST and assert it:

- requires all three parameters and validates the exact version;
- calls preflight, test matrix, pack, archive validation, consumers, and packaged-server smoke once
  each in that order;
- has one `try/catch/finally`;
- writes checksums only on the accepted path;
- never contains `git push`, `git tag`, `nuget push`, `dotnet nuget push`, `mcp-publisher`,
  `.github`, `Invoke-Expression`, or workload installation.

- [ ] **Step 2: Verify RED**

```powershell
pwsh -NoProfile -File eng/release/Test-ReleaseScripts.ps1
```

Expected: FAIL because `Invoke-LocalPreview.ps1` is absent.

- [ ] **Step 3: Implement the transaction**

The script flow is:

```powershell
$context = New-ReleaseRunContext -RepoRoot $repoRoot -Version $Version
$status = 'failed'
try {
    $inventory = Read-ReleaseInventory (Join-Path $repoRoot 'eng\release-packages.json')
    Test-ReleasePreflight -Context $context -Inventory $inventory `
        -MinimumAndroidDevice $MinimumAndroidDevice -FullAndroidDevice $FullAndroidDevice
    Invoke-ReleaseTestMatrix -Context $context `
        -MinimumAndroidDevice $MinimumAndroidDevice -FullAndroidDevice $FullAndroidDevice
    $packages = Invoke-ReleasePack -Context $context -Inventory $inventory
    Test-ReleasePackages -Context $context -Inventory $inventory -PackagePaths $packages
    $consumers = Invoke-ReleaseConsumers -Context $context `
        -MinimumAndroidDevice $MinimumAndroidDevice -FullAndroidDevice $FullAndroidDevice
    Invoke-PackagedServerSmoke -Context $context -Consumer $consumers.Avalonia11
    $status = 'accepted'
}
catch {
    Add-ReleaseFailure -Context $context -Exception $_.Exception
    throw
}
finally {
    Invoke-ReleaseCleanup -Context $context
    Write-ReleaseEvidence -Context $context -Status $status
    if ($status -eq 'accepted' -and $context.CleanupFailed -ne $true) {
        Write-ReleaseChecksums -Context $context -PackagePaths $packages
    }
}
```

If cleanup fails, change status to `failed` before writing evidence and do not write checksums.
`result.json` contains version, commit, clean-tree result, resolved SDK/workloads, sanitized OS and
emulator facts, every gate result, eight package hashes/sizes, cleanup results, and final status.
`summary.md` contains the same decision without secrets or absolute private paths.

- [ ] **Step 4: Verify script tests and diagnostic failure evidence**

```powershell
pwsh -NoProfile -File eng/release/Test-ReleaseScripts.ps1
pwsh -NoProfile -File eng/release/Invoke-LocalPreview.ps1 `
  -Version 1.0.0-preview.1 -MinimumAndroidDevice invalid-api24 `
  -FullAndroidDevice invalid-api26
```

Expected: self-tests pass. The diagnostic run fails preflight, writes `failed` result/summary,
writes no checksums, and removes its lock.

- [ ] **Step 5: Commit**

```powershell
git add eng/release
git commit -m "build(release): assemble one-shot local preview gate"
```

---

### Task 13: Document, execute, and close the local preview gate

**Files:**

- Create: `docs/local-preview-release.md`
- Modify: `README.md`
- Modify: `docs/framework-feature-matrix.md`
- Modify: `docs/roadmap.md`
- Modify: `docs/plans/M18-packaging-release.md` checkboxes and evidence notes as execution proceeds

**Interfaces:**

- Maintainer bootstrap command and one full-run command.
- Final evidence link points to one gitignored local run; no package URL or public-release claim.

- [ ] **Step 1: Write the maintainer guide**

Document:

- Windows x64 interactive host;
- stable .NET 10.0.3xx, PowerShell 7, Java, Android SDK/ADB;
- separately run
  `pwsh -NoProfile -File eng/release/Initialize-LocalReleaseEnvironment.ps1`;
- start and explicitly identify one API-24 emulator and one API-26+ emulator;
- run the Task 12 command;
- accepted artifact layout and meaning of `result.json`, `summary.md`, and
  `checksums.sha256`;
- failed-run recovery: inspect the named log, fix the cause, start a new full run; never resume or
  merge evidence;
- no publishing, tagging, pushing, CI, or unattended execution.

- [ ] **Step 2: Align public compatibility wording without claiming availability**

README and feature matrix must state:

```text
Avalonia 11.3.18 and 12.x
WPF on modern .NET
WinUI package compile target 19041; Windows 10 1809 runtime floor
.NET MAUI 10.0.80 on Windows and Android API 24+; Android screenshots require API 26+
```

Keep install examples labeled development/prerelease and do not claim
`1.0.0-preview.1` is on NuGet or the MCP Registry.

- [ ] **Step 3: Run deterministic repository verification**

```powershell
pwsh -NoProfile -File eng/release/Test-ReleaseScripts.ps1
dotnet build XamlMcp.slnx -c Release
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj -c Release `
  -p:AvaloniaTestVersion=11.3.18 --filter FullyQualifiedName!~AvaloniaPackageConsumerTests
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj -c Release `
  -p:AvaloniaTestVersion=12.1.0 --filter FullyQualifiedName!~AvaloniaPackageConsumerTests
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj -c Debug `
  --filter FullyQualifiedName!~WpfPackageConsumerTests
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj -c Release --filter ReleaseContract=true
```

Expected: all commands pass; Release build has 0 warnings and 0 errors.

- [ ] **Step 4: Commit implementation and docs before candidate execution**

```powershell
git add README.md docs/local-preview-release.md docs/framework-feature-matrix.md `
  docs/roadmap.md docs/plans/M18-packaging-release.md
git commit -m "docs(m18): document the local preview gate"
git status --short
```

Expected: clean tracked and untracked working tree.

- [ ] **Step 5: Bootstrap workloads explicitly**

```powershell
pwsh -NoProfile -File eng/release/Initialize-LocalReleaseEnvironment.ps1
```

Expected: stable 10.0.3xx SDK selected; `android` and `maui-windows` listed. This is the only
machine-mutating release command.

- [ ] **Step 6: Run the complete candidate once**

```powershell
adb devices -l
$Api24EmulatorSerial = Read-Host 'Enter the online API-24 emulator serial'
$Api26PlusEmulatorSerial = Read-Host 'Enter the online API-26-or-later emulator serial'
pwsh -NoProfile -File eng/release/Invoke-LocalPreview.ps1 `
  -Version 1.0.0-preview.1 `
  -MinimumAndroidDevice $Api24EmulatorSerial `
  -FullAndroidDevice $Api26PlusEmulatorSerial
```

Expected: one run ends `accepted`; exactly eight packages and seven consumer results exist;
mandatory tests have no failures or unexplained skips; cleanup succeeds; checksums list exactly
eight packages.

- [ ] **Step 7: Audit the accepted evidence**

```powershell
$run = Get-ChildItem artifacts/releases/1.0.0-preview.1 -Directory |
  Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
$result = Get-Content (Join-Path $run.FullName 'result.json') -Raw | ConvertFrom-Json
if ($result.status -ne 'accepted') { throw 'Candidate was not accepted.' }
if (@($result.packages).Count -ne 8) { throw 'Expected eight packages.' }
if (@($result.consumers).Count -ne 7) { throw 'Expected seven consumers.' }
Get-Content (Join-Path $run.FullName 'checksums.sha256')
git status --short
```

Expected: eight checksum lines; working tree remains clean; no credential token, private path,
port, or emulator serial appears in `logs`, `summary.md`, or `result.json`.

- [ ] **Step 8: Record local gate status without committing generated evidence**

Update the M18 roadmap cell to
`local preview candidate accepted — 1.0.0-preview.1; unpublished`
and add the run ID, commit, and pass summary to this plan. Do not add anything below `artifacts/`.

```powershell
git add docs/roadmap.md docs/plans/M18-packaging-release.md
git commit -m "docs(m18): record accepted local preview candidate"
```

M18 stops here. A public release, tag, push, CI workflow, NuGet upload, or MCP Registry publication
requires separate authorization and a new plan.
