using NtfyDesktop.Features.Settings;

namespace NtfyDesktop.Tests.Settings;

public class StartupManagerTests
{
    private static readonly Func<string, bool> Exists = _ => true;
    private static readonly Func<string, bool> Missing = _ => false;

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void NoValue_DoesNothing(string? value) =>
        Assert.Equal(StartupManager.StartupEntryAction.None, StartupManager.Decide(value, false, Exists));

    [Fact]
    public void InstalledCopy_RepointsEvenWhenTheFlagIsPresent() =>
        Assert.Equal(
            StartupManager.StartupEntryAction.Repoint,
            StartupManager.Decide("\"C:\\old\\NtfyDesktop.exe\" --minimized", installedCopy: true, Exists));

    [Fact]
    public void MissingTarget_Repoints() =>
        Assert.Equal(
            StartupManager.StartupEntryAction.Repoint,
            StartupManager.Decide("\"C:\\gone\\NtfyDesktop.exe\" --minimized", installedCopy: false, Missing));

    [Fact]
    public void DevRun_BareValue_OnlyAppendsTheFlag() =>
        Assert.Equal(
            StartupManager.StartupEntryAction.AppendFlag,
            StartupManager.Decide("\"D:\\src\\bin\\NtfyDesktop.exe\"", installedCopy: false, Exists));

    [Fact]
    public void DevRun_FlagPresent_DoesNothing() =>
        Assert.Equal(
            StartupManager.StartupEntryAction.None,
            StartupManager.Decide("\"D:\\src\\bin\\NtfyDesktop.exe\" --minimized", installedCopy: false, Exists));

    [Fact]
    public void UnquotedValue_IsParsedUpToTheSpace() =>
        Assert.Equal(
            StartupManager.StartupEntryAction.AppendFlag,
            StartupManager.Decide("D:\\src\\bin\\NtfyDesktop.exe", installedCopy: false, Exists));
}
