// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/Executable/BgdaExecutable.HudLayout.cs
//
// Three-player HUD layout: moves and resizes each player's HUD parts in three-player games.
//   Panel   the health / mana / experience bars in their frame, the recovery overlays and the
//           level-up icon
//   Icons   the potion and ammo symbols with their counts, and the status icons under the panel
//   Gold    the gold total and its coin (the flying gold numbers head for where it now is)
//   Skills  the skill bar: its boxes, icons, the skill's name, energy cost and damage; each player's can be
//           mirrored (text on the left of its boxes, the row running left), as the game draws player 2's
//
// How it works (patch data in BgdaHudLayoutPatch.cs, made by hudlayout.py):
//   - The HUD code marks which player's part it is drawing (10 hooks in the per-player HUD
//     0x0017CA90, the skill bar call and the gold function 0x0017EDE0).
//   - The game's three 2D sprite writers (their submit call) and two text writers (a wrapper) move
//     and scale the screen coordinates they have just written, about the part's anchor, while a
//     part is marked whose entry is not the identity. Scissor rectangles (the bar fills) follow.
//   - Only in three-player games: one and two players always get the game's own layout.
//   - Player 3's potion / ammo symbols and status icons are drawn off screen by the game (it has
//     room for two players there); with the patch in they sit under his panel, as player 2's sit
//     under hers.
//   - Skill bars: the game draws player 1's and player 3's as an L with the text on its right and
//     player 2's mirrored. A bar turned the other way mirrors within its player's place: the box
//     loop's x (hook 0x0017E940) and the three text lines (the text writer's wrapper; a line made
//     right-aligned is measured as the game measures it) are changed for that player only.
//
// Offsets are from where the game draws each part (0, 0 and 100 % everywhere is the game's own
// layout: player 1 left, player 3 in the middle, player 2 right, player 2's skill bar mirrored). The
// default layout (HudLayout.Default) puts player 2 in the middle and player 3 on the right, every part
// of the two moved by the distance between their places (219; the gold totals 266), and no skill bar
// mirrored.
//
// Anchors (the point a part scales about): player 1's parts scale towards the screen's left edge,
// player 2's towards the screen's centre and player 3's towards its right edge, where the default
// layout puts them (the skill bars towards the bottom, the rest towards the top); an anchor moves
// with its part. The table stores the anchor in the game's own coordinates and where it goes, so
// they are worked out here when the layout is written (HudAnchorX); a file written before the
// default layout (anchors at the game's own places) reads back the same offsets.
//
// Where it lives: the block (0x800 bytes) in the stock executable's empty DVP overlay sections
// (file 0x227000, zero in every build, never written by the other tabs). A three-player build
// loads that part of the file at 0x00326000 (BSS); crt0's 'addiu v0, v0, 0x5E00' (0x00100010),
// reached from the three-player boot stub, jumps to HUDBOOT, which copies the block home to
// 0x000DB800 (a free stretch of the three-player arena, zeroed at boot) before crt0 clears BSS.
//
// Versions: the block's word at +4. Version 1 (WorldExplorer 3013db8 / caec4e1, no skill bar mirroring)
// is recognised (Outdated) and replaced with this version when the layout is saved; its table is read
// the same way, with the game's skill bars.
//
// The three-player patch never writes the block or the hook words, so three players stay On with
// the layout in. Turning three players off takes the layout out first (the hooks would jump into
// memory a stock executable doesn't fill).
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;

namespace JetBlackEngineLib.Data.Executable;

/// <summary>The parts of a player's HUD that can be placed.</summary>
public enum HudPart
{
    /// <summary>Health, mana and experience bars in their frame (with the level-up icon).</summary>
    Panel,
    /// <summary>Potion and ammo symbols with their counts, and the status icons.</summary>
    Icons,
    /// <summary>The gold total and its coin.</summary>
    Gold,
    /// <summary>The skill bar.</summary>
    Skills
}

/// <summary>
/// Where a HUD part goes: moved by <see cref="OffsetX"/> / <see cref="OffsetY"/> screen units (the game's
/// 640 × 448 screen; +Y is down) from where the game draws it, and drawn at <see cref="SizePercent"/> of its
/// size about its player's anchor.
/// </summary>
public readonly record struct HudPlacement(int OffsetX, int OffsetY, int SizePercent)
{
    /// <summary>Where the game draws the part, at its size.</summary>
    public static HudPlacement GameDefault => new(0, 0, 100);
}

/// <summary>Every player's HUD placement (three players, four parts).</summary>
public sealed class HudLayout
{
    public const int Players = 3;
    public static readonly HudPart[] Parts = { HudPart.Panel, HudPart.Icons, HudPart.Gold, HudPart.Skills };

    /// <summary>How far player 2's and player 3's places are apart (their panels, icons and skill bars).</summary>
    public const int PlayerSwapX = 219;

    /// <summary>How far player 2's and player 3's gold totals are apart.</summary>
    public const int GoldSwapX = 266;

    private readonly HudPlacement[] _parts = new HudPlacement[Players * 4];
    private readonly bool[] _mirroredSkills = new bool[Players];

    /// <summary>A layout with every part where and as the game draws it (player 2's skill bar mirrored).</summary>
    public HudLayout()
    {
        for (var i = 0; i < _parts.Length; i++) _parts[i] = HudPlacement.GameDefault;
        _mirroredSkills[1] = true;
    }

    /// <summary>
    /// Whether a player's skill bar is mirrored: its text on the left of the boxes and the row of boxes running
    /// left, as the game draws player 2's. Not mirrored: an L with the text on its right, as players 1 and 3's.
    /// </summary>
    public bool IsSkillBarMirrored(int player) => _mirroredSkills[CheckPlayer(player)];

    public void SetSkillBarMirrored(int player, bool mirrored) => _mirroredSkills[CheckPlayer(player)] = mirrored;

    /// <summary>Player 0, 1 or 2.</summary>
    public HudPlacement this[int player, HudPart part]
    {
        get => _parts[Index(player, part)];
        set => _parts[Index(player, part)] = value;
    }

    /// <summary>
    /// The default layout: player 1 on the left, player 2 in the middle, player 3 on the right (the game puts
    /// player 3 in the middle and player 2 on the right). Every size 100 %, and every skill bar an L with its
    /// text on the right (the game mirrors player 2's).
    /// </summary>
    public static HudLayout Default
    {
        get
        {
            var layout = new HudLayout();
            foreach (var part in Parts)
            {
                var dx = part == HudPart.Gold ? GoldSwapX : PlayerSwapX;
                layout[1, part] = new HudPlacement(-dx, 0, 100);
                layout[2, part] = new HudPlacement(dx, 0, 100);
            }

            layout.SetSkillBarMirrored(1, false);
            return layout;
        }
    }

    /// <summary>The game's own layout: player 1 left, player 3 in the middle, player 2 right (her skill bar mirrored).</summary>
    public static HudLayout GameLayout => new();

    /// <summary>The default layout (<see cref="Default"/>).</summary>
    public bool IsDefault => SameAs(Default);

    /// <summary>The game's own layout (<see cref="GameLayout"/>).</summary>
    public bool IsGameLayout => SameAs(GameLayout);

    public bool SameAs(HudLayout other)
    {
        for (var i = 0; i < _parts.Length; i++)
        {
            if (_parts[i] != other._parts[i]) return false;
        }

        for (var p = 0; p < Players; p++)
        {
            if (_mirroredSkills[p] != other._mirroredSkills[p]) return false;
        }

        return true;
    }

    private static int CheckPlayer(int player) =>
        player is < 0 or >= Players ? throw new ArgumentOutOfRangeException(nameof(player)) : player;

    private static int Index(int player, HudPart part)
    {
        CheckPlayer(player);
        if (part is < HudPart.Panel or > HudPart.Skills) throw new ArgumentOutOfRangeException(nameof(part));
        return player * 4 + (int)part;
    }
}

/// <summary>Whether an executable has the HUD layout patch.</summary>
public enum HudLayoutState
{
    /// <summary>Three players are not on (or not recognised): there is no HUD layout to set.</summary>
    Unavailable,
    /// <summary>Three players are on with the game's own HUD code: the layout can be put in.</summary>
    Off,
    /// <summary>The HUD layout patch is in and intact.</summary>
    On,
    /// <summary>An earlier version of the HUD layout patch is in, intact: saving the layout brings it up to date.</summary>
    Outdated,
    /// <summary>Some of its places hold something else: it is left alone.</summary>
    Unrecognized
}

public partial class BgdaExecutable
{
    public const int MinHudSize = 25, MaxHudSize = 300;
    public const int MaxHudOffsetX = 640, MaxHudOffsetY = 448;

    /// <summary>The screen x each player's parts scale towards in the default layout: left edge, centre, right edge.</summary>
    private static readonly int[] HudColumn = { 0, 320, 640 };

    public static string HudPartName(HudPart part) => part switch
    {
        HudPart.Panel => "Health / mana / XP",
        HudPart.Icons => "Potions / ammo",
        HudPart.Gold => "Gold",
        _ => "Skills"
    };

    private static byte[] CheckedBlock(string base64, string sha256)
    {
        var block = Convert.FromBase64String(base64);
        if (block.Length != HudLayoutPatch.Size || Convert.ToHexString(SHA256.HashData(block)).ToLowerInvariant() != sha256)
            throw new InvalidDataException("The built-in HUD layout data is damaged.");
        return block;
    }

    private static readonly Lazy<byte[]> HudBlock =
        new(() => CheckedBlock(HudLayoutPatch.BlockBase64, HudLayoutPatch.BlockSha256));

    private static readonly Lazy<byte[]> HudBlockVersion1 =
        new(() => CheckedBlock(HudLayoutPatch.Version1BlockBase64, HudLayoutPatch.Version1BlockSha256));

    /// <summary>Block offset of the entry for a player and table part (0..4).</summary>
    private static int HudEntry(int player, int part) =>
        HudLayoutPatch.TableOffset + (player * HudLayoutPatch.PartsPerPlayer + part) * HudLayoutPatch.EntrySize;

    /// <summary>The placement a table part follows (the status icons follow the potions / ammo).</summary>
    private static HudPart HudPartOf(int tablePart) =>
        tablePart == HudLayoutPatch.Effects ? HudPart.Icons : (HudPart)tablePart;

    /// <summary>The bytes the layout writes: the whole table (anchor, where it goes, size, skill bar turning).</summary>
    private static bool IsHudSetting(int blockOffset)
    {
        var t = blockOffset - HudLayoutPatch.TableOffset;
        return t >= 0 && t < HudLayout.Players * HudLayoutPatch.PartsPerPlayer * HudLayoutPatch.EntrySize;
    }

    /// <summary>
    /// The anchor of a table part in the game's own coordinates: the point that lands on its player's column
    /// (<see cref="HudColumn"/>) in the default layout. The built-in table holds the game's place of each
    /// part's natural anchor (+0) and where the patch puts it with offset 0 (+4; they differ only for player
    /// 3's icons, which the game draws off screen).
    /// </summary>
    private static int HudAnchorX(byte[] block, int player, int tablePart)
    {
        var e = HudEntry(player, tablePart);
        var shift = BitConverter.ToInt16(block, e + 4) - BitConverter.ToInt16(block, e + 0);
        return HudColumn[player] - shift - HudLayout.Default[player, HudPartOf(tablePart)].OffsetX;
    }

    /// <summary>
    /// The skill bar entry's box and text values (both 0: as the game draws it). A bar turned the other way
    /// mirrors within its player's place: unmirrored, an L from x base SkillBase with left-aligned text at base +
    /// 78; mirrored, its box row 124 further right running left and its text right-aligned at base + 138.
    /// </summary>
    private static (short Box, short Text) HudSkillTurn(int player, bool mirrored)
    {
        if (mirrored == HudLayoutPatch.GameMirroredSkills[player]) return (0, 0);
        var b = HudLayoutPatch.SkillBase[player];
        return mirrored
            ? ((short)HudLayoutPatch.SkillTurn, (short)-(b + HudLayoutPatch.SkillTextRight))
            : ((short)-HudLayoutPatch.SkillTurn, (short)(b + HudLayoutPatch.SkillTextLeft));
    }

    /// <summary>How the hooks and the block compare with one version of the patch.</summary>
    private (int Stock, int Patched, bool Intact) HudCompare(HudLayoutPatch.Hook[] hooks, byte[] block)
    {
        int stock = 0, patched = 0;
        foreach (var h in hooks)
        {
            var w = ReadU32(FileOffset(h.Va));
            if (w == h.Stock) stock++;
            else if (w == h.Patched) patched++;
        }

        var intact = true;
        for (var i = 0; i < HudLayoutPatch.Size && intact; i++)
        {
            if (!IsHudSetting(i) && _data[HudLayoutPatch.FileOffset + i] != block[i]) intact = false;
        }

        return (stock, patched, intact);
    }

    /// <summary>Version 1's hooks all in, and the hooks only this version has still the game's.</summary>
    private bool HudVersion1HooksIn()
    {
        foreach (var h in HudLayoutPatch.Hooks)
        {
            var v1 = Array.Find(HudLayoutPatch.Version1Hooks, o => o.Va == h.Va);
            var want = v1 is null ? h.Stock : v1.Patched;
            if (ReadU32(FileOffset(h.Va)) != want) return false;
        }

        return true;
    }

    /// <summary>
    /// Unavailable when three players aren't on, Off when the game's own HUD code is there, On when the
    /// HUD layout patch is in and intact, Outdated when version 1 of it is, Unrecognized otherwise.
    /// <paramref name="detail"/> says why.
    /// </summary>
    public HudLayoutState GetHudLayoutState(out string detail)
    {
        if (NotOnUs("The HUD layout isn't converted") is { } us)
        {
            detail = us;
            return HudLayoutState.Unrecognized;
        }

        var tp = GetThreePlayerState();
        if (tp is not (ThreePlayerState.On or ThreePlayerState.Outdated))
        {
            detail = "The HUD layout needs three players.";
            return HudLayoutState.Unavailable;
        }

        var (stockHooks, patchedHooks, intact) = HudCompare(HudLayoutPatch.Hooks, HudBlock.Value);
        var allZero = true;
        for (var i = 0; i < HudLayoutPatch.Size && allZero; i++)
        {
            if (_data[HudLayoutPatch.FileOffset + i] != 0) allZero = false;
        }

        if (stockHooks == HudLayoutPatch.Hooks.Length && allZero)
        {
            detail = "The game's own HUD layout: player 1 left, player 3 in the middle, player 2 right (player 3's " +
                     "potion, ammo and status icons are off screen).";
            return HudLayoutState.Off;
        }

        if (patchedHooks == HudLayoutPatch.Hooks.Length && intact)
        {
            var layout = GetHudLayout();
            detail = layout.IsDefault
                ? "The HUD layout patch is in, with the default layout (player 1 left, player 2 in the middle, player 3 right)."
                : layout.IsGameLayout
                    ? "The HUD layout patch is in, with the game's own places (player 3 in the middle, his icons under his panel)."
                    : "The HUD layout patch is in, with a custom layout.";
            return HudLayoutState.On;
        }

        if (HudVersion1HooksIn() && HudCompare(HudLayoutPatch.Version1Hooks, HudBlockVersion1.Value).Intact)
        {
            detail = "An earlier version of the HUD layout patch is in (its skill bars as the game draws them, player " +
                     "2's mirrored). Saving with the box ticked brings it up to date, with the layout below.";
            return HudLayoutState.Outdated;
        }

        detail = $"The HUD layout's places hold something else ({patchedHooks} of {HudLayoutPatch.Hooks.Length} hooks " +
                 $"are the patch's, {stockHooks} the game's; its block at file offset 0x{HudLayoutPatch.FileOffset:X6} is " +
                 (allZero ? "empty" : intact ? "intact" : "different") + "), so it is left alone.";
        return HudLayoutState.Unrecognized;
    }

    public HudLayoutState GetHudLayoutState() => GetHudLayoutState(out _);

    /// <summary>The layout in the executable (the game's own when the patch isn't in).</summary>
    public HudLayout GetHudLayout()
    {
        var layout = new HudLayout();
        if (!HudBlockPresent()) return layout;

        // the built-in table (anchors and where the patch puts each part at offset 0) is the same in every version
        var block = HudBlock.Value;
        var version = BitConverter.ToInt32(_data, HudLayoutPatch.FileOffset + 4);
        for (var p = 0; p < HudLayout.Players; p++)
        {
            foreach (var part in HudLayout.Parts)
            {
                var e = HudEntry(p, (int)part);
                var at = HudLayoutPatch.FileOffset + e;
                int Cur(int k) => BitConverter.ToInt16(_data, at + k);
                int Def(int k) => BitConverter.ToInt16(block, e + k);
                // how far the part moves, less how far the patch moves it at offset 0
                var dx = Cur(4) - Cur(0) - (Def(4) - Def(0));
                var dy = Cur(6) - Cur(2) - (Def(6) - Def(2));
                var size = (int)Math.Round(Cur(8) * 100 / 256.0, MidpointRounding.AwayFromZero);
                layout[p, part] = new HudPlacement(dx, dy, size);
            }

            var turned = version >= 2 && Cur16(HudEntry(p, HudLayoutPatch.Skills) + HudLayoutPatch.SkillBox) != 0;
            layout.SetSkillBarMirrored(p, HudLayoutPatch.GameMirroredSkills[p] != turned);
        }

        return layout;

        int Cur16(int blockOffset) => BitConverter.ToInt16(_data, HudLayoutPatch.FileOffset + blockOffset);
    }

    private bool HudBlockPresent() =>
        _data.Length >= HudLayoutPatch.FileOffset + 8 &&
        _data[HudLayoutPatch.FileOffset] == (byte)'H' && _data[HudLayoutPatch.FileOffset + 1] == (byte)'U' &&
        _data[HudLayoutPatch.FileOffset + 2] == (byte)'D' && _data[HudLayoutPatch.FileOffset + 3] == (byte)'L';

    /// <summary>
    /// Puts the HUD layout patch in (state Off), updates its layout (state On) or brings an earlier version up
    /// to date with this layout (state Outdated). Every value is checked first; nothing is written if one is
    /// out of range or the state is none of these.
    /// </summary>
    public void SetHudLayout(HudLayout layout)
    {
        ValidateHudLayout(layout);
        var state = GetHudLayoutState(out var detail);
        if (state is not (HudLayoutState.Off or HudLayoutState.On or HudLayoutState.Outdated))
            throw new InvalidOperationException("The HUD layout can't be set: " + detail);

        var defaults = HudBlock.Value;
        var block = (byte[])defaults.Clone();
        for (var p = 0; p < HudLayout.Players; p++)
        {
            for (var part = 0; part <= HudLayoutPatch.Effects; part++)
            {
                var placement = layout[p, HudPartOf(part)];
                var e = HudEntry(p, part);
                int Def(int k) => BitConverter.ToInt16(defaults, e + k);
                var ax = HudAnchorX(defaults, p, part);
                var ay = Def(2);
                var nx = ax + Def(4) - Def(0) + placement.OffsetX;
                var ny = ay + Def(6) - Def(2) + placement.OffsetY;
                var size = (int)Math.Round(placement.SizePercent * 256 / 100.0, MidpointRounding.AwayFromZero);
                BitConverter.GetBytes((short)ax).CopyTo(block, e + 0);
                BitConverter.GetBytes((short)ay).CopyTo(block, e + 2);
                BitConverter.GetBytes((short)nx).CopyTo(block, e + 4);
                BitConverter.GetBytes((short)ny).CopyTo(block, e + 6);
                BitConverter.GetBytes((short)size).CopyTo(block, e + 8);
            }

            var (box, text) = HudSkillTurn(p, layout.IsSkillBarMirrored(p));
            var skills = HudEntry(p, HudLayoutPatch.Skills);
            BitConverter.GetBytes(box).CopyTo(block, skills + HudLayoutPatch.SkillBox);
            BitConverter.GetBytes(text).CopyTo(block, skills + HudLayoutPatch.SkillText);
        }

        block.CopyTo(_data, HudLayoutPatch.FileOffset);
        foreach (var h in HudLayoutPatch.Hooks) BitConverter.GetBytes(h.Patched).CopyTo(_data, FileOffset(h.Va));
    }

    /// <summary>
    /// Takes the HUD layout patch out (state On or Outdated): the game's code and an empty block come back.
    /// </summary>
    public void RemoveHudLayout()
    {
        var state = GetHudLayoutState(out var detail);
        if (state == HudLayoutState.Off) return;
        if (state is not (HudLayoutState.On or HudLayoutState.Outdated))
            throw new InvalidOperationException("The HUD layout can't be removed: " + detail);

        // every version's hooks are among this version's
        Array.Clear(_data, HudLayoutPatch.FileOffset, HudLayoutPatch.Size);
        foreach (var h in HudLayoutPatch.Hooks) BitConverter.GetBytes(h.Stock).CopyTo(_data, FileOffset(h.Va));
    }

    /// <summary>
    /// Before three players are turned off: the layout goes too. Refused when its places hold
    /// something else, since a hook left behind would jump into memory a stock executable doesn't fill.
    /// </summary>
    private void RemoveHudLayoutForThreePlayersOff()
    {
        switch (GetHudLayoutState(out var detail))
        {
            case HudLayoutState.On or HudLayoutState.Outdated:
                RemoveHudLayout();
                break;
            case HudLayoutState.Unrecognized:
                throw new InvalidOperationException("Three players cannot be turned off: " + detail);
        }
    }

    /// <summary>Throws <see cref="ArgumentException"/> naming the first bad value.</summary>
    public static void ValidateHudLayout(HudLayout layout)
    {
        if (layout is null) throw new ArgumentException("No HUD layout.");
        for (var p = 0; p < HudLayout.Players; p++)
        {
            foreach (var part in HudLayout.Parts)
            {
                var v = layout[p, part];
                var name = $"Player {p + 1} {HudPartName(part).ToLower(CultureInfo.InvariantCulture)}";
                if (v.OffsetX is < -MaxHudOffsetX or > MaxHudOffsetX)
                    throw new ArgumentException($"{name}: X must be a whole number from {-MaxHudOffsetX} to {MaxHudOffsetX}.");
                if (v.OffsetY is < -MaxHudOffsetY or > MaxHudOffsetY)
                    throw new ArgumentException($"{name}: Y must be a whole number from {-MaxHudOffsetY} to {MaxHudOffsetY}.");
                if (v.SizePercent is < MinHudSize or > MaxHudSize)
                    throw new ArgumentException($"{name}: size must be a whole number from {MinHudSize} to {MaxHudSize} %.");
            }
        }
    }
}
