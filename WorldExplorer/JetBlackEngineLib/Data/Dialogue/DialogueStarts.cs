// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/JetBlackEngineLib/Data/Dialogue/DialogueStarts.cs
//
// Where a level's script starts a dialogue tree: its startDialog(speaker, file, node) calls. A tree has no
// start node of its own; each call names the node it begins at (Lortimer's talk function in the Tavern starts
// drunk.dbin at node 10 or at one of nodes 0-8). A node no call starts and no reply leads to is never seen.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.Linq;
using JetBlackEngineLib.Data.Scripting;

namespace JetBlackEngineLib.Data.Dialogue;

/// <summary>A startDialog call: the script function it is in, the speaker's callName, and the node (null when computed).</summary>
public sealed record DialogueStart(string Function, string Speaker, int? Node)
{
    public string Describe() => $"{(Function.Length > 0 ? Function : "(top level)")}: {Speaker}" +
                                (Node is { } n ? $", node {n}" : ", a node it works out");
}

public static class DialogueStarts
{
    /// <summary>The calls in <paramref name="script"/> that start the tree <paramref name="treeFile"/> (each once).</summary>
    public static IReadOnlyList<DialogueStart> Find(EditableScript script, string treeFile)
    {
        var starts = new List<DialogueStart>();
        foreach (var call in script.Calls.Where(c => c.Name == "startDialog" && c.Arguments.Count >= 3))
        {
            var file = call.Arguments[1];
            if (file.Kind == ScriptValueKind.Computed || !string.Equals(file.Text, treeFile, StringComparison.OrdinalIgnoreCase))
                continue;
            var node = call.Arguments[2];
            starts.Add(new DialogueStart(call.Function, call.Arguments[0].Text ?? "?",
                node.Kind == ScriptValueKind.Computed ? null : node.Value));
        }

        return starts.Distinct().ToList();
    }

    /// <summary>The dialogue trees <paramref name="script"/> starts, by file name.</summary>
    public static IEnumerable<string> TreesStarted(EditableScript script) =>
        script.Calls.Where(c => c.Name == "startDialog" && c.Arguments.Count >= 3 && c.Arguments[1].Kind != ScriptValueKind.Computed)
            .Select(c => c.Arguments[1].Text ?? "").Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase);
}
