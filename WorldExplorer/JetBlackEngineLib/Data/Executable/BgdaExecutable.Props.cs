// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaExecutable.Props.cs
//
// Two patches for the characters in the background: models placed in a level as a UserParamProp, such as the Tavern's patrons.
//
// 1. Background characters keep moving (propawake.py; one word).
//    The game updates a prop's animation every frame only while it is within 480 of a point that is always 600 straight ahead of the
//    camera (0x00233D78, set by FUN_00182238); others get one update in 60 frames. In ordinary play the camera is far enough back. In a
//    conversation it stands close, so a prop between it and the talker, or beside it, falls "asleep" and moves about one frame a second
//    (Pete's townswoman behind the counter was 487 from the point). The patch makes it 640: awake wherever a camera can see her, up to
//    about 900 away.
//
// 2. Detailed background characters (propswitch2.py, "props2"; 67 words and 4 in the prop's draw).
//    The game's talking characters are drawn from their own model within 240 of the camera and further off from a low copy, "low" and
//    the model's and texture's names (lowdrunk.vif, lowdrunk.tex). A prop has one model for every distance. With the patch a prop does as
//    the talkers do when its archive (lump=) has both low copies; without them nothing changes.
//
// It goes into three stretches of the fourth pool and two of the third. The level settings' list and names, the act lists and More shop
// items' item names place themselves round what is taken; when they are where this goes, they are moved round it as it goes in.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Data.Executable;

/// <summary>Whether an executable has one of the two patches for background characters.</summary>
public enum PropsPatchState
{
    /// <summary>Not in: the game's own code.</summary>
    Off,

    /// <summary>In, as WorldExplorer writes it.</summary>
    On,

    /// <summary>Something else is where the patch goes: WorldExplorer leaves it alone.</summary>
    Unrecognized
}

public partial class BgdaExecutable
{
    /// <summary>The cards' names on Executable Tuning's Enhancements tab.</summary>
    public const string PropsAwakeCardName = "Background Characters Keep Moving", PropModelsCardName = "Detailed Background Characters";

    /// <summary>How near the camera a prop is drawn from its own model with <see cref="PropModelsCardName"/>, as the game's talkers.</summary>
    public const int PropModelsNear = 240;

    /// <summary>The bytes of unused game code Detailed Background Characters takes in the third pool and in the fourth.</summary>
    public static int PropModelsPool3Bytes => PropModelsPatch.Stretches.Where(s => s.ThirdPool).Sum(s => 4 * s.Words.Length);

    public static int PropModelsPool4Bytes => PropModelsPatch.Stretches.Where(s => !s.ThirdPool).Sum(s => 4 * s.Words.Length);

    // ═══════════════════════════════ keep moving ═══════════════════════════════

    /// <summary>Whether background characters keep moving near a conversation's camera; <paramref name="detail"/> says what was found.</summary>
    public PropsPatchState GetPropsAwakeState(out string detail)
    {
        if (FileOffset(PropsAwakePatch.Va) + 4 > _data.Length)
        {
            detail = "The file is too short to be this game's executable.";
            return PropsPatchState.Unrecognized;
        }

        switch (ReadU32(FileOffset(PropsAwakePatch.Va)))
        {
            case PropsAwakePatch.Game:
                detail = "Not in this executable: a background character close to a conversation's camera moves about one frame a second.";
                return PropsPatchState.Off;
            case PropsAwakePatch.Patched:
                detail = "In: background characters move at full speed wherever the camera can see them.";
                return PropsPatchState.On;
            default:
                detail = $"The game's code at 0x{PropsAwakePatch.Va:X8} has been changed by something else, so WorldExplorer leaves it alone.";
                return PropsPatchState.Unrecognized;
        }
    }

    public PropsPatchState GetPropsAwakeState() => GetPropsAwakeState(out _);

    /// <summary>Makes background characters keep moving, or gives the game's own distance back.</summary>
    public void SetPropsAwake(bool on)
    {
        if (GetPropsAwakeState(out var detail) == PropsPatchState.Unrecognized)
            throw new InvalidOperationException($"{PropsAwakeCardName} can't be put in or taken out: {detail}");
        WriteU32(FileOffset(PropsAwakePatch.Va), on ? PropsAwakePatch.Patched : PropsAwakePatch.Game);
    }

    // ═══════════════════════════════ near and far models ═══════════════════════════════

    private static byte[] PropModelsBytes(uint[] words) => words.SelectMany(BitConverter.GetBytes).ToArray();

    /// <summary>Whether props are drawn from their low copies far away; <paramref name="detail"/> says what was found.</summary>
    public PropsPatchState GetPropModelsState(out string detail)
    {
        if (NotOnUs("Detailed Background Characters aren't converted") is { } us)
        {
            detail = us;
            return PropsPatchState.Unrecognized;
        }

        if (!Pool4InFile || PropModelsPatch.Stretches.Any(s => FileOffset(s.Start) + 4 * s.Words.Length > _data.Length))
        {
            detail = "The file is too short to be this game's executable.";
            return PropsPatchState.Unrecognized;
        }

        if (PropModelsPatch.Hooks.All(h => ReadU32(FileOffset(h.Va)) == h.Game))
        {
            detail = "Not in this executable: a background character is drawn from its one model, near and far.";
            return PropsPatchState.Off;
        }

        if (PropModelsPatch.Hooks.All(h => ReadU32(FileOffset(h.Va)) == h.Patched) &&
            PropModelsPatch.Stretches.All(s => BytesAre(s.Start, PropModelsBytes(s.Words))))
        {
            detail = $"In: a background character whose archive has low copies is drawn from them further than {PropModelsNear} from the camera.";
            return PropsPatchState.On;
        }

        detail = "The game's code that draws background characters (0x00113F18-0x00113F40) has been changed by something else, so " +
                 "WorldExplorer leaves it alone.";
        return PropsPatchState.Unrecognized;
    }

    public PropsPatchState GetPropModelsState() => GetPropModelsState(out _);

    private bool PropModelsStretchFree((int Start, bool ThirdPool, uint[] Words) s) =>
        s.ThirdPool ? Pool3StretchHolds(s.Start) != Pool3Holds.Other : Pool4StretchHolds(s.Start) != Pool4Holds.Other;

    /// <summary>The patches of WorldExplorer's that have something where this one goes and can put it elsewhere, by name; or the first place
    /// that holds something else.</summary>
    private (List<string> Movable, int? Other) PropModelsInTheWay()
    {
        var taken = PropModelsPatch.Stretches.Where(s => !PropModelsStretchFree(s)).Select(s => s.Start).ToList();
        if (taken.Count == 0) return (new List<string>(), null);
        var (rows, acts, shops) = (LevelRowsStretches(), ActListsStretches(), ShopExtrasStretches());
        var movable = new List<string>();
        foreach (var start in taken)
        {
            var name = rows.Contains(start) ? LevelRowsName : acts.Contains(start) ? ActListsName : shops.Contains(start) ? ShopExtrasName : null;
            if (name == null) return (movable, start);
            if (!movable.Contains(name)) movable.Add(name);
        }

        return (movable, null);
    }

    /// <summary>The patches whose lists or names are moved round this one when it goes in (none when it is in, or can't go in).</summary>
    public IReadOnlyList<string> PropModelsMoves =>
        GetPropModelsState() == PropsPatchState.Off && PropModelsInTheWay() is { Other: null } way ? way.Movable : Array.Empty<string>();

    /// <summary>Why Detailed Background Characters can't be put in, or null when they can or are in.</summary>
    public string? PropModelsCantGoIn() => GetPropModelsState(out var detail) switch
    {
        PropsPatchState.Off => PropModelsWritten(out _),
        PropsPatchState.Unrecognized => detail,
        _ => null
    };

    /// <summary>This file with the patch in, and what was in its way moved round it; or why that can't be.</summary>
    private string? PropModelsWritten(out byte[] data)
    {
        data = _data;
        var (movable, other) = PropModelsInTheWay();
        if (other is { } at) return $"The unused game code at 0x{at:X8}, where it goes, holds something else: another patch uses it.";
        var work = Copy();
        var (rows, acts, shops) = (GetLevelRowSettings(), GetActListsSettings(), GetShopExtras());
        if (movable.Contains(LevelRowsName)) work.RemoveLevelRows();
        if (movable.Contains(ActListsName)) work.RemoveActLists();
        if (movable.Contains(ShopExtrasName)) work.RemoveShopExtras();
        foreach (var (start, _, words) in PropModelsPatch.Stretches) PropModelsBytes(words).CopyTo(work._data, FileOffset(start));
        foreach (var (va, _, patched, _) in PropModelsPatch.Hooks) work.WriteU32(FileOffset(va), patched);
        try
        {
            if (movable.Contains(LevelRowsName)) work.SetLevelRows(rows);
            if (movable.Contains(ActListsName)) work.SetActLists(acts);
            if (movable.Contains(ShopExtrasName)) work.SetShopExtras(shops);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            return $"{string.Join(" and ", movable)} have something where it goes, and it doesn't fit anywhere else ({ex.Message.TrimEnd('.')}).";
        }

        data = work._data;
        return null;
    }

    /// <summary>
    /// Puts Detailed Background Characters in, or takes them out (the game's words and bytes back). Throws
    /// <see cref="InvalidOperationException"/> when the file isn't one it knows or there's no room for it.
    /// </summary>
    public void SetPropModels(bool on)
    {
        var state = GetPropModelsState(out var detail);
        if (state == PropsPatchState.Unrecognized)
            throw new InvalidOperationException($"{PropModelsCardName} can't be put in or taken out: {detail}");
        if (on == (state == PropsPatchState.On)) return;
        if (on)
        {
            if (PropModelsWritten(out var data) is { } problem)
                throw new InvalidOperationException($"{PropModelsCardName} can't be put in: {problem}");
            _data = data;
            return;
        }

        // the level settings are laid out round it, so they are laid out again without it
        var work = Copy();
        var rows = GetLevelRowSettings();
        if (rows.Count > 0) work.RemoveLevelRows();
        foreach (var (va, game, _, _) in PropModelsPatch.Hooks) work.WriteU32(FileOffset(va), game);
        foreach (var (start, third, _) in PropModelsPatch.Stretches)
            (third ? Pool3Original(start) : Pool4Original(start)).CopyTo(work._data, FileOffset(start));
        if (rows.Count > 0) work.SetLevelRows(rows);
        _data = work._data;
    }
}
