using System;
using System.Collections.Generic;
using System.IO;
using System.Reactive.Subjects;
using System.Threading;
using Genie.Core.Capture;
using Genie.Core.Events;
using Genie.Core.Scripting;
using Genie.Core.Scripting.Js;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// The Core half of the resource-leak pass (public #588): a capture that cannot
/// open its files, and what a <c>.js</c> run leaves behind.
/// </summary>
public class ResourceLeaks588Tests
{
    private static string NewDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "gc_588_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    // ── 1. a capture into a folder that cannot take its files ────────────────

    [Fact]
    public void A_capture_that_cannot_open_both_files_throws_and_is_not_left_active()
    {
        var dir = NewDir();
        try
        {
            var started = new DateTime(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);
            var stem    = Path.Combine(dir, $"capture_Tester_{started.ToLocalTime():yyyyMMdd_HHmmss}");
            // A directory sits where the second file goes, so the first opens
            // and the second cannot: the half-open case.
            Directory.CreateDirectory(stem + "_streams.txt");

            using var raw    = new Subject<string>();
            using var events = new Subject<GameEvent>();
            var capture = new AnalystCapture(dir);

            Assert.ThrowsAny<Exception>(() => capture.Start(raw, events, "Tester", started));

            Assert.False(capture.IsActive);
            Assert.False(raw.HasObservers);
            // The first writer was closed, not leaked: its file can be deleted.
            File.Delete(stem + ".xml");
            Assert.False(File.Exists(stem + ".xml"));
        }
        finally { try { Directory.Delete(dir, true); } catch { /* best effort */ } }
    }

    // ── 3. what a .js run leaves behind ──────────────────────────────────────

    [Fact]
    public void A_released_js_instance_ignores_late_calls_from_other_threads()
    {
        // The game thread and the UI can still hold an instance for a moment
        // after its thread has ended and freed its wait handles.
        var inst = new JsScriptInstance("t");
        inst.Release();
        inst.Release();   // once only

        var ex = Record.Exception(() =>
        {
            inst.Stop();
            inst.Pause();
            inst.Resume();
            inst.FeedLine("a line");
            inst.FeedPrompt();
            _ = inst.Paused;
            _ = inst.Token.IsCancellationRequested;
        });
        Assert.Null(ex);
    }

    [Fact]
    public void A_stopped_js_instance_is_still_cancelled_after_release()
    {
        var inst = new JsScriptInstance("t");
        inst.Stop();
        inst.Release();
        Assert.True(inst.Token.IsCancellationRequested);
    }

    [Fact]
    public void A_js_script_that_waits_and_finishes_still_runs_to_the_end()
    {
        // Covers the release in the run's own finally: pause, a line wait that
        // times out and a regex wait all touch the primitives it frees.
        var lines = new List<string>();
        var dir   = NewDir();
        try
        {
            File.WriteAllText(Path.Combine(dir, "t.js"),
                "genie.pause(0.05); genie.waitForRe('never-arrives', 0.05); genie.echo('done-588');");
            var engine = new ScriptEngine(dir, new TypeAheadSession(),
                                          sendCommand: _ => { }, echo: l => { lock (lines) lines.Add(l); });
            Assert.True(engine.TryStart("t", new List<string>()));

            var deadline = DateTime.UtcNow.AddSeconds(30);
            bool Finished() { lock (lines) return lines.Exists(l => l.Contains("t finished")); }
            while (DateTime.UtcNow < deadline && !Finished()) Thread.Sleep(25);

            lock (lines)
            {
                Assert.Contains(lines, l => l.Contains("done-588"));
                Assert.Contains(lines, l => l.Contains("t finished"));
                Assert.DoesNotContain(lines, l => l.Contains("error"));
            }
        }
        finally { try { Directory.Delete(dir, true); } catch { /* best effort */ } }
    }

    [Fact]
    public void The_js_regex_cache_is_capped()
    {
        var runtime = new JsScriptRuntime(
            NewDir(), send: _ => { }, echo: _ => { },
            new System.Collections.Concurrent.ConcurrentDictionary<string, string>(),
            roundtimeRemaining: () => 0, onStarted: _ => { }, onFinished: _ => { });

        // A script that builds each pattern from game text never repeats one.
        for (var i = 0; i < JsScriptRuntime.RegexCacheLimit * 3; i++)
        {
            Assert.Matches(runtime.GetRegex("mob" + i), "MOB" + i);
            Assert.True(runtime.RegexCacheCount <= JsScriptRuntime.RegexCacheLimit);
        }

        // A repeated pattern is still served from the cache.
        Assert.Same(runtime.GetRegex("again"), runtime.GetRegex("again"));
    }
}
