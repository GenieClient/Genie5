using System;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using System.Threading;
using System.Threading.Tasks;
using Genie.Core.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Gate G2 on the AI send path (#609 scope item):
/// other players' utterances must never leave the machine. The AnalystCapture
/// path has CAPTUREVERIFY; this is the same guarantee for the AI pipeline —
/// every send goes through <c>SnapshotRedactedBuffer</c>, and these tests pin
/// both the snapshot itself and the full outbound prompt (via the test send
/// seam, no network). Also pins G3: the in-character advisor mode is refused
/// in code unless its config gate is deliberately opened.
/// </summary>
public class AiRedactionTests : IDisposable
{
    private readonly Subject<string> _raw = new();
    private AiContextBuffer NewBuffer(int maxContextChars = 8_000, bool advisor = false) =>
        new(_raw, new Genie.Core.Models.GameState(),
            new AiConfig
            {
                ApiKey = "test-key-never-used",
                MaxContextChars = maxContextChars,
                EnableInCharacterAdvisor = advisor,
            },
            NullLogger<AiContextBuffer>.Instance);

    public void Dispose() => _raw.Dispose();

    private const string TalkBlock =
        "<pushStream id='talk'/>Renucci says, \"SECRET-TALK-LINE\"\n<popStream/>";
    private const string WhisperPreset =
        "<preset id=\"whisper\">Renucci whispers,</preset> \"SECRET-WHISPER\"";

    [Fact]
    public void Snapshot_strips_social_push_stream_blocks()
    {
        using var buffer = NewBuffer();
        buffer.InjectRaw("<prompt time='1'/>GE&gt;");
        buffer.InjectRaw(TalkBlock);
        buffer.InjectRaw("<pushStream id='thoughts'/>You hear SECRET-GWETH.<popStream/>");

        var snapshot = buffer.SnapshotRedactedBuffer();

        Assert.DoesNotContain("SECRET-TALK-LINE", snapshot);
        Assert.DoesNotContain("SECRET-GWETH", snapshot);
        Assert.Contains("[redacted]", snapshot);
        Assert.Contains("<prompt time='1'/>", snapshot);   // non-social shape survives
    }

    [Fact]
    public void Snapshot_strips_whisper_and_speech_presets_and_bare_speech()
    {
        using var buffer = NewBuffer();
        buffer.InjectRaw(WhisperPreset + "\n");
        buffer.InjectRaw("Naper says, \"SECRET-BARE-SPEECH\"\n");
        buffer.InjectRaw("DEAD>Someone mutters SECRET-DEAD-CHAT\n");
        buffer.InjectRaw("You say, \"my own words stay\"\n");

        var snapshot = buffer.SnapshotRedactedBuffer();

        Assert.DoesNotContain("Renucci whispers", snapshot);
        Assert.DoesNotContain("SECRET-BARE-SPEECH", snapshot);
        Assert.DoesNotContain("SECRET-DEAD-CHAT", snapshot);
        Assert.Contains("my own words stay", snapshot);    // self-speech is ours to send
    }

    [Fact]
    public void An_orphaned_stream_block_head_is_dropped()
    {
        // The buffer's memory trim can dequeue the opening <pushStream> chunk,
        // leaving the social body bare at the head where the span regex can't
        // match it. The snapshot drops a head that closes before it opens.
        using var buffer = NewBuffer();
        buffer.InjectRaw("Renucci exclaims SECRET-ORPHAN-TAIL!\n<popStream/>");
        buffer.InjectRaw("<prompt time='2'/>safe text after");

        var snapshot = buffer.SnapshotRedactedBuffer();

        Assert.DoesNotContain("SECRET-ORPHAN-TAIL", snapshot);
        Assert.Contains("safe text after", snapshot);
    }

    [Fact]
    public void Truncation_runs_after_redaction_so_a_sliced_block_cannot_leak()
    {
        // Put the social block so the truncation window would cut through its
        // opening tag: redact-then-truncate keeps the secret out either way.
        using var buffer = NewBuffer(maxContextChars: 120);
        buffer.InjectRaw(new string('x', 300));
        buffer.InjectRaw("<pushStream id='talk'/>Renucci says, \"SECRET-SLICED\"<popStream/>");
        buffer.InjectRaw("tail text");

        var snapshot = buffer.SnapshotRedactedBuffer();

        Assert.DoesNotContain("SECRET-SLICED", snapshot);
        Assert.Contains("[...truncated...]", snapshot);
        Assert.Contains("tail text", snapshot);
    }

    [Fact]
    public async Task The_outbound_analysis_prompt_contains_no_other_player_speech()
    {
        using var buffer = NewBuffer();
        buffer.InjectRaw("<prompt time='3'/>You swing at the gryphon.\n");
        buffer.InjectRaw(TalkBlock);
        buffer.InjectRaw(WhisperPreset + "\n");

        string? sentPrompt = null;
        buffer.SendOverride = (prompt, _) => { sentPrompt = prompt; return Task.FromResult("ok"); };
        AiAnalysisResult? result = null;
        buffer.AnalysisReady += (_, r) => result = r;

        await buffer.AnalyzeAsync(AiAnalysisMode.GameplayInsight, CancellationToken.None);

        Assert.NotNull(sentPrompt);
        Assert.DoesNotContain("SECRET-TALK-LINE", sentPrompt);
        Assert.DoesNotContain("Renucci whispers", sentPrompt);
        Assert.Contains("You swing at the gryphon.", sentPrompt);
        Assert.NotNull(result);
        Assert.Equal("ok", result!.Response);
    }

    [Fact]
    public async Task The_in_character_advisor_mode_is_refused_while_gated()
    {
        using var buffer = NewBuffer(advisor: false);
        buffer.InjectRaw("<prompt time='4'/>text");

        var called = false;
        buffer.SendOverride = (_, _) => { called = true; return Task.FromResult("never"); };
        AiAnalysisResult? result = null;
        buffer.AnalysisReady += (_, r) => result = r;

        await buffer.AnalyzeAsync(AiAnalysisMode.InCharacterAdvisor, CancellationToken.None);

        Assert.False(called);          // no vendor call
        Assert.Null(result);           // no result event
    }

    [Fact]
    public async Task The_in_character_advisor_runs_when_its_gate_is_deliberately_opened()
    {
        using var buffer = NewBuffer(advisor: true);
        buffer.InjectRaw("<prompt time='5'/>text");

        var called = false;
        buffer.SendOverride = (_, _) => { called = true; return Task.FromResult("ok"); };
        await buffer.AnalyzeAsync(AiAnalysisMode.InCharacterAdvisor, CancellationToken.None);

        Assert.True(called);
    }
}
