using System.IO;
using System.Threading.Tasks;
using Genie.Core.Persistence;
using Genie.Core.Presets;
using Xunit;

namespace Genie.Core.Tests;

public class CharacterRuleResetTests
{
    [Fact]
    public async Task SwitchingClearsNamesAndRestoresTheStockPaletteBeforeTheNextLoad()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            await using var core = new GenieCore(dataDirectoryOverride: dir.FullName, gameThreadOverride: false);
            core.NameHighlights.Add("Bob", "Green");
            core.Presets.Apply(new PresetRule { Id = "speech", ForegroundColor = "Red" });
            core.Presets.Apply(new PresetRule { Id = "custom", ForegroundColor = "White" });

            core.ResetRuleEngines();

            Assert.Empty(core.NameHighlights.Rules);
            Assert.Null(core.NameHighlights.Match("Bob"));
            Assert.Null(core.Presets.Get("custom"));
            var stock = new PresetEngine().Get("speech")!;
            Assert.Equal(stock.ForegroundColor, core.Presets.GetForeground("speech"));
            Assert.Equal(RuleScope.Global, core.Presets.Get("speech")!.Scope);
        }
        finally { dir.Delete(recursive: true); }
    }
}
