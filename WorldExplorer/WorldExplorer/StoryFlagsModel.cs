// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/WorldExplorer/StoryFlagsModel.cs
//
// The Story Flags tab of Executable Tuning (Views/StoryFlagsView.xaml): more story flags (BgdaExecutable.MoreFlags.cs,
// moreflags.py "flags2"). The game keeps a story's progress in 115 flags; the patch adds
// up to 45 with names of their own, kept in the save like the game's. Here they are named, one a line, in the order the save keeps
// them; a tick box puts the patch in or takes it out. Dialogue, objects and scripts use the names as they use the game's, and the
// level check, the dialogue editor and the Code view read them from the executable last opened or saved here (LevelStoryFlags).
//
// A name taken out (or renamed: a renamed flag is a new one) loses its value in any save that has it set, when that save loads with
// the new executable; the tab says which before saving. An executable with the first version (flags1, up to 20) shows its flags;
// saving keeps it as it is until they are changed here, which writes flags2. A file whose bytes don't read as the patch or as the game's is shown as such,
// can't be edited, and is left alone when saving.
//
// Saving (ExecutableEditorWindow.SaveAs_Click): Read checks the names before the file name is asked for (throws ArgumentException) and
// says what to write (null: nothing); Apply writes it once the file name is chosen, after the Enhancements tab's feats (which leave the
// patch's stretches alone while it is in); Reload afterwards. No WPF types, so it runs in tests.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;
using JetBlackEngineLib.Data.Dialogue;
using JetBlackEngineLib.Data.Executable;
using WorldExplorer.Infrastructure;

namespace WorldExplorer;

public sealed class StoryFlagsModel : ObservableObject
{
    private readonly BgdaExecutable _exe;
    private MoreFlagsState _state;
    private string _detail = "";
    private string? _cantGoIn;
    private IReadOnlyList<string> _loaded = Array.Empty<string>();
    private bool _on;
    private string _namesText = "";

    public StoryFlagsModel(BgdaExecutable exe)
    {
        _exe = exe;
        Reload();
    }

    /// <summary>Reads the patch from the executable again (after a save) and shows what it has.</summary>
    public void Reload()
    {
        _state = _exe.GetMoreFlagsState(out _detail);
        _loaded = _exe.GetMoreFlags();
        _cantGoIn = InFile ? null : _exe.MoreFlagsCantGoIn();
        _on = InFile;
        _namesText = string.Join(Environment.NewLine, InFile ? _loaded : Array.Empty<string>());
        OnPropertyChanged(nameof(NamesText));
        Edited();
    }

    // ═══════════════════════════════ what the tab shows ═══════════════════════════════

    public string Intro =>
        $"The game remembers a story's progress in {BgdaExecutable.StoryFlagCount} story flags, saved with the game. A new quest needs flags " +
        $"of its own, and only two of the game's are free. {BgdaExecutable.MoreFlagsName} adds up to {BgdaExecutable.MoreFlagsMax} with " +
        "names you choose, kept in the save like the game's own: the most the save has room for. This is moreflags.py " +
        $"\"{BgdaExecutable.MoreFlagsVersion}\". Its first version (\"flags1\", up to 20) was played in the game on 19 December 2026: set by " +
        "Crypt 1's levers, kept through a save and load, cleared by a new game.";

    /// <summary>What the flags are, how to use one and which of the game's own are free: the tab's More info.</summary>
    public string AboutText => string.Join("\n", Intro, UseText, GameFlagsText);

    public string UseText =>
        "Use a new flag as you would one of the game's: #name sets it and @name tests it in dialogue and in an object's action= and " +
        "key=, an object's exclamation=name shows the \"!\", and scripts read and set it with getv, setv and addv. Names are exact: the " +
        "game finds quest01, not Quest01. The level check, the dialogue editor and the Code view read the new names from the executable " +
        "last opened or saved here.";

    public string GameFlagsText =>
        $"Of the game's own flags, {string.Join(" and ", StoryFlags.Free)} are free; Lortimer's quest uses " +
        $"{string.Join(", ", StoryFlags.UsedByLortimersQuest.Take(StoryFlags.UsedByLortimersQuest.Count - 1))} and " +
        $"{StoryFlags.UsedByLortimersQuest[^1]}. {StoryFlags.LostOnLoad} never survives a save and load (the game's table has it twice).";

    /// <summary>What the executable has, in a sentence or two.</summary>
    public string StateText =>
        _state == MoreFlagsState.Off && _cantGoIn != null ? _detail + " It can't be put in: " + _cantGoIn : _detail;

    public bool InFile => _state is MoreFlagsState.On or MoreFlagsState.Outdated;

    /// <summary>The tab can be used: the patch is in, or can go in.</summary>
    public bool Usable => _state != MoreFlagsState.Unrecognized && (InFile || _cantGoIn == null);

    /// <summary>The names box and its buttons can be used: the patch is to be in.</summary>
    public bool CanEditNames => Usable && _on;

    /// <summary>The tick box: the executable is to have the patch.</summary>
    public bool On
    {
        get => _on;
        set
        {
            if (!Usable || !SetProperty(ref _on, value)) return;
            if (value && Names.Count == 0) _namesText = string.Join(Environment.NewLine, BgdaExecutable.MoreFlagsDefaultNames);
            OnPropertyChanged(nameof(NamesText));
            Edited();
        }
    }

    public string OnText => $"Add new story flags (up to {BgdaExecutable.MoreFlagsMax})";

    /// <summary>The names, one a line, as typed.</summary>
    public string NamesText
    {
        get => _namesText;
        set
        {
            if (SetProperty(ref _namesText, value ?? "")) Edited();
        }
    }

    /// <summary>The names in the box: each line trimmed, empty lines left out.</summary>
    public IReadOnlyList<string> Names =>
        _namesText.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();

    /// <summary>Puts quest01 to quest45 in the box (the names the delivered builds have).</summary>
    public void UseDefaultNames()
    {
        if (!CanEditNames) return;
        NamesText = string.Join(Environment.NewLine, BgdaExecutable.MoreFlagsDefaultNames);
    }

    public string DefaultNamesText => $"Use {BgdaExecutable.MoreFlagsDefaultNames[0]} to {BgdaExecutable.MoreFlagsDefaultNames[^1]}";

    /// <summary>"12 of 45 names, 108 of 908 bytes of room for names".</summary>
    public string CountText
    {
        get
        {
            if (!_on) return "";
            var names = Names;
            var count = $"{names.Count} of {BgdaExecutable.MoreFlagsMax} names";
            if (names.Count > BgdaExecutable.MoreFlagsMax) return count;
            var (used, room) = BgdaExecutable.MoreFlagsNameRoom(names);
            return $"{count}, {used:N0} of {room:N0} bytes of room for names";
        }
    }

    /// <summary>Why the names can't be saved, or null.</summary>
    public string? Problem
    {
        get
        {
            if (!Usable || !_on) return null;
            return Names.Count == 0
                ? "Name at least one flag, or untick the box to take them out."
                : _exe.MoreFlagsNamesProblem(Names);
        }
    }

    /// <summary>The names in the file that saving takes out (renamed or removed), in its order.</summary>
    public IReadOnlyList<string> TakenOut => !InFile ? Array.Empty<string>()
        : !_on ? _loaded
        : _loaded.Where(f => !Names.Contains(f, StringComparer.Ordinal)).ToList();

    /// <summary>What a save loses with the names taken out, or null.</summary>
    public string? TakenOutText
    {
        get
        {
            var gone = TakenOut;
            if (!Usable || gone.Count == 0) return null;
            var them = gone.Count == 1 ? "it" : "them";
            return $"Saving takes out {Join(gone)}: a save that has {them} set loses {them} when it loads with the new executable, and " +
                   $"dialogue, objects or scripts that use {them} have nowhere to keep {them}. A renamed flag is a new one.";
        }
    }

    /// <summary>How much of the save's room the flags take.</summary>
    public string SaveRoomText
    {
        get
        {
            var n = _on ? Names.Count : 0;
            var spare = BgdaExecutable.MoreFlagsSaveRoom(2, 0);
            return $"The save keeps every flag in room its fixed part already has: {spare:N0} bytes spare with two heroes, enough for " +
                   $"{BgdaExecutable.MoreFlagsSaveMost} more flags without changing the save's size (three-player builds keep player 3 apart, " +
                   $"so the same). With {Plural.Of(n, "new flag")} it keeps {BgdaExecutable.MoreFlagsSaveRoom(2, n):N0} bytes spare. The patch " +
                   $"uses {BgdaExecutable.MoreFlagsStretchCount} stretches ({BgdaExecutable.MoreFlagsBytes:N0} bytes) of the unused game code the " +
                   "feats patch leaves free, which the feats patch leaves alone while it is in.";
        }
    }

    /// <summary>True when saving changes the executable's story flags.</summary>
    public bool Changed => Usable && (_on != InFile || _on && !Names.SequenceEqual(_loaded, StringComparer.Ordinal));

    /// <summary>One line on what saving does.</summary>
    public string StatusText
    {
        get
        {
            if (!Usable) return InFile ? "" : _state == MoreFlagsState.Unrecognized ? "WorldExplorer leaves the flag code as it is." : "";
            if (!Changed) return InFile ? "Saving keeps them as they are." : "";
            if (!_on) return "Taken out when you save: the game's own flags only.";
            return InFile ? "Changed when you save." : "Put in when you save.";
        }
    }

    // ═══════════════════════════════ saving ═══════════════════════════════

    /// <summary>
    /// What saving writes: the new flags (empty: take the patch out), or null when nothing changes. Throws
    /// <see cref="ArgumentException"/> naming the tab and the problem when the names can't be saved.
    /// </summary>
    public IReadOnlyList<string>? Read()
    {
        if (!Changed) return null;
        if (!_on) return Array.Empty<string>();
        if (Problem is { } problem) throw new ArgumentException("Story Flags: " + problem);
        return Names;
    }

    /// <summary>Writes what <see cref="Read"/> said (throws <see cref="InvalidOperationException"/> when the file can't take it).</summary>
    public void Apply(IReadOnlyList<string>? plan)
    {
        if (plan == null) return;
        _exe.SetMoreFlags(plan);
    }

    /// <summary>A line for the saved message about the flags, or null when they didn't change.</summary>
    public static string? SavedNote(IReadOnlyList<string>? plan) => plan switch
    {
        null => null,
        { Count: 0 } => $"{BgdaExecutable.MoreFlagsName}: taken out; the game's own flags only.",
        _ => $"{BgdaExecutable.MoreFlagsName}: {Join(plan)}. Levels, dialogue and scripts that use them need this executable."
    };

    /// <summary>Refreshes everything the box and the tick box feed.</summary>
    private void Edited()
    {
        OnPropertyChanged(nameof(On));
        OnPropertyChanged(nameof(Usable));
        OnPropertyChanged(nameof(CanEditNames));
        OnPropertyChanged(nameof(StateText));
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(Problem));
        OnPropertyChanged(nameof(TakenOutText));
        OnPropertyChanged(nameof(SaveRoomText));
        OnPropertyChanged(nameof(Changed));
        OnPropertyChanged(nameof(StatusText));
    }

    private static string Join(IReadOnlyList<string> names) =>
        names.Count < 2 ? string.Join("", names) : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1];
}
