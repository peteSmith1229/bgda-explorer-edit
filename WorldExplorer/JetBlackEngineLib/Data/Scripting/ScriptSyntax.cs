using System.Globalization;
using System.Text;

namespace JetBlackEngineLib.Data.Scripting;

/// <summary>A problem found in script source: where it is (1-based line and column) and what it is.</summary>
public sealed record ScriptDiagnostic(int Line, int Column, string Message, bool IsWarning = false)
{
    public override string ToString() => $"{(IsWarning ? "Warning" : "Error")} at line {Line}, column {Column}: {Message}";
}

// ─────────────────────────────────────────────────────────────────────────────
// Tokens
// ─────────────────────────────────────────────────────────────────────────────

internal enum TokenKind
{
    Name,
    Number,
    Text,
    Symbol,
    End
}

internal readonly record struct Token(TokenKind Kind, string Text, int Value, int Line, int Column)
{
    public bool Is(string symbol) => Kind is TokenKind.Symbol or TokenKind.Name && Text == symbol;

    public string Describe() => Kind switch
    {
        TokenKind.End => "the end of the code",
        TokenKind.Text => $"\"{Text}\"",
        _ => $"'{Text}'"
    };
}

internal sealed class ScriptSyntaxException : Exception
{
    public ScriptSyntaxException(int line, int column, string message) : base(message)
    {
        Line = line;
        Column = column;
    }

    public int Line { get; }
    public int Column { get; }
}

/// <summary>Splits script source into tokens: names, numbers, "text", symbols; // and /* */ comments are skipped.</summary>
internal static class ScriptLexer
{
    private static readonly string[] Symbols =
    {
        "<<=", ">>=", "++", "--", "+=", "-=", "*=", "/=", "%=", "&=", "|=", "^=", "<<", ">>", "<=", ">=", "==", "!=",
        "&&", "||", "+", "-", "*", "/", "%", "&", "|", "^", "~", "!", "<", ">", "=", "(", ")", "{", "}", ",", ";",
        "?", ":"
    };

    public static List<Token> Tokenize(string source)
    {
        var tokens = new List<Token>();
        var line = 1;
        var lineStart = 0;
        var i = 0;
        while (i < source.Length)
        {
            var c = source[i];
            var column = i - lineStart + 1;
            if (c == '\n')
            {
                line++;
                i++;
                lineStart = i;
                continue;
            }

            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            if (c == '/' && i + 1 < source.Length && source[i + 1] == '/')
            {
                while (i < source.Length && source[i] != '\n') i++;
                continue;
            }

            if (c == '/' && i + 1 < source.Length && source[i + 1] == '*')
            {
                var startLine = line;
                i += 2;
                while (i < source.Length && !(source[i] == '*' && i + 1 < source.Length && source[i + 1] == '/'))
                {
                    if (source[i] == '\n')
                    {
                        line++;
                        lineStart = i + 1;
                    }

                    i++;
                }

                if (i >= source.Length) throw new ScriptSyntaxException(startLine, column, "This comment isn't closed with */.");
                i += 2;
                continue;
            }

            if (char.IsAsciiLetter(c) || c == '_')
            {
                var start = i;
                while (i < source.Length && (char.IsAsciiLetterOrDigit(source[i]) || source[i] == '_')) i++;
                tokens.Add(new Token(TokenKind.Name, source[start..i], 0, line, column));
                continue;
            }

            if (char.IsAsciiDigit(c))
            {
                var start = i;
                while (i < source.Length && (char.IsAsciiLetterOrDigit(source[i]) || source[i] == '_')) i++;
                var text = source[start..i];
                tokens.Add(new Token(TokenKind.Number, text, ParseNumber(text, line, column), line, column));
                continue;
            }

            if (c == '"')
            {
                var text = ReadQuoted(source, ref i, '"', line, column);
                var odd = text.FirstOrDefault(ch => ch is < ' ' or > '~' && ch is not '\n' and not '\t');
                if (odd != default)
                {
                    throw new ScriptSyntaxException(line, column,
                        $"Text in a script is plain letters, digits and punctuation: '{odd}' can't be used.");
                }

                tokens.Add(new Token(TokenKind.Text, text, 0, line, column));
                continue;
            }

            if (c == '\'')
            {
                var text = ReadQuoted(source, ref i, '\'', line, column);
                if (text.Length != 1) throw new ScriptSyntaxException(line, column, "A character in quotes ('a') is one character.");
                tokens.Add(new Token(TokenKind.Number, $"'{text}'", text[0], line, column));
                continue;
            }

            var symbol = Symbols.FirstOrDefault(s => string.CompareOrdinal(source, i, s, 0, s.Length) == 0);
            if (symbol == null)
            {
                throw new ScriptSyntaxException(line, column, $"'{c}' can't be used here.");
            }

            tokens.Add(new Token(TokenKind.Symbol, symbol, 0, line, column));
            i += symbol.Length;
        }

        tokens.Add(new Token(TokenKind.End, "", 0, line, i - lineStart + 1));
        return tokens;
    }

    private static int ParseNumber(string text, int line, int column)
    {
        var digits = text.Replace("_", "");
        bool ok;
        ulong value;
        if (digits.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            ok = ulong.TryParse(digits[2..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value);
        }
        else
        {
            ok = ulong.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out value);
        }

        if (!ok) throw new ScriptSyntaxException(line, column, $"'{text}' isn't a number.");
        if (value > uint.MaxValue) throw new ScriptSyntaxException(line, column, $"{text} is too big: numbers are 32-bit.");
        return unchecked((int)(uint)value);
    }

    private static string ReadQuoted(string source, ref int i, char quote, int line, int column)
    {
        var text = new StringBuilder();
        i++;
        while (true)
        {
            if (i >= source.Length || source[i] == '\n')
            {
                throw new ScriptSyntaxException(line, column, $"This text isn't closed with {quote}.");
            }

            var c = source[i++];
            if (c == quote) return text.ToString();
            if (c != '\\')
            {
                text.Append(c);
                continue;
            }

            if (i >= source.Length) continue;
            var escaped = source[i++];
            text.Append(escaped switch
            {
                'n' => '\n',
                't' => '\t',
                '0' => '\0',
                _ => escaped
            });
        }
    }
}

// ─────────────────────────────────────────────────────────────────────────────
// Syntax tree
// ─────────────────────────────────────────────────────────────────────────────

internal abstract class SyntaxNode
{
    public int Line { get; init; }
    public int Column { get; init; }
}

internal abstract class Expr : SyntaxNode
{
}

internal sealed class NumberExpr : Expr
{
    public int Value { get; init; }
}

internal sealed class TextExpr : Expr
{
    public string Value { get; init; } = "";
}

internal sealed class NameExpr : Expr
{
    public string Name { get; init; } = "";
}

internal sealed class CallExpr : Expr
{
    public string Name { get; init; } = "";
    public List<Expr> Arguments { get; init; } = new();
}

internal sealed class UnaryExpr : Expr
{
    public string Operator { get; init; } = "";
    public Expr Operand { get; init; } = null!;
}

internal sealed class BinaryExpr : Expr
{
    public string Operator { get; init; } = "";
    public Expr Left { get; init; } = null!;
    public Expr Right { get; init; } = null!;
}

internal sealed class ConditionalExpr : Expr
{
    public Expr Condition { get; init; } = null!;
    public Expr WhenTrue { get; init; } = null!;
    public Expr WhenFalse { get; init; } = null!;
}

internal abstract class Stmt : SyntaxNode
{
}

internal sealed class BlockStmt : Stmt
{
    public List<Stmt> Statements { get; init; } = new();
}

internal sealed record Declarator(string Name, Expr? Value, int Line, int Column);

internal sealed class LocalStmt : Stmt
{
    public List<Declarator> Variables { get; init; } = new();
}

internal sealed class CallStmt : Stmt
{
    public CallExpr Call { get; init; } = null!;
}

internal sealed class AssignStmt : Stmt
{
    public string Name { get; init; } = "";

    /// <summary>"=", or a compound operator such as "+=".</summary>
    public string Operator { get; init; } = "=";

    public Expr Value { get; init; } = null!;
}

internal sealed class StepStmt : Stmt
{
    public string Name { get; init; } = "";
    public bool Increment { get; init; }
}

internal sealed class IfStmt : Stmt
{
    public Expr Condition { get; init; } = null!;
    public Stmt Then { get; init; } = null!;
    public Stmt? Else { get; init; }
}

internal sealed class WhileStmt : Stmt
{
    public Expr Condition { get; init; } = null!;
    public Stmt Body { get; init; } = null!;
}

internal sealed class DoStmt : Stmt
{
    public Stmt Body { get; init; } = null!;
    public Expr Condition { get; init; } = null!;
}

internal sealed class ForStmt : Stmt
{
    public Stmt? Init { get; init; }
    public Expr? Condition { get; init; }
    public Stmt? Step { get; init; }
    public Stmt Body { get; init; } = null!;
}

internal sealed record CaseLabel(Expr? Value, int Line, int Column);

internal sealed class SwitchSection
{
    public List<CaseLabel> Labels { get; } = new();
    public List<Stmt> Body { get; } = new();
}

internal sealed class SwitchStmt : Stmt
{
    public Expr Value { get; init; } = null!;
    public List<SwitchSection> Sections { get; init; } = new();
}

internal sealed class BreakStmt : Stmt
{
}

internal sealed class ContinueStmt : Stmt
{
}

internal sealed class ReturnStmt : Stmt
{
    public Expr? Value { get; init; }
}

internal sealed class EmptyStmt : Stmt
{
}

internal sealed class GlobalDecl : SyntaxNode
{
    public string Name { get; init; } = "";
    public Expr? Value { get; init; }
    public bool IsConst { get; init; }
}

internal sealed record ParameterDecl(string Name, int Line, int Column);

internal sealed class FunctionDecl : SyntaxNode
{
    public string Name { get; init; } = "";
    public bool IsVoid { get; init; }
    public bool Replaces { get; init; }
    public List<ParameterDecl> Parameters { get; init; } = new();
    public BlockStmt Body { get; init; } = null!;
}

internal sealed class ProgramSyntax
{
    public List<GlobalDecl> Globals { get; } = new();
    public List<FunctionDecl> Functions { get; } = new();
}

// ─────────────────────────────────────────────────────────────────────────────
// Parser
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>Reads script source into a <see cref="ProgramSyntax"/>; stops at the first syntax error.</summary>
internal sealed class ScriptParser
{
    public static readonly HashSet<string> Keywords = new(StringComparer.Ordinal)
    {
        "int", "void", "const", "replace", "if", "else", "while", "do", "for", "switch", "case", "default", "break",
        "continue", "return", "true", "false"
    };

    private static readonly string[] AssignOperators =
        { "=", "+=", "-=", "*=", "/=", "%=", "&=", "|=", "^=", "<<=", ">>=" };

    private static readonly string[][] BinaryLevels =
    {
        new[] { "||" }, new[] { "&&" }, new[] { "|" }, new[] { "^" }, new[] { "&" }, new[] { "==", "!=" },
        new[] { "<", "<=", ">", ">=" }, new[] { "<<", ">>" }, new[] { "+", "-" }, new[] { "*", "/", "%" }
    };

    private readonly List<Token> _tokens;
    private int _at;

    private ScriptParser(List<Token> tokens) => _tokens = tokens;

    public static ProgramSyntax Parse(string source) => new ScriptParser(ScriptLexer.Tokenize(source)).ParseProgram();

    private Token Peek(int ahead = 0) => _tokens[Math.Min(_at + ahead, _tokens.Count - 1)];
    private Token Next() => _tokens[Math.Min(_at++, _tokens.Count - 1)];

    private bool Accept(string symbol)
    {
        if (!Peek().Is(symbol)) return false;
        _at++;
        return true;
    }

    private Token Expect(string symbol, string what)
    {
        var token = Peek();
        if (!token.Is(symbol)) throw Error(token, $"Expected {what} before {token.Describe()}.");
        return Next();
    }

    private Token ExpectName(string what)
    {
        var token = Peek();
        if (token.Kind != TokenKind.Name || Keywords.Contains(token.Text))
        {
            throw Error(token, $"Expected {what} before {token.Describe()}.");
        }

        return Next();
    }

    private static ScriptSyntaxException Error(Token at, string message) => new(at.Line, at.Column, message);

    private ProgramSyntax ParseProgram()
    {
        var program = new ProgramSyntax();
        while (Peek().Kind != TokenKind.End)
        {
            var start = Peek();
            if (Accept("const"))
            {
                Accept("int");
                do
                {
                    var name = ExpectName("a constant's name");
                    Expect("=", "'=' and the constant's value");
                    program.Globals.Add(new GlobalDecl
                    {
                        Name = name.Text, Value = ParseExpression(), IsConst = true, Line = name.Line, Column = name.Column
                    });
                } while (Accept(","));

                Expect(";", "';'");
                continue;
            }

            var replaces = Accept("replace");
            var typeToken = Peek();
            if (!Accept("int") && !Accept("void"))
            {
                throw Error(start, $"Expected 'int', 'void' or 'const' to start a variable or function, not {start.Describe()}.");
            }

            var isVoid = typeToken.Text == "void";
            var first = ExpectName(replaces || isVoid ? "the function's name" : "a name");
            if (Peek().Is("("))
            {
                program.Functions.Add(ParseFunction(first, isVoid, replaces));
                continue;
            }

            if (replaces || isVoid)
            {
                throw Error(Peek(), $"Expected '(' after the function's name, not {Peek().Describe()}.");
            }

            var nameToken = first;
            while (true)
            {
                Expr? value = Accept("=") ? ParseExpression() : null;
                program.Globals.Add(new GlobalDecl
                {
                    Name = nameToken.Text, Value = value, Line = nameToken.Line, Column = nameToken.Column
                });
                if (!Accept(",")) break;
                nameToken = ExpectName("a variable's name");
            }

            Expect(";", "';'");
        }

        return program;
    }

    private FunctionDecl ParseFunction(Token name, bool isVoid, bool replaces)
    {
        Expect("(", "'('");
        var parameters = new List<ParameterDecl>();
        if (!Peek().Is(")") && !(Peek().Is("void") && Peek(1).Is(")")))
        {
            do
            {
                Expect("int", "'int' and the parameter's name");
                var parameter = ExpectName("the parameter's name");
                parameters.Add(new ParameterDecl(parameter.Text, parameter.Line, parameter.Column));
            } while (Accept(","));
        }
        else
        {
            Accept("void");
        }

        Expect(")", "')'");
        if (!Peek().Is("{")) throw Error(Peek(), $"Expected the function's body in {{ }} before {Peek().Describe()}.");
        return new FunctionDecl
        {
            Name = name.Text, IsVoid = isVoid, Replaces = replaces, Parameters = parameters, Body = ParseBlock(),
            Line = name.Line, Column = name.Column
        };
    }

    private BlockStmt ParseBlock()
    {
        var open = Expect("{", "'{'");
        var block = new BlockStmt { Line = open.Line, Column = open.Column };
        while (!Peek().Is("}"))
        {
            if (Peek().Kind == TokenKind.End) throw Error(open, "This '{' isn't closed with '}'.");
            block.Statements.Add(ParseStatement());
        }

        Next();
        return block;
    }

    private Stmt ParseStatement()
    {
        var token = Peek();
        int line = token.Line, column = token.Column;
        switch (token.Kind == TokenKind.Name ? token.Text : token.Kind == TokenKind.Symbol ? token.Text : "")
        {
            case "{":
                return ParseBlock();
            case ";":
                Next();
                return new EmptyStmt { Line = line, Column = column };
            case "int":
            {
                Next();
                var local = ParseLocals(line, column);
                Expect(";", "';'");
                return local;
            }
            case "if":
            {
                Next();
                var condition = ParseCondition();
                var then = ParseStatement();
                var otherwise = Accept("else") ? ParseStatement() : null;
                return new IfStmt { Condition = condition, Then = then, Else = otherwise, Line = line, Column = column };
            }
            case "while":
            {
                Next();
                var condition = ParseCondition();
                return new WhileStmt { Condition = condition, Body = ParseStatement(), Line = line, Column = column };
            }
            case "do":
            {
                Next();
                var body = ParseStatement();
                Expect("while", "'while' and the loop's condition");
                var condition = ParseCondition();
                Expect(";", "';'");
                return new DoStmt { Body = body, Condition = condition, Line = line, Column = column };
            }
            case "for":
            {
                Next();
                Expect("(", "'('");
                Stmt? init = null;
                if (!Peek().Is(";"))
                {
                    var initToken = Peek();
                    init = Accept("int") ? ParseLocals(initToken.Line, initToken.Column) : ParseSimple();
                }

                Expect(";", "';'");
                var condition = Peek().Is(";") ? null : ParseExpression();
                Expect(";", "';'");
                var step = Peek().Is(")") ? null : ParseSimple();
                Expect(")", "')'");
                return new ForStmt
                {
                    Init = init, Condition = condition, Step = step, Body = ParseStatement(), Line = line, Column = column
                };
            }
            case "switch":
                Next();
                return ParseSwitch(line, column);
            case "break":
                Next();
                Expect(";", "';'");
                return new BreakStmt { Line = line, Column = column };
            case "continue":
                Next();
                Expect(";", "';'");
                return new ContinueStmt { Line = line, Column = column };
            case "return":
            {
                Next();
                var value = Peek().Is(";") ? null : ParseExpression();
                Expect(";", "';'");
                return new ReturnStmt { Value = value, Line = line, Column = column };
            }
            case "case":
            case "default":
                throw Error(token, $"'{token.Text}' belongs inside a switch.");
            case "else":
                throw Error(token, "This 'else' has no 'if'.");
        }

        var simple = ParseSimple();
        Expect(";", "';'");
        return simple;
    }

    private LocalStmt ParseLocals(int line, int column)
    {
        var local = new LocalStmt { Line = line, Column = column };
        do
        {
            var name = ExpectName("a variable's name");
            local.Variables.Add(new Declarator(name.Text, Accept("=") ? ParseExpression() : null, name.Line, name.Column));
        } while (Accept(","));

        return local;
    }

    /// <summary>A statement that is an assignment, ++/-- or a call (no ';').</summary>
    private Stmt ParseSimple()
    {
        var token = Peek();
        if (token.Is("++") || token.Is("--"))
        {
            Next();
            var target = ExpectName("a variable's name");
            return new StepStmt { Name = target.Text, Increment = token.Text == "++", Line = token.Line, Column = token.Column };
        }

        if (token.Kind == TokenKind.Name && !Keywords.Contains(token.Text))
        {
            var next = Peek(1);
            if (next.Is("++") || next.Is("--"))
            {
                Next();
                Next();
                return new StepStmt { Name = token.Text, Increment = next.Text == "++", Line = token.Line, Column = token.Column };
            }

            var op = AssignOperators.FirstOrDefault(o => next.Kind == TokenKind.Symbol && next.Text == o);
            if (op != null)
            {
                Next();
                Next();
                return new AssignStmt { Name = token.Text, Operator = op, Value = ParseExpression(), Line = token.Line, Column = token.Column };
            }
        }

        var expression = ParseExpression();
        if (expression is CallExpr call) return new CallStmt { Call = call, Line = token.Line, Column = token.Column };
        throw Error(token, "This does nothing: a statement is an assignment, ++, -- or a call.");
    }

    private Expr ParseCondition()
    {
        Expect("(", "'(' and the condition");
        var condition = ParseExpression();
        Expect(")", "')'");
        return condition;
    }

    private SwitchStmt ParseSwitch(int line, int column)
    {
        var value = ParseCondition();
        var open = Expect("{", "'{' and the cases");
        var statement = new SwitchStmt { Value = value, Line = line, Column = column };
        SwitchSection? section = null;
        while (!Accept("}"))
        {
            var token = Peek();
            if (token.Kind == TokenKind.End) throw Error(open, "This switch's '{' isn't closed with '}'.");
            if (token.Is("case") || token.Is("default"))
            {
                Next();
                var label = token.Text == "case" ? ParseExpression() : null;
                Expect(":", "':'");
                if (section == null || section.Body.Count > 0)
                {
                    section = new SwitchSection();
                    statement.Sections.Add(section);
                }

                section.Labels.Add(new CaseLabel(label, token.Line, token.Column));
                continue;
            }

            if (section == null) throw Error(token, "Expected 'case' or 'default' at the start of the switch.");
            section.Body.Add(ParseStatement());
        }

        return statement;
    }

    // ── expressions ──────────────────────────────────────────────────────────

    private Expr ParseExpression()
    {
        var condition = ParseBinary(0);
        var question = Peek();
        if (!Accept("?")) return condition;
        var whenTrue = ParseExpression();
        Expect(":", "':' and the value when false");
        var whenFalse = ParseExpression();
        return new ConditionalExpr
        {
            Condition = condition, WhenTrue = whenTrue, WhenFalse = whenFalse, Line = question.Line, Column = question.Column
        };
    }

    private Expr ParseBinary(int level)
    {
        if (level == BinaryLevels.Length) return ParseUnary();
        var left = ParseBinary(level + 1);
        while (true)
        {
            var token = Peek();
            if (token.Kind != TokenKind.Symbol || !BinaryLevels[level].Contains(token.Text)) return left;
            Next();
            var right = ParseBinary(level + 1);
            left = new BinaryExpr { Operator = token.Text, Left = left, Right = right, Line = token.Line, Column = token.Column };
        }
    }

    private Expr ParseUnary()
    {
        var token = Peek();
        if (token.Is("-") || token.Is("!") || token.Is("~") || token.Is("+"))
        {
            Next();
            var operand = ParseUnary();
            return token.Text == "+" ? operand : new UnaryExpr { Operator = token.Text, Operand = operand, Line = token.Line, Column = token.Column };
        }

        if (token.Is("++") || token.Is("--"))
        {
            throw Error(token, $"'{token.Text}' can only be a statement of its own (count++;).");
        }

        return ParsePrimary();
    }

    private Expr ParsePrimary()
    {
        var token = Next();
        switch (token.Kind)
        {
            case TokenKind.Number:
                return new NumberExpr { Value = token.Value, Line = token.Line, Column = token.Column };
            case TokenKind.Text:
                return new TextExpr { Value = token.Text, Line = token.Line, Column = token.Column };
            case TokenKind.Symbol when token.Text == "(":
            {
                var inner = ParseExpression();
                Expect(")", "')'");
                return inner;
            }
            case TokenKind.Name when token.Text is "true" or "false":
                return new NumberExpr { Value = token.Text == "true" ? 1 : 0, Line = token.Line, Column = token.Column };
            case TokenKind.Name when !Keywords.Contains(token.Text):
            {
                if (!Accept("(")) return new NameExpr { Name = token.Text, Line = token.Line, Column = token.Column };
                var call = new CallExpr { Name = token.Text, Line = token.Line, Column = token.Column };
                if (!Accept(")"))
                {
                    do call.Arguments.Add(ParseExpression());
                    while (Accept(","));
                    Expect(")", "')' or ','");
                }

                if (Peek().Is("=") || Peek().Is("++") || Peek().Is("--"))
                {
                    throw Error(Peek(), "A call's result can't be assigned to.");
                }

                return call;
            }
        }

        throw Error(token, $"Expected a value before {token.Describe()}.");
    }
}
