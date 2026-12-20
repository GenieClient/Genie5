using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Genie.Core;
using Genie.Core.Models;
using Xunit;

namespace Genie.Core.Tests;

public class ActiveStatusesConcurrencyTests
{
    [Fact]
    public async Task ConcurrentAddRemoveAndReads_NeverThrow()
    {
        var state = new Genie.Core.Models.GameState();
        var statuses = Enum.GetValues<CharacterStatus>();
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));

        var writer = Task.Run(() =>
        {
            var i = 0;
            while (!cts.IsCancellationRequested)
            {
                var status = statuses[i++ % statuses.Length];
                state.ActiveStatuses[status] = 0;
                state.ActiveStatuses.TryRemove(status, out _);
            }
        });

        var readerContains = Task.Run(() =>
        {
            var i = 0;
            while (!cts.IsCancellationRequested)
            {
                var status = statuses[i++ % statuses.Length];
                _ = state.ActiveStatuses.ContainsKey(status);
            }
        });

        var readerEnumerate = Task.Run(() =>
        {
            while (!cts.IsCancellationRequested)
            {
                _ = state.ActiveStatuses.Keys.Select(s => s.ToString()).ToArray();
            }
        });

        await Task.WhenAll(writer, readerContains, readerEnumerate);
    }
}
