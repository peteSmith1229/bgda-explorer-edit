// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/JetBlackEngineLib/Data/Dialogue/DialoguePlayer.cs
//
// Plays a dialogue tree as the game does, for the editor's preview: a node's line is shown; if one of its
// autolinks' conditions holds, the first such is followed at once (its action runs) and the next node's line
// is shown with it; otherwise the replies whose conditions hold are offered. A chosen reply's action runs,
// then its node starts, or the conversation ends (-1, or a node with no replies).
//
// Story flags start clear and change as #flag and !#flag actions run. A script function's result can't be
// known here: each is taken as true until it is set otherwise.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Data.Dialogue;

/// <summary>Where a conversation has got to.</summary>
/// <param name="Lines">The nodes shown now: the one started and the nodes its autolinks led on to.</param>
/// <param name="Replies">The replies of the last node that can be chosen (their numbers in the node).</param>
/// <param name="Effects">What the actions run on the way did, e.g. "sets cryptKey1".</param>
/// <param name="Ended">True when the conversation is over once these lines are shown.</param>
public sealed record DialogueStep(IReadOnlyList<int> Lines, IReadOnlyList<int> Replies, IReadOnlyList<string> Effects, bool Ended)
{
    /// <summary>The node whose replies are offered.</summary>
    public int Node => Lines.Count > 0 ? Lines[^1] : -1;
}

public sealed class DialoguePlayer
{
    /// <summary>The longest run of autolinks followed before the preview gives up (the game would hang).</summary>
    public const int MaxChain = 64;

    private readonly DialogueTree _tree;

    public DialoguePlayer(DialogueTree tree) => _tree = tree;

    /// <summary>The story flags as the conversation has left them (missing: clear).</summary>
    public Dictionary<string, bool> Flags { get; } = new();

    /// <summary>What each script function returns as a condition (missing: true).</summary>
    public Dictionary<string, bool> Functions { get; } = new();

    /// <summary>True when <paramref name="condition"/> holds now.</summary>
    public bool Holds(string condition)
    {
        var expression = DialogueAction.Parse(condition);
        return expression.Kind switch
        {
            DialogueActionKind.None => true,
            DialogueActionKind.FlagIsSet => Flags.GetValueOrDefault(expression.Name),
            DialogueActionKind.FlagIsClear => !Flags.GetValueOrDefault(expression.Name),
            DialogueActionKind.Function => Functions.GetValueOrDefault(expression.Name, true),
            _ => true
        };
    }

    /// <summary>Starts the conversation at <paramref name="node"/>.</summary>
    public DialogueStep Start(int node) => Enter(node, new List<string>());

    /// <summary>Chooses reply <paramref name="reply"/> of the step's last node.</summary>
    public DialogueStep Choose(DialogueStep step, int reply)
    {
        if (step.Ended || !step.Replies.Contains(reply)) throw new ArgumentException("That reply can't be chosen now.");
        var chosen = _tree.Nodes[step.Node].Replies[reply];
        var effects = new List<string>();
        Run(chosen.Action, effects);
        return chosen.Next < 0 || chosen.Next >= _tree.Nodes.Count
            ? new DialogueStep(Array.Empty<int>(), Array.Empty<int>(), effects, true)
            : Enter(chosen.Next, effects);
    }

    private DialogueStep Enter(int node, List<string> effects)
    {
        var lines = new List<int>();
        var at = node;
        while (true)
        {
            if (at < 0 || at >= _tree.Nodes.Count)
                return new DialogueStep(lines, Array.Empty<int>(), effects, true);
            lines.Add(at);
            var replies = _tree.Nodes[at].Replies;
            var link = replies.FindIndex(r => r.IsAutoLink && Holds(r.Condition));
            if (link < 0)
            {
                var offered = Enumerable.Range(0, replies.Count)
                    .Where(r => !replies[r].IsAutoLink && Holds(replies[r].Condition)).ToList();
                return new DialogueStep(lines, offered, effects, offered.Count == 0);
            }

            Run(replies[link].Action, effects);
            if (lines.Count >= MaxChain)
            {
                effects.Add("the autolinks go round in a circle: the game would hang here");
                return new DialogueStep(lines, Array.Empty<int>(), effects, true);
            }

            at = replies[link].Next;
        }
    }

    private void Run(string action, List<string> effects)
    {
        var expression = DialogueAction.Parse(action);
        switch (expression.Kind)
        {
            case DialogueActionKind.None:
                return;
            case DialogueActionKind.SetFlag:
                Flags[expression.Name] = true;
                break;
            case DialogueActionKind.ClearFlag:
                Flags[expression.Name] = false;
                break;
        }

        effects.Add(expression.Kind == DialogueActionKind.Function ? $"runs {expression.Name}()" : expression.Describe());
    }
}
