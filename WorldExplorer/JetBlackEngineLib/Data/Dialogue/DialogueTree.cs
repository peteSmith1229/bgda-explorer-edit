// ═══════════════════════════════════════════════════════════════════════════════
// NEW FILE: WorldExplorer/JetBlackEngineLib/Data/Dialogue/DialogueTree.cs
//
// Dark Alliance's dialogue trees (.dbin, in a level's archive). A tree is a run of 0x444-byte nodes, and a
// script starts a conversation at one of them: startDialog("Lortimer", "drunk.dbin", 10).
//
//   +0x000  voice clip (.vag), 32 bytes; empty = a silent line
//   +0x020  face animation (.anm), 31 bytes
//   +0x03F  node 0 only: the number of nodes
//   +0x040  text key, 16 bytes (looked up in the level's .uni files, like all text)
//   +0x050  number of replies (up to 12)
//   +0x054  the replies, 0x54 bytes each:
//             +0x00 text key (16)   +0x10 condition (32)   +0x30 action (32)   +0x50 next node (s32, -1 ends)
//
// Everything unused is zero, so a tree read and written again is byte for byte the same (all 25 shipped trees;
// OLD.GOB's early trees are malformed and can't be read). A reply is shown only when its condition is empty
// or true; its action runs when it is chosen, then the next node starts. A reply keyed "autolink" isn't shown:
// the first one whose condition holds is followed at once, and the text of the whole chain is shown together.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace JetBlackEngineLib.Data.Dialogue;

/// <summary>One answer the heroes can give (or an autolink), and where it leads.</summary>
public sealed class DialogueReply
{
    /// <summary>The reply's text key, or <see cref="DialogueTree.AutoLinkKey"/>.</summary>
    public string TextKey { get; set; } = "";

    /// <summary>Shown only when this is true (see <see cref="DialogueAction"/>); empty: always.</summary>
    public string Condition { get; set; } = "";

    /// <summary>Runs when the reply is chosen; empty: nothing.</summary>
    public string Action { get; set; } = "";

    /// <summary>The node that follows, or -1 to end the conversation.</summary>
    public int Next { get; set; } = -1;

    public bool IsAutoLink => TextKey == DialogueTree.AutoLinkKey;

    public DialogueReply Clone() => new() { TextKey = TextKey, Condition = Condition, Action = Action, Next = Next };
}

/// <summary>One line a character says, and the replies to it.</summary>
public sealed class DialogueNode
{
    /// <summary>The voice clip (.vag) played with the line, or empty.</summary>
    public string Voice { get; set; } = "";

    /// <summary>The face animation (.anm) played with the line, or empty.</summary>
    public string Face { get; set; } = "";

    /// <summary>The line's text key.</summary>
    public string TextKey { get; set; } = "";

    public List<DialogueReply> Replies { get; } = new();

    public DialogueNode Clone()
    {
        var node = new DialogueNode { Voice = Voice, Face = Face, TextKey = TextKey };
        node.Replies.AddRange(Replies.Select(r => r.Clone()));
        return node;
    }
}

/// <summary>A dialogue tree (.dbin).</summary>
public sealed class DialogueTree
{
    public const int NodeSize = 0x444;
    public const int ReplySize = 0x54;
    public const int MaxReplies = 12;
    public const int MaxNodes = 255;

    /// <summary>The longest texts the fields hold (each ends with a zero byte).</summary>
    public const int MaxVoiceLength = 31, MaxFaceLength = 30, MaxKeyLength = 15, MaxConditionLength = 31, MaxActionLength = 31;

    /// <summary>A reply with this key is followed by itself instead of being shown.</summary>
    public const string AutoLinkKey = "autolink";

    private const int VoiceAt = 0x00, FaceAt = 0x20, CountAt = 0x3F, KeyAt = 0x40, ReplyCountAt = 0x50, RepliesAt = 0x54;
    private const int ReplyKeyAt = 0x00, ConditionAt = 0x10, ActionAt = 0x30, NextAt = 0x50;

    public List<DialogueNode> Nodes { get; } = new();

    /// <summary>A tree of one node with the line <paramref name="textKey"/> and no replies.</summary>
    public static DialogueTree Create(string textKey)
    {
        var tree = new DialogueTree();
        tree.Nodes.Add(new DialogueNode { TextKey = textKey });
        return tree;
    }

    /// <summary>Reads a tree; throws <see cref="InvalidDataException"/> when it isn't one.</summary>
    public static DialogueTree Read(byte[] data)
    {
        if (data.Length == 0 || data.Length % NodeSize != 0)
            throw new InvalidDataException($"Not a dialogue tree: {data.Length} bytes isn't a whole number of 0x{NodeSize:X}-byte nodes.");
        var count = data.Length / NodeSize;
        if (count > MaxNodes) throw new InvalidDataException($"Not a dialogue tree: {count} nodes (the most is {MaxNodes}).");

        var tree = new DialogueTree();
        for (var i = 0; i < count; i++)
        {
            var at = i * NodeSize;
            var node = new DialogueNode
            {
                Voice = Text(data, at + VoiceAt, 32),
                Face = Text(data, at + FaceAt, 31),
                TextKey = Text(data, at + KeyAt, 16)
            };
            var replies = BitConverter.ToInt32(data, at + ReplyCountAt);
            if (replies < 0 || replies > MaxReplies)
                throw new InvalidDataException($"Not a readable dialogue tree: node {i} has {replies} replies (the most is {MaxReplies}).");
            for (var r = 0; r < replies; r++)
            {
                var ra = at + RepliesAt + r * ReplySize;
                node.Replies.Add(new DialogueReply
                {
                    TextKey = Text(data, ra + ReplyKeyAt, 16),
                    Condition = Text(data, ra + ConditionAt, 32),
                    Action = Text(data, ra + ActionAt, 32),
                    Next = BitConverter.ToInt32(data, ra + NextAt)
                });
            }

            tree.Nodes.Add(node);
        }

        return tree;
    }

    /// <summary>The tree's bytes; throws <see cref="ArgumentException"/> when <see cref="Problems"/> has errors.</summary>
    public byte[] ToArray()
    {
        if (Errors().FirstOrDefault() is { } error) throw new ArgumentException(error);
        var data = new byte[Nodes.Count * NodeSize];
        for (var i = 0; i < Nodes.Count; i++)
        {
            var at = i * NodeSize;
            var node = Nodes[i];
            Put(data, at + VoiceAt, node.Voice);
            Put(data, at + FaceAt, node.Face);
            Put(data, at + KeyAt, node.TextKey);
            BitConverter.GetBytes(node.Replies.Count).CopyTo(data, at + ReplyCountAt);
            for (var r = 0; r < node.Replies.Count; r++)
            {
                var ra = at + RepliesAt + r * ReplySize;
                var reply = node.Replies[r];
                Put(data, ra + ReplyKeyAt, reply.TextKey);
                Put(data, ra + ConditionAt, reply.Condition);
                Put(data, ra + ActionAt, reply.Action);
                BitConverter.GetBytes(reply.Next).CopyTo(data, ra + NextAt);
            }
        }

        data[CountAt] = (byte)Nodes.Count;
        return data;
    }

    public DialogueTree Clone()
    {
        var tree = new DialogueTree();
        tree.Nodes.AddRange(Nodes.Select(n => n.Clone()));
        return tree;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Checks
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>What would stop the tree being written: too many nodes or replies, texts too long, links to no node.</summary>
    public IEnumerable<string> Errors()
    {
        if (Nodes.Count == 0) yield return "A tree needs at least one node.";
        if (Nodes.Count > MaxNodes) yield return $"A tree can have up to {MaxNodes} nodes.";
        for (var i = 0; i < Nodes.Count; i++)
        {
            var node = Nodes[i];
            foreach (var p in CheckField($"Node {i}'s voice clip", node.Voice, MaxVoiceLength)) yield return p;
            foreach (var p in CheckField($"Node {i}'s face animation", node.Face, MaxFaceLength)) yield return p;
            foreach (var p in CheckField($"Node {i}'s text key", node.TextKey, MaxKeyLength)) yield return p;
            if (node.Replies.Count > MaxReplies) yield return $"Node {i} has {node.Replies.Count} replies (the most is {MaxReplies}).";
            for (var r = 0; r < node.Replies.Count; r++)
            {
                var reply = node.Replies[r];
                var name = $"Node {i}, reply {r + 1}";
                foreach (var p in CheckField($"{name}'s text key", reply.TextKey, MaxKeyLength)) yield return p;
                foreach (var p in CheckField($"{name}'s condition", reply.Condition, MaxConditionLength)) yield return p;
                foreach (var p in CheckField($"{name}'s action", reply.Action, MaxActionLength)) yield return p;
                if (reply.Next != -1 && (reply.Next < 0 || reply.Next >= Nodes.Count))
                    yield return $"{name} leads to node {reply.Next}, which isn't in the tree.";
            }
        }
    }

    /// <summary>
    /// What would go wrong in the game though the tree can be written: empty text keys, a node whose only way
    /// on is an autolink that can fail, and an autolink whose chain comes back round to its own node.
    /// </summary>
    public IEnumerable<string> Warnings()
    {
        for (var i = 0; i < Nodes.Count; i++)
        {
            var node = Nodes[i];
            if (node.TextKey.Length == 0) yield return $"Node {i} has no text key: the game would show \"NF:\".";
            for (var r = 0; r < node.Replies.Count; r++)
            {
                if (node.Replies[r].TextKey.Length == 0)
                    yield return $"Node {i}, reply {r + 1} has no text key: the game would show \"NF:\".";
            }

            if (AutoLinkLoops(i)) yield return $"Node {i}'s autolinks lead round in a circle: the game would never stop.";
        }
    }

    /// <summary>Why <paramref name="text"/> can't go in a field of <paramref name="maxLength"/> characters, or null.</summary>
    public static string? CheckFieldText(string text, int maxLength)
    {
        if (text.Length > maxLength) return $"up to {maxLength} characters";
        if (text.Any(c => c < 0x20 || c > 0x7E)) return "letters, digits and plain punctuation only";
        return null;
    }

    private static IEnumerable<string> CheckField(string what, string text, int maxLength)
    {
        if (CheckFieldText(text, maxLength) is { } problem) yield return $"{what} \"{text}\": {problem}.";
    }

    /// <summary>True when following the first autolink of each node from <paramref name="start"/> comes back to a node already passed.</summary>
    private bool AutoLinkLoops(int start)
    {
        var seen = new HashSet<int>();
        var at = start;
        while (at >= 0 && at < Nodes.Count && seen.Add(at))
        {
            var links = Nodes[at].Replies.Where(r => r.IsAutoLink).ToList();
            // Only a chain every step of which must be taken is certain to loop.
            if (links.Count != 1 || links[0].Condition.Length > 0) return false;
            at = links[0].Next;
        }

        return at >= 0 && at < Nodes.Count;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Editing
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>Adds <paramref name="node"/> at the end and returns its number.</summary>
    public int AddNode(DialogueNode node)
    {
        Nodes.Add(node);
        return Nodes.Count - 1;
    }

    /// <summary>
    /// Removes node <paramref name="index"/>. Replies that led to it end the conversation instead, and the links
    /// to later nodes follow them down one. A script's startDialog numbers aren't changed: see
    /// <see cref="RenumberedAfterRemove"/>.
    /// </summary>
    public void RemoveNode(int index)
    {
        if (index < 0 || index >= Nodes.Count) throw new ArgumentOutOfRangeException(nameof(index));
        Nodes.RemoveAt(index);
        foreach (var reply in Nodes.SelectMany(n => n.Replies))
        {
            reply.Next = RenumberedAfterRemove(reply.Next, index);
        }
    }

    /// <summary>The number node <paramref name="node"/> has once node <paramref name="removed"/> is gone (-1 for itself).</summary>
    public static int RenumberedAfterRemove(int node, int removed) =>
        node == removed ? -1 : node > removed ? node - 1 : node;

    /// <summary>Puts node <paramref name="from"/> at <paramref name="to"/>, keeping every link pointing at the same node.</summary>
    public void MoveNode(int from, int to)
    {
        if (from < 0 || from >= Nodes.Count) throw new ArgumentOutOfRangeException(nameof(from));
        if (to < 0 || to >= Nodes.Count) throw new ArgumentOutOfRangeException(nameof(to));
        if (from == to) return;
        var node = Nodes[from];
        Nodes.RemoveAt(from);
        Nodes.Insert(to, node);
        foreach (var reply in Nodes.SelectMany(n => n.Replies))
        {
            reply.Next = RenumberedAfterMove(reply.Next, from, to);
        }
    }

    /// <summary>The number node <paramref name="node"/> has once node <paramref name="from"/> is moved to <paramref name="to"/>.</summary>
    public static int RenumberedAfterMove(int node, int from, int to)
    {
        if (node < 0) return node;
        if (node == from) return to;
        if (from < to && node > from && node <= to) return node - 1;
        if (to < from && node >= to && node < from) return node + 1;
        return node;
    }

    /// <summary>The nodes that lead to node <paramref name="index"/>: (node, reply) pairs.</summary>
    public IEnumerable<(int Node, int Reply)> LinksTo(int index)
    {
        for (var i = 0; i < Nodes.Count; i++)
        {
            for (var r = 0; r < Nodes[i].Replies.Count; r++)
            {
                if (Nodes[i].Replies[r].Next == index) yield return (i, r);
            }
        }
    }

    /// <summary>Every node that can be reached from <paramref name="starts"/>, by any reply.</summary>
    public HashSet<int> Reachable(IEnumerable<int> starts)
    {
        var seen = new HashSet<int>();
        var todo = new Stack<int>(starts.Where(s => s >= 0 && s < Nodes.Count));
        while (todo.Count > 0)
        {
            var at = todo.Pop();
            if (!seen.Add(at)) continue;
            foreach (var reply in Nodes[at].Replies)
            {
                if (reply.Next >= 0 && reply.Next < Nodes.Count) todo.Push(reply.Next);
            }
        }

        return seen;
    }

    /// <summary>Every text key the tree uses (lines and replies, not autolinks), in node order, once each.</summary>
    public IEnumerable<string> TextKeys()
    {
        var seen = new HashSet<string>();
        foreach (var node in Nodes)
        {
            if (node.TextKey.Length > 0 && seen.Add(node.TextKey)) yield return node.TextKey;
            foreach (var reply in node.Replies)
            {
                if (!reply.IsAutoLink && reply.TextKey.Length > 0 && seen.Add(reply.TextKey)) yield return reply.TextKey;
            }
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Bytes
    // ─────────────────────────────────────────────────────────────────────────

    private static string Text(byte[] data, int at, int size)
    {
        var end = Array.IndexOf(data, (byte)0, at, size);
        return Encoding.Latin1.GetString(data, at, (end < 0 ? at + size : end) - at);
    }

    private static void Put(byte[] data, int at, string text) => Encoding.Latin1.GetBytes(text).CopyTo(data, at);

    /// <summary>A short description for the Details view: every node, its line and its replies.</summary>
    public string Describe(Func<string, string?>? text = null)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < Nodes.Count; i++)
        {
            var node = Nodes[i];
            sb.Append($"Node {i}: {node.TextKey}");
            if (text?.Invoke(node.TextKey) is { } line) sb.Append($"  \"{line}\"");
            sb.AppendLine();
            if (node.Voice.Length > 0) sb.AppendLine($"    voice {node.Voice}");
            if (node.Face.Length > 0) sb.AppendLine($"    face {node.Face}");
            foreach (var reply in node.Replies)
            {
                sb.Append("    → ");
                sb.Append(reply.IsAutoLink ? "(autolink)" : reply.TextKey);
                if (!reply.IsAutoLink && text?.Invoke(reply.TextKey) is { } said) sb.Append($" \"{said}\"");
                if (reply.Condition.Length > 0) sb.Append($"  if {reply.Condition}");
                if (reply.Action.Length > 0) sb.Append($"  do {reply.Action}");
                sb.AppendLine(reply.Next < 0 ? "  → end" : $"  → node {reply.Next}");
            }
        }

        return sb.ToString();
    }
}
