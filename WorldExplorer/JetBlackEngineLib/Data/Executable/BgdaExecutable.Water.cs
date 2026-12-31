// The look of a level's water: a row of the table at 0x00256BC0 (17 of 0x24 bytes), named by the level's row of settings
// at +0x0C. Read here from the executable itself, so that a level with settings of its own (BgdaExecutable.LevelRows.cs) and a
// changed look are shown as the game will show them. See World/BgdaWaterLook.cs.
using JetBlackEngineLib.Data.World;
using System;
using System.Linq;

namespace JetBlackEngineLib.Data.Executable;

public partial class BgdaExecutable
{
    private const int WaterLooksVa = 0x00256BC0, WaterLookSize = 0x24, WaterLookOfRow = 0x0C;

    /// <summary>The look of the water in a level of this name (its GOB's, without .GOB), or null when this file doesn't say.</summary>
    public BgdaWaterLook? GetWaterLook(string level)
    {
        level = level.ToLowerInvariant();
        if (!LevelRowsFit) return null;
        try
        {
            var own = GetLevelRowsState() == LevelRowsState.On ? GetLevelRows().FirstOrDefault(r => r.Name == level) : null;
            var row = own?.RowAt ?? LevelRowsPatch.Table + (LevelRowsStockRowFor(level).Index * LevelRowsPatch.RowSize);
            var number = (int)VaWord(row + WaterLookOfRow);
            if (number < 0 || number >= BgdaWaterLook.Stock.Count) return null;
            var at = WaterLooksVa + (number * WaterLookSize);
            return new BgdaWaterLook(number, (int)VaWord(at + 0x10), VaWord(at + 0x14), VaWord(at + 0x1C), (int)VaWord(at + 0x20));
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
