// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/JetBlackEngineLib/Data/Dialogue/DialogueAction.cs
//
// The little expressions in a dialogue reply's condition and action (and in objects' action=, key= and
// exclamationSc= properties). The game runs them all through one evaluator (FUN_00104520):
//
//   #flag     sets the story flag to 1               !#flag   sets it to 0
//   @flag     the flag's value (a condition)         !@flag   its opposite
//   name      runs that function of the level's script; its result is the condition
//   +level    goes to another level (as newWorld does)
//   =name     plays name.cut from the level's archive
//   *name     switches on the objects called name    !*name   switches them off
//   %t,m      a message box: title and message are text keys
//
// "!" in front of a function name doesn't negate it: the game looks for a function called "not<name>" with a
// line break on the end, finds none, and the result is -1 (true). So a condition is a flag test or a function,
// and a function returns 0 for false. "a:b" runs a, and keeps b to be run later (at 0x00326458); no shipped
// dialogue uses it, and it is kept as it is.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Data.Dialogue;

/// <summary>What a condition or action does.</summary>
public enum DialogueActionKind
{
    /// <summary>Nothing: an empty condition is always true.</summary>
    None,
    SetFlag,
    ClearFlag,
    FlagIsSet,
    FlagIsClear,
    /// <summary>Runs a function of the level's script.</summary>
    Function,
    ChangeLevel,
    Cutscene,
    SwitchOn,
    SwitchOff,
    Message,
    /// <summary>Anything else (kept as it is).</summary>
    Other
}

/// <summary>A condition or action, read from its text and written back the same.</summary>
public sealed record DialogueAction(DialogueActionKind Kind, string Name, string Message = "")
{
    public static readonly DialogueAction None = new(DialogueActionKind.None, "");

    /// <summary>The kinds offered for a reply's condition.</summary>
    public static readonly IReadOnlyList<DialogueActionKind> ConditionKinds = new[]
    {
        DialogueActionKind.None, DialogueActionKind.FlagIsSet, DialogueActionKind.FlagIsClear, DialogueActionKind.Function
    };

    /// <summary>The kinds offered for a reply's action.</summary>
    public static readonly IReadOnlyList<DialogueActionKind> ActionKinds = new[]
    {
        DialogueActionKind.None, DialogueActionKind.SetFlag, DialogueActionKind.ClearFlag, DialogueActionKind.Function,
        DialogueActionKind.ChangeLevel, DialogueActionKind.Cutscene, DialogueActionKind.SwitchOn,
        DialogueActionKind.SwitchOff, DialogueActionKind.Message
    };

    /// <summary>Reads a condition or action; anything not understood is <see cref="DialogueActionKind.Other"/>, kept as it is.</summary>
    public static DialogueAction Parse(string? text)
    {
        text ??= "";
        if (text.Length == 0) return None;
        var parsed = ParseKnown(text);
        return parsed != null && parsed.Text == text ? parsed : new DialogueAction(DialogueActionKind.Other, text);
    }

    private static DialogueAction? ParseKnown(string text)
    {
        if (text.Contains(':')) return null;
        var negated = text.StartsWith('!');
        var body = negated ? text[1..] : text;
        if (body.Length < 2 && !char.IsLetter(body.FirstOrDefault())) return null;
        var rest = body.Length > 0 ? body[1..] : "";
        switch (body.FirstOrDefault())
        {
            case '#': return new DialogueAction(negated ? DialogueActionKind.ClearFlag : DialogueActionKind.SetFlag, rest);
            case '@': return new DialogueAction(negated ? DialogueActionKind.FlagIsClear : DialogueActionKind.FlagIsSet, rest);
            case '*': return new DialogueAction(negated ? DialogueActionKind.SwitchOff : DialogueActionKind.SwitchOn, rest);
            case '+' when !negated: return new DialogueAction(DialogueActionKind.ChangeLevel, rest);
            case '=' when !negated: return new DialogueAction(DialogueActionKind.Cutscene, rest);
            case '%' when !negated:
            {
                var comma = rest.IndexOf(',');
                return comma < 0 ? null : new DialogueAction(DialogueActionKind.Message, rest[..comma], rest[(comma + 1)..]);
            }
        }

        return !negated && IsName(body) ? new DialogueAction(DialogueActionKind.Function, body) : null;
    }

    /// <summary>The text the game reads.</summary>
    public string Text => Kind switch
    {
        DialogueActionKind.None => "",
        DialogueActionKind.SetFlag => "#" + Name,
        DialogueActionKind.ClearFlag => "!#" + Name,
        DialogueActionKind.FlagIsSet => "@" + Name,
        DialogueActionKind.FlagIsClear => "!@" + Name,
        DialogueActionKind.Function => Name,
        DialogueActionKind.ChangeLevel => "+" + Name,
        DialogueActionKind.Cutscene => "=" + Name,
        DialogueActionKind.SwitchOn => "*" + Name,
        DialogueActionKind.SwitchOff => "!*" + Name,
        DialogueActionKind.Message => "%" + Name + "," + Message,
        _ => Name
    };

    /// <summary>True for the kinds that name a story flag.</summary>
    public bool UsesFlag => IsFlagKind(Kind);

    public static bool IsFlagKind(DialogueActionKind kind) => kind is DialogueActionKind.SetFlag or DialogueActionKind.ClearFlag
        or DialogueActionKind.FlagIsSet or DialogueActionKind.FlagIsClear;

    /// <summary>What the kind is called in the editor's lists.</summary>
    public static string KindTitle(DialogueActionKind kind, bool asCondition) => kind switch
    {
        DialogueActionKind.None => asCondition ? "Always" : "Nothing",
        DialogueActionKind.SetFlag => "Set a story flag",
        DialogueActionKind.ClearFlag => "Clear a story flag",
        DialogueActionKind.FlagIsSet => "If a story flag is set",
        DialogueActionKind.FlagIsClear => "If a story flag is clear",
        DialogueActionKind.Function => asCondition ? "If a script function says so" : "Run a script function",
        DialogueActionKind.ChangeLevel => "Go to a level",
        DialogueActionKind.Cutscene => "Play a cutscene",
        DialogueActionKind.SwitchOn => "Switch objects on",
        DialogueActionKind.SwitchOff => "Switch objects off",
        DialogueActionKind.Message => "Show a message box",
        _ => "Other (as typed)"
    };

    /// <summary>What the name box holds for the kind, e.g. "flag".</summary>
    public static string NameLabel(DialogueActionKind kind) => kind switch
    {
        DialogueActionKind.SetFlag or DialogueActionKind.ClearFlag or DialogueActionKind.FlagIsSet
            or DialogueActionKind.FlagIsClear => "flag",
        DialogueActionKind.Function => "function",
        DialogueActionKind.ChangeLevel => "level",
        DialogueActionKind.Cutscene => "cutscene",
        DialogueActionKind.SwitchOn or DialogueActionKind.SwitchOff => "callName",
        DialogueActionKind.Message => "title key",
        _ => "text"
    };

    /// <summary>A plain-English description, e.g. "sets mine1Clear" or "if mine1Clear is set".</summary>
    public string Describe() => Kind switch
    {
        DialogueActionKind.None => "",
        DialogueActionKind.SetFlag => $"sets {Name}",
        DialogueActionKind.ClearFlag => $"clears {Name}",
        DialogueActionKind.FlagIsSet => $"if {Name} is set",
        DialogueActionKind.FlagIsClear => $"if {Name} is clear",
        DialogueActionKind.Function => $"{Name}()",
        DialogueActionKind.ChangeLevel => $"goes to {Name}",
        DialogueActionKind.Cutscene => $"plays {Name}.cut",
        DialogueActionKind.SwitchOn => $"switches on {Name}",
        DialogueActionKind.SwitchOff => $"switches off {Name}",
        DialogueActionKind.Message => $"message {Name}: {Message}",
        _ => Name
    };

    /// <summary>Why the expression can't be used, or null when it can.</summary>
    public string? Problem(bool asCondition)
    {
        if (Kind == DialogueActionKind.None) return null;
        if (Kind == DialogueActionKind.Other) return DialogueTree.CheckFieldText(Name, DialogueTree.MaxConditionLength);
        if (Name.Length == 0) return $"Enter the {NameLabel(Kind)}.";
        if (!IsName(Name)) return $"The {NameLabel(Kind)} can have letters, digits and _ only.";
        if (Kind == DialogueActionKind.Message && !IsName(Message)) return "The message key can have letters, digits and _ only.";
        if (Text.Length > DialogueTree.MaxConditionLength) return $"Up to {DialogueTree.MaxConditionLength} characters in all.";
        if (asCondition && !ConditionKinds.Contains(Kind) && Kind != DialogueActionKind.Other)
            return "Only a flag test or a script function can be a condition.";
        return null;
    }

    /// <summary>True for a name the game can look up: letters, digits and _, not starting with a digit.</summary>
    public static bool IsName(string text) => text.Length > 0 && !char.IsDigit(text[0]) &&
                                              text.All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_');
}
