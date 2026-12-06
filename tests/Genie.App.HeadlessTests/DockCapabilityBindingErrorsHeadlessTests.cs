using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Logging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Genie.App.ViewModels;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// Public #394: every window the dock created logged a batch of binding errors
/// (<c>DockCapabilityOverrides.CanDrag</c>, <c>Owner.DockCapabilityPolicy.CanDrag</c>,
/// CanDrop, CanClose …: "Value is null"). Genie's dockables carry no capability
/// overrides and its docks no policy, which is the normal state: null there
/// means "nothing overridden". The window skins now say so, and nothing is
/// logged. On Linux those lines went to the system journal.
/// </summary>
public class DockCapabilityBindingErrorsHeadlessTests : IDisposable
{
    private sealed class CapturingSink : ILogSink
    {
        public readonly List<string> Lines = new();
        public bool IsEnabled(LogEventLevel level, string area) => level >= LogEventLevel.Warning;
        public void Log(LogEventLevel level, string area, object? source, string messageTemplate) =>
            Lines.Add($"[{area}]{messageTemplate} ({source})");
        public void Log(LogEventLevel level, string area, object? source, string messageTemplate,
                        params object?[] propertyValues) =>
            Lines.Add($"[{area}]{messageTemplate} :: {string.Join(" | ", propertyValues)} ({source})");
    }

    private readonly string _dir = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), "genie_dockcap_" + Guid.NewGuid().ToString("N"))).FullName;
    private readonly ILogSink? _previous = Logger.Sink;
    private readonly CapturingSink _sink = new();
    private readonly MainWindowViewModel _vm;
    private readonly Window _main;

    public DockCapabilityBindingErrorsHeadlessTests()
    {
        Logger.Sink = _sink;
        _vm = new MainWindowViewModel(startup: null, dataDirectoryOverride: _dir);
        var dock = new DockControl { Layout = _vm.DockLayout, Factory = _vm.DockFactory, InitializeLayout = false };
        ((INotifyPropertyChanged)_vm).PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.DockLayout)) dock.Layout = _vm.DockLayout;
        };
        _main = new Window { Width = 1200, Height = 800, Content = dock };
        _main.Show();
        Pump();
    }

    public void Dispose()
    {
        _main.Close();
        Logger.Sink = _previous;
        try { Directory.Delete(_dir, true); } catch { }
    }

    private void Pump()
    {
        for (int i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); _main.UpdateLayout(); }
    }

    private string[] CapabilityErrors() =>
        _sink.Lines.Where(l => l.Contains("DockCapability", StringComparison.Ordinal)).Distinct().ToArray();

    private static void AssertNone(string[] errors) =>
        Assert.True(errors.Length == 0,
            errors.Length + " capability binding error(s):\n" + string.Join("\n", errors));

    [AvaloniaFact]
    public void Docked_windows_log_no_capability_binding_errors()
    {
        Assert.NotEmpty(_main.GetVisualDescendants().OfType<DocumentControl>());

        AssertNone(CapabilityErrors());
    }

    [AvaloniaFact]
    public void Windowed_mode_windows_log_no_capability_binding_errors()
    {
        if (!_vm.Display.WindowedMode) _vm.ToggleWindowedModeCommand.Execute().Subscribe();
        Pump();
        Assert.True(_vm.Display.WindowedMode);
        Assert.NotEmpty(_main.GetVisualDescendants().OfType<MdiDocumentWindow>());

        AssertNone(CapabilityErrors());
    }
}
