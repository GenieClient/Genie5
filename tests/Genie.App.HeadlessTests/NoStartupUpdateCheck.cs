using System.Runtime.CompilerServices;
using Genie.App.ViewModels;

namespace Genie.App.HeadlessTests;

/// <summary>
/// Every window a test builds would otherwise check GitHub for updates as it
/// opens: network traffic, a GitHub cache written into the test's data folder,
/// and a result that depends on GitHub's rate limit. Turned off for the whole
/// test run before any test starts.
/// </summary>
internal static class NoStartupUpdateCheck
{
    [ModuleInitializer]
    internal static void TurnOff() => MainWindowViewModel.StartupUpdateCheckEnabled = false;
}
