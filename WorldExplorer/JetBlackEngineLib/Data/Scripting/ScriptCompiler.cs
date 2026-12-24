using JetBlackEngineLib.Data.Dialogue;
using JetBlackEngineLib.Data.Executable;

namespace JetBlackEngineLib.Data.Scripting;

/// <summary>What the compiler may check against the level the script belongs to.</summary>
public sealed class ScriptCompileOptions
{
    /// <summary>True when the level's archive has that entry (startDialog's dialogue files).</summary>
    public Func<string, bool>? FileExists { get; init; }

    /// <summary>True when the level's text, or GTEXT, has that key (quests and messages).</summary>
    public Func<string, bool>? TextExists { get; init; }

    /// <summary>The version of the game the level is for: the US one lacks an engine function.</summary>
    public BgdaVersion Version { get; init; } = BgdaVersion.Eu;

    /// <summary>Write the game compiler's line markers (12 bytes per statement), as the game's scripts have.</summary>
    public bool LineNumbers { get; init; } = true;

    /// <summary>
    /// The story flags the executable adds after the game's 115 (More story flags; empty when it adds none); null when there is no
    /// executable to say, and getv, setv and addv know only the game's own.
    /// </summary>
    public IReadOnlyCollection<string>? AddedFlags { get; init; }
}

/// <summary>The result of compiling source into a script: the new script, or what is wrong with the source.</summary>
public sealed class ScriptCompilation
{
    internal ScriptCompilation(IReadOnlyList<ScriptDiagnostic> diagnostics) => Diagnostics = diagnostics;

    public IReadOnlyList<ScriptDiagnostic> Diagnostics { get; }

    public bool Succeeded => Image != null;

    /// <summary>The script with the compiled functions added (null when there were errors).</summary>
    public ScriptImage? Image { get; internal set; }

    /// <summary>New functions, in source order.</summary>
    public IReadOnlyList<string> AddedFunctions { get; internal set; } = Array.Empty<string>();

    /// <summary>The game's functions the source replaces, with where their original code starts.</summary>
    public IReadOnlyDictionary<string, int> ReplacedFunctions { get; internal set; } = new Dictionary<string, int>();

    /// <summary>Engine functions the script didn't import before.</summary>
    public IReadOnlyList<string> AddedImports { get; internal set; } = Array.Empty<string>();

    /// <summary>Bytes of code and of data (variables and text) the compiled functions take.</summary>
    public int CodeLength { get; internal set; }

    public int DataLength { get; internal set; }
}

/// <summary>
/// Compiles WorldExplorer's script language, a small C-like language, into the game's script code, added after the
/// code and data a script already has. See the README's "Writing script code" for the language.
/// <para>
/// The code is what the game's own compiler emits: a function is <c>enter</c>, its locals made with <c>pop -4n</c>
/// (at frame -4, -8, ...; parameters at frame +12, +16, ...), the statements, and <c>pop 4n; ret</c> with the result
/// in the accumulator. Values are worked out in the accumulator (a), with the second operand of an operator in s3.
/// Engine calls push their arguments last first, then their size in bytes, call by import index and pop them;
/// script calls push them the same way and <c>ret</c> pops them.
/// </para>
/// </summary>
public sealed class ScriptCompiler
{
    // Opcodes (checked in the game's interpreter).
    private const int OpLoadVar = 0x01, OpLoadLocal = 0x03, OpLoad = 0x0B, OpStoreVar = 0x0F, OpStoreLocal = 0x11;
    private const int OpAFromS3 = 0x21, OpS3FromA = 0x22, OpSwap = 0x23, OpPushA = 0x24, OpPush = 0x27, OpPushVar = 0x28;
    private const int OpPushLocal = 0x29, OpPopS3 = 0x2B, OpPop = 0x2C, OpEnter = 0x2E, OpReturn = 0x30;
    private const int OpCall = 0x31, OpJump = 0x33, OpJumpZero = 0x35, OpJumpNotZero = 0x36;
    private const int OpJumpEqual = 0x37, OpJumpNotEqual = 0x38;
    private const int OpJumpALess = 0x3D, OpJumpALessEqual = 0x3E, OpJumpAGreater = 0x3F, OpJumpAGreaterEqual = 0x40;
    private const int OpShiftLeft = 0x41, OpShiftRight = 0x43; // 0x42 shifts in zeros
    private const int OpMultiply = 0x48, OpDivide = 0x4A, OpAdd = 0x4E, OpSubtract = 0x50;
    private const int OpAnd = 0x51, OpOr = 0x52, OpXor = 0x53, OpNot = 0x54, OpNegate = 0x55, OpComplement = 0x56;
    private const int OpAddImmediate = 0x57, OpZero = 0x59, OpClearVar = 0x5B, OpClearLocal = 0x5C;
    private const int OpEqual = 0x5F, OpNotEqual = 0x60;
    private const int OpALess = 0x65, OpALessEqual = 0x66, OpAGreater = 0x67, OpAGreaterEqual = 0x68;
    private const int OpEqualImmediate = 0x69, OpIncVar = 0x6D, OpIncLocal = 0x6E, OpDecVar = 0x72, OpDecLocal = 0x73;
    private const int OpExternal = 0x7B, OpLine = 0x7D, OpSwitch = 0x81, OpTable = 0x82;

    /// <summary>Slots a task has for monsters (loadMonsterSlot and friends).</summary>
    public const int TaskSlots = 50;

    private static readonly HashSet<string> TextKeyNatives = new(StringComparer.Ordinal)
        { "addQuest", "removeQuest", "addHelpMessage", "setInfo" };

    private static readonly HashSet<string> FlagNatives = new(StringComparer.Ordinal) { "getv", "setv", "addv" };

    private static readonly HashSet<string> SlotNatives = new(StringComparer.Ordinal)
    {
        "loadMonsterSlot", "loadSlotMulti", "setMonsterTarget", "moveMonsterToTarget", "playAnimation",
        "setMonsterState", "getMonsterState", "facePlayer", "deleteMonster", "hideMonster", "showMonster"
    };

    private readonly ScriptImage _base;
    private readonly ScriptCompileOptions _options;
    private readonly List<ScriptDiagnostic> _diagnostics = new();

    // What names mean.
    private readonly Dictionary<string, GlobalDecl> _globals = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _constants = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _variables = new(StringComparer.Ordinal); // name → data offset
    private readonly Dictionary<string, FunctionDecl> _functions = new(StringComparer.Ordinal);
    private readonly HashSet<string> _gameFunctions = new(StringComparer.Ordinal);

    // Output.
    private readonly List<int> _code = new();
    private readonly List<byte> _data = new();
    private readonly Dictionary<string, int> _texts = new(StringComparer.Ordinal);
    private readonly List<string> _externals;
    private readonly List<(int Word, int Label)> _labelFixups = new();
    private readonly List<(int Word, string Function)> _functionFixups = new();
    private readonly List<int> _labels = new();
    private readonly Dictionary<string, int> _functionStarts = new(StringComparer.Ordinal);

    // The function being compiled.
    private FunctionDecl? _function;
    private readonly List<Dictionary<string, int>> _scopes = new();
    private int _localCount;
    private int _frameSize;
    private readonly List<(int Break, int Continue)> _loops = new();

    private ScriptCompiler(ScriptImage baseImage, ScriptCompileOptions options)
    {
        _base = baseImage;
        _options = options;
        _externals = baseImage.Externals.ToList();
        foreach (var function in baseImage.Functions) _gameFunctions.Add(function.Name);
    }

    /// <summary>
    /// Compiles <paramref name="source"/> and adds its functions after <paramref name="baseImage"/>'s code and data
    /// (which isn't changed: the result is a copy).
    /// </summary>
    public static ScriptCompilation Compile(ScriptImage baseImage, string source, ScriptCompileOptions? options = null)
    {
        var compiler = new ScriptCompiler(baseImage, options ?? new ScriptCompileOptions());
        ProgramSyntax program;
        try
        {
            program = ScriptParser.Parse(source);
        }
        catch (ScriptSyntaxException ex)
        {
            return new ScriptCompilation(new[] { new ScriptDiagnostic(ex.Line, ex.Column, ex.Message) });
        }

        return compiler.Run(program);
    }

    /// <summary>Checks <paramref name="source"/> without a script to add it to (no game functions to call).</summary>
    public static IReadOnlyList<ScriptDiagnostic> Check(string source) =>
        Compile(ScriptImage.CreateEmpty(), source).Diagnostics;

    private ScriptCompilation Run(ProgramSyntax program)
    {
        DeclareGlobals(program);
        DeclareFunctions(program);
        if (_diagnostics.Any(d => !d.IsWarning)) return Result();

        foreach (var function in program.Functions)
        {
            try
            {
                CompileFunction(function);
            }
            catch (ScriptSyntaxException ex)
            {
                Error(ex.Line, ex.Column, ex.Message);
            }
        }

        if (_diagnostics.Any(d => !d.IsWarning)) return Result();
        return Link(program);
    }

    private ScriptCompilation Result() =>
        new(_diagnostics.OrderBy(d => d.Line).ThenBy(d => d.Column).ToList());

    // ─────────────────────────────────────────────────────────────────────────
    // Declarations
    // ─────────────────────────────────────────────────────────────────────────

    private void DeclareGlobals(ProgramSyntax program)
    {
        foreach (var global in program.Globals)
        {
            if (!CheckNewName(global.Name, global, global.IsConst ? "constant" : "variable")) continue;
            _globals[global.Name] = global;
            if (global.IsConst)
            {
                var value = global.Value is TextExpr text ? (int?)AddText(text.Value) : Fold(global.Value!);
                if (value == null)
                {
                    Error(global.Value!, $"{global.Name}'s value must be worked out from numbers and constants.");
                    value = 0;
                }

                _constants[global.Name] = value.Value;
                continue;
            }

            var initial = 0;
            if (global.Value is TextExpr initialText)
            {
                initial = AddText(initialText.Value);
            }
            else if (global.Value != null)
            {
                var folded = Fold(global.Value);
                if (folded == null) Error(global.Value, $"{global.Name}'s starting value must be a number or a constant.");
                initial = folded ?? 0;
            }

            _variables[global.Name] = _base.Data.Length + _data.Count;
            _data.AddRange(BitConverter.GetBytes(initial));
        }
    }

    private void DeclareFunctions(ProgramSyntax program)
    {
        foreach (var function in program.Functions)
        {
            if (function.Replaces)
            {
                if (!_gameFunctions.Contains(function.Name))
                {
                    Error(function, $"The script has no function called {function.Name} to replace.");
                    continue;
                }

                if (_functions.ContainsKey(function.Name))
                {
                    Error(function, $"{function.Name} is defined twice.");
                    continue;
                }

                if (function.Parameters.Count > 0)
                {
                    Error(function, $"{function.Name} can't have parameters: the game calls it by name, with none.");
                }

                _functions[function.Name] = function;
                continue;
            }

            if (_gameFunctions.Contains(function.Name))
            {
                Error(function, $"The script already has a function called {function.Name}. Write 'replace' before " +
                                "its type to replace it, or pick another name.");
                continue;
            }

            if (!CheckNewName(function.Name, function, "function")) continue;
            if (function.Name.Length > ScriptImage.MaxNameLength)
            {
                Error(function, $"{function.Name} is too long: the game keeps {ScriptImage.MaxNameLength} characters " +
                                "of a function's name.");
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var parameter in function.Parameters)
            {
                if (!seen.Add(parameter.Name)) Error(parameter.Line, parameter.Column, $"Two parameters are called {parameter.Name}.");
            }

            _functions[function.Name] = function;
        }
    }

    private bool CheckNewName(string name, SyntaxNode at, string what)
    {
        if (name == OriginalName)
        {
            Error(at, $"{OriginalName} is kept for calling the game's own code from a replacement; pick another name.");
            return false;
        }

        if (ScriptFunctions.Find(name) != null)
        {
            Error(at, $"{name} is an engine function, so it can't be a {what}'s name.");
            return false;
        }

        if (_globals.ContainsKey(name) || _functions.ContainsKey(name))
        {
            Error(at, $"{name} is defined twice.");
            return false;
        }

        if (_gameFunctions.Contains(name))
        {
            Error(at, $"The script already has a function called {name}.");
            return false;
        }

        return true;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Functions and statements
    // ─────────────────────────────────────────────────────────────────────────

    private void CompileFunction(FunctionDecl function)
    {
        _function = function;
        _scopes.Clear();
        _loops.Clear();
        _localCount = 0;
        _functionStarts[function.Name] = _code.Count;

        // Every local has its own place in the frame, made at the start and freed by each return.
        _frameSize = 4 * CountLocals(function.Body);
        Emit(OpEnter);
        if (_frameSize > 0) Emit(OpPop, -_frameSize);

        var parameters = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < function.Parameters.Count; i++) parameters[function.Parameters[i].Name] = 12 + 4 * i;
        _scopes.Add(parameters);

        CompileBlock(function.Body);
        if (function.Body.Statements.LastOrDefault() is not ReturnStmt)
        {
            Emit(OpZero);
            EmitReturn();
        }

        _function = null;
    }

    private static int CountLocals(Stmt? statement) => statement switch
    {
        BlockStmt block => block.Statements.Sum(CountLocals),
        LocalStmt local => local.Variables.Count,
        IfStmt ifStatement => CountLocals(ifStatement.Then) + CountLocals(ifStatement.Else),
        WhileStmt loop => CountLocals(loop.Body),
        DoStmt loop => CountLocals(loop.Body),
        ForStmt loop => CountLocals(loop.Init) + CountLocals(loop.Body),
        SwitchStmt switchStatement => switchStatement.Sections.SelectMany(s => s.Body).Sum(CountLocals),
        _ => 0
    };

    /// <summary>Frees the locals and returns (the value is in a).</summary>
    private void EmitReturn()
    {
        if (_frameSize > 0) Emit(OpPop, _frameSize);
        Emit(OpReturn);
    }

    private void CompileBlock(BlockStmt block)
    {
        _scopes.Add(new Dictionary<string, int>(StringComparer.Ordinal));
        foreach (var statement in block.Statements) CompileStatement(statement);
        _scopes.RemoveAt(_scopes.Count - 1);
    }

    private void Line(SyntaxNode at)
    {
        if (_options.LineNumbers) Emit(OpLine, at.Line, 0);
    }

    private void CompileStatement(Stmt statement)
    {
        switch (statement)
        {
            case BlockStmt block:
                CompileBlock(block);
                break;
            case EmptyStmt:
                break;
            case LocalStmt local:
                foreach (var variable in local.Variables)
                {
                    var scope = _scopes[^1];
                    if (scope.ContainsKey(variable.Name) || (_scopes.Count == 2 && _scopes[0].ContainsKey(variable.Name)))
                    {
                        Error(variable.Line, variable.Column, $"{variable.Name} is defined twice.");
                        continue;
                    }

                    if (ScriptFunctions.Find(variable.Name) != null || _functions.ContainsKey(variable.Name))
                    {
                        Error(variable.Line, variable.Column, $"{variable.Name} is a function's name.");
                        continue;
                    }

                    Line(local);
                    // The value is worked out before the name means the new variable (int x = x + 1 uses the old x).
                    if (variable.Value != null) EvaluateValue(variable.Value);
                    _localCount++;
                    var offset = -4 * _localCount;
                    if (variable.Value != null) Emit(OpStoreLocal, offset);
                    else Emit(OpClearLocal, offset);
                    scope[variable.Name] = offset;
                }

                break;
            case CallStmt call:
                Line(call);
                EvaluateCall(call.Call, needsValue: false);
                break;
            case AssignStmt assign:
                Line(assign);
                CompileAssign(assign);
                break;
            case StepStmt step:
            {
                Line(step);
                var target = ResolveTarget(step.Name, step);
                if (target == null) break;
                if (target.Value.IsLocal) Emit(step.Increment ? OpIncLocal : OpDecLocal, target.Value.Offset);
                else Emit(step.Increment ? OpIncVar : OpDecVar, target.Value.Offset);
                break;
            }
            case IfStmt ifStatement:
            {
                Line(ifStatement);
                var otherwise = NewLabel();
                JumpIfFalse(ifStatement.Condition, otherwise);
                CompileStatement(ifStatement.Then);
                if (ifStatement.Else == null)
                {
                    Place(otherwise);
                    break;
                }

                var end = NewLabel();
                EmitJump(OpJump, end);
                Place(otherwise);
                CompileStatement(ifStatement.Else);
                Place(end);
                break;
            }
            case WhileStmt loop:
            {
                Line(loop);
                var top = NewLabel();
                var end = NewLabel();
                Place(top);
                JumpIfFalse(loop.Condition, end);
                _loops.Add((end, top));
                CompileStatement(loop.Body);
                _loops.RemoveAt(_loops.Count - 1);
                EmitJump(OpJump, top);
                Place(end);
                break;
            }
            case DoStmt loop:
            {
                Line(loop);
                var top = NewLabel();
                var next = NewLabel();
                var end = NewLabel();
                Place(top);
                _loops.Add((end, next));
                CompileStatement(loop.Body);
                _loops.RemoveAt(_loops.Count - 1);
                Place(next);
                JumpIfTrue(loop.Condition, top);
                Place(end);
                break;
            }
            case ForStmt loop:
            {
                _scopes.Add(new Dictionary<string, int>(StringComparer.Ordinal));
                if (loop.Init != null) CompileStatement(loop.Init);
                Line(loop);
                var top = NewLabel();
                var next = NewLabel();
                var end = NewLabel();
                Place(top);
                if (loop.Condition != null) JumpIfFalse(loop.Condition, end);
                _loops.Add((end, next));
                CompileStatement(loop.Body);
                _loops.RemoveAt(_loops.Count - 1);
                Place(next);
                if (loop.Step != null) CompileStatement(loop.Step);
                EmitJump(OpJump, top);
                Place(end);
                _scopes.RemoveAt(_scopes.Count - 1);
                break;
            }
            case SwitchStmt switchStatement:
                CompileSwitch(switchStatement);
                break;
            case BreakStmt breakStatement:
                if (_loops.Count == 0)
                {
                    Error(breakStatement, "'break' belongs in a loop or a switch.");
                    break;
                }

                Line(breakStatement);
                EmitJump(OpJump, _loops[^1].Break);
                break;
            case ContinueStmt continueStatement:
            {
                var loop = _loops.LastOrDefault(l => l.Continue >= 0);
                if (_loops.All(l => l.Continue < 0))
                {
                    Error(continueStatement, "'continue' belongs in a loop.");
                    break;
                }

                Line(continueStatement);
                EmitJump(OpJump, loop.Continue);
                break;
            }
            case ReturnStmt returnStatement:
                Line(returnStatement);
                if (returnStatement.Value == null)
                {
                    if (!_function!.IsVoid) Error(returnStatement, $"{_function.Name} returns a number: write return and the value.");
                    Emit(OpZero);
                }
                else
                {
                    if (_function!.IsVoid) Error(returnStatement, $"{_function.Name} is void, so it returns no value.");
                    EvaluateValue(returnStatement.Value);
                }

                EmitReturn();
                break;
        }
    }

    private void CompileAssign(AssignStmt assign)
    {
        var target = ResolveTarget(assign.Name, assign);
        if (target == null)
        {
            Check(assign.Value);
            return;
        }

        var value = assign.Operator == "="
            ? assign.Value
            : new BinaryExpr
            {
                Operator = assign.Operator[..^1], Left = new NameExpr { Name = assign.Name, Line = assign.Line, Column = assign.Column },
                Right = assign.Value, Line = assign.Line, Column = assign.Column
            };

        if (Fold(value) == 0)
        {
            Emit(target.Value.IsLocal ? OpClearLocal : OpClearVar, target.Value.Offset);
            return;
        }

        EvaluateValue(value);
        Emit(target.Value.IsLocal ? OpStoreLocal : OpStoreVar, target.Value.Offset);
    }

    private (bool IsLocal, int Offset)? ResolveTarget(string name, SyntaxNode at)
    {
        for (var i = _scopes.Count - 1; i >= 0; i--)
        {
            if (_scopes[i].TryGetValue(name, out var offset)) return (true, offset);
        }

        if (_variables.TryGetValue(name, out var variable)) return (false, variable);
        if (_constants.ContainsKey(name)) Error(at, $"{name} is a constant, so it can't be changed.");
        else if (_functions.ContainsKey(name) || _gameFunctions.Contains(name) || ScriptFunctions.Find(name) != null)
            Error(at, $"{name} is a function, not a variable.");
        else Error(at, $"There's no variable called {name}.{Suggest(name)}");
        return null;
    }

    private void CompileSwitch(SwitchStmt statement)
    {
        Line(statement);
        EvaluateValue(statement.Value);
        var table = NewLabel();
        var end = NewLabel();
        EmitJump(OpSwitch, table);

        var cases = new SortedDictionary<int, int>();
        var defaultLabel = -1;
        _loops.Add((end, -1));
        _scopes.Add(new Dictionary<string, int>(StringComparer.Ordinal));
        foreach (var section in statement.Sections)
        {
            var label = NewLabel();
            Place(label);
            foreach (var caseLabel in section.Labels)
            {
                if (caseLabel.Value == null)
                {
                    if (defaultLabel >= 0) Error(caseLabel.Line, caseLabel.Column, "This switch has two 'default:'s.");
                    defaultLabel = label;
                    continue;
                }

                var value = Fold(caseLabel.Value);
                if (value == null)
                {
                    Error(caseLabel.Line, caseLabel.Column, "A case's value must be a number or a constant.");
                    continue;
                }

                if (!cases.TryAdd(value.Value, label))
                {
                    Error(caseLabel.Line, caseLabel.Column, $"This switch has two 'case {value.Value}:'s.");
                }
            }

            foreach (var inner in section.Body) CompileStatement(inner);
        }

        _scopes.RemoveAt(_scopes.Count - 1);
        _loops.RemoveAt(_loops.Count - 1);

        // The table sits in the code, where the cases jump past it.
        EmitJump(OpJump, end);
        Place(table);
        Emit(OpTable, cases.Count);
        EmitLabelWord(defaultLabel >= 0 ? defaultLabel : end);
        foreach (var (value, label) in cases)
        {
            _code.Add(value);
            EmitLabelWord(label);
        }

        Place(end);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Expressions
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>Works out <paramref name="expression"/> into a, checking it gives a value.</summary>
    private void EvaluateValue(Expr expression)
    {
        if (expression is CallExpr call)
        {
            EvaluateCall(call, needsValue: true);
            return;
        }

        Evaluate(expression);
    }

    private void Evaluate(Expr expression)
    {
        var folded = Fold(expression);
        if (folded != null)
        {
            CheckNames(expression);
            LoadNumber(folded.Value);
            return;
        }

        switch (expression)
        {
            case TextExpr text:
                Emit(OpLoad, AddText(text.Value));
                break;
            case NameExpr name:
                LoadName(name);
                break;
            case CallExpr call:
                EvaluateCall(call, needsValue: true);
                break;
            case UnaryExpr unary:
                EvaluateValue(unary.Operand);
                Emit(unary.Operator switch { "-" => OpNegate, "~" => OpComplement, _ => OpNot });
                break;
            case ConditionalExpr conditional:
            {
                var otherwise = NewLabel();
                var end = NewLabel();
                JumpIfFalse(conditional.Condition, otherwise);
                EvaluateValue(conditional.WhenTrue);
                EmitJump(OpJump, end);
                Place(otherwise);
                EvaluateValue(conditional.WhenFalse);
                Place(end);
                break;
            }
            case BinaryExpr { Operator: "&&" or "||" } logical:
            {
                var no = NewLabel();
                var end = NewLabel();
                JumpIfFalse(logical, no);
                Emit(OpLoad, 1);
                EmitJump(OpJump, end);
                Place(no);
                Emit(OpZero);
                Place(end);
                break;
            }
            case BinaryExpr binary:
                EvaluateBinary(binary);
                break;
        }
    }

    private void EvaluateBinary(BinaryExpr binary)
    {
        var right = Fold(binary.Right);

        // Shortcuts the game's compiler uses: a + n, a - n, a == n.
        if (right != null && binary.Operator is "+" or "-" && !IsNumberZeroMinValue(right.Value, binary.Operator))
        {
            EvaluateValue(binary.Left);
            CheckNames(binary.Right);
            var amount = binary.Operator == "+" ? right.Value : -right.Value;
            if (amount != 0) Emit(OpAddImmediate, amount);
            return;
        }

        if (right != null && binary.Operator == "==")
        {
            EvaluateValue(binary.Left);
            CheckNames(binary.Right);
            Emit(OpEqualImmediate, right.Value);
            return;
        }

        if (right == 0 && binary.Operator is "/" or "%")
        {
            Error(binary.Right, "This divides by zero, which stops the script.");
        }

        LoadOperands(binary.Left, binary.Right);
        switch (binary.Operator)
        {
            case "+": Emit(OpAdd); break;
            case "-": Emit(OpSubtract); break;
            case "*": Emit(OpMultiply); break;
            case "/": Emit(OpDivide); break;
            case "%":
                Emit(OpDivide);
                Emit(OpAFromS3);
                break;
            case "&": Emit(OpAnd); break;
            case "|": Emit(OpOr); break;
            case "^": Emit(OpXor); break;
            case "<<":
                Emit(OpSwap);
                Emit(OpShiftLeft);
                break;
            case ">>":
                Emit(OpSwap);
                Emit(OpShiftRight);
                break;
            case "==": Emit(OpEqual); break;
            case "!=": Emit(OpNotEqual); break;
            case "<": Emit(OpAGreater); break;
            case "<=": Emit(OpAGreaterEqual); break;
            case ">": Emit(OpALess); break;
            case ">=": Emit(OpALessEqual); break;
        }
    }

    private static bool IsNumberZeroMinValue(int value, string op) => op == "-" && value == int.MinValue;

    /// <summary>Puts the left operand in s3 and the right one in a.</summary>
    private void LoadOperands(Expr left, Expr right)
    {
        EvaluateValue(left);
        if (IsSimple(right))
        {
            Emit(OpS3FromA);
            EvaluateValue(right);
            return;
        }

        Emit(OpPushA);
        EvaluateValue(right);
        Emit(OpPopS3);
    }

    /// <summary>Loading it changes only a.</summary>
    private bool IsSimple(Expr expression) => Fold(expression) != null || expression is TextExpr or NameExpr;

    private void LoadNumber(int value)
    {
        if (value == 0) Emit(OpZero);
        else Emit(OpLoad, value);
    }

    private void LoadName(NameExpr name)
    {
        if (TryLocal(name.Name, out var offset))
        {
            Emit(OpLoadLocal, offset);
            return;
        }

        if (_variables.TryGetValue(name.Name, out var variable))
        {
            Emit(OpLoadVar, variable);
            return;
        }

        ReportUnknownName(name);
        Emit(OpZero);
    }

    private void ReportUnknownName(NameExpr name)
    {
        if (_functions.ContainsKey(name.Name) || _gameFunctions.Contains(name.Name) || ScriptFunctions.Find(name.Name) != null)
        {
            Error(name, $"{name.Name} is a function: call it with ( ), as {name.Name}().");
        }
        else
        {
            Error(name, $"There's no variable or constant called {name.Name}.{Suggest(name.Name)}");
        }
    }

    private bool TryLocal(string name, out int offset)
    {
        for (var i = _scopes.Count - 1; i >= 0; i--)
        {
            if (_scopes[i].TryGetValue(name, out offset)) return true;
        }

        offset = 0;
        return false;
    }

    /// <summary>Reports unknown names inside an expression that was folded to a number (constants only).</summary>
    private void CheckNames(Expr expression)
    {
        switch (expression)
        {
            case NameExpr name when !_constants.ContainsKey(name.Name) && !TryLocal(name.Name, out _) &&
                                    !_variables.ContainsKey(name.Name):
                ReportUnknownName(name);
                break;
            case UnaryExpr unary:
                CheckNames(unary.Operand);
                break;
            case BinaryExpr binary:
                CheckNames(binary.Left);
                CheckNames(binary.Right);
                break;
            case ConditionalExpr conditional:
                CheckNames(conditional.Condition);
                CheckNames(conditional.WhenTrue);
                CheckNames(conditional.WhenFalse);
                break;
        }
    }

    /// <summary>Checks an expression whose value isn't needed (after an error), so its own errors are reported.</summary>
    private void Check(Expr expression)
    {
        var mark = _code.Count;
        Evaluate(expression);
        // The code is never used: the compile has already failed.
        _ = mark;
    }

    /// <summary>Inside a replacement, original() runs the game's own code of the function replaced.</summary>
    public const string OriginalName = "original";

    private void EvaluateCall(CallExpr call, bool needsValue)
    {
        if (call.Name == OriginalName && !_functions.ContainsKey(OriginalName))
        {
            if (_function is not { Replaces: true })
            {
                Error(call, "original() runs the game's own code of a function you replace, so it belongs inside a " +
                            "'replace' function.");
                return;
            }

            if (call.Arguments.Count > 0) Error(call, "original() takes no arguments.");
            Emit(OpPush, 0);
            _functionFixups.Add((_code.Count + 1, "\0" + _function.Name));
            Emit(OpCall, 0);
            return;
        }

        if (_functions.TryGetValue(call.Name, out var function))
        {
            if (needsValue && function.IsVoid) Error(call, $"{call.Name} is void, so it has no value to use.");
            if (call.Arguments.Count != function.Parameters.Count)
            {
                Error(call, $"{call.Name} takes {Count(function.Parameters.Count, "argument")}, not {call.Arguments.Count}.");
            }

            PushArguments(call.Arguments, null);
            Emit(OpPush, 4 * call.Arguments.Count);
            _functionFixups.Add((_code.Count + 1, call.Name));
            Emit(OpCall, 0);
            return;
        }

        if (_gameFunctions.Contains(call.Name))
        {
            if (call.Arguments.Count > 0) Error(call, $"{call.Name} is one of the level's own functions: it takes no arguments.");
            PushArguments(call.Arguments, null);
            Emit(OpPush, 4 * call.Arguments.Count);
            _functionFixups.Add((_code.Count + 1, call.Name));
            Emit(OpCall, 0);
            return;
        }

        var native = ScriptFunctions.Find(call.Name);
        if (native == null)
        {
            var other = ScriptFunctions.All.FirstOrDefault(n => string.Equals(n.Name, call.Name, StringComparison.OrdinalIgnoreCase));
            Error(call, other != null
                ? $"There's no function called {call.Name}: did you mean {other.Name}? Names are case-sensitive."
                : $"There's no function called {call.Name}.{Suggest(call.Name)}");
            foreach (var argument in call.Arguments) Check(argument);
            return;
        }

        if (call.Arguments.Count != native.Parameters.Count)
        {
            Error(call, $"{native.Name} takes {Count(native.Parameters.Count, "argument")}: {native.Signature}.");
        }

        if (!ScriptFunctions.IsIn(native.Name, _options.Version))
        {
            Error(call, $"{ScriptFunctions.NoScaledTime} Use the time itself.");
        }

        CheckNativeArguments(call, native);
        PushArguments(call.Arguments, native);
        Emit(OpPush, 4 * call.Arguments.Count);
        var index = _externals.IndexOf(native.Name);
        if (index < 0)
        {
            index = _externals.Count;
            _externals.Add(native.Name);
        }

        Emit(OpExternal, index);
        Emit(OpPop, 4 * call.Arguments.Count + 4);
    }

    private void PushArguments(List<Expr> arguments, ScriptNative? native)
    {
        for (var i = arguments.Count - 1; i >= 0; i--)
        {
            var argument = arguments[i];
            var folded = Fold(argument);
            if (folded != null)
            {
                CheckNames(argument);
                Emit(OpPush, folded.Value);
            }
            else if (argument is TextExpr text)
            {
                Emit(OpPush, AddText(text.Value));
            }
            else if (argument is NameExpr name && TryLocal(name.Name, out var local))
            {
                Emit(OpPushLocal, local);
            }
            else if (argument is NameExpr global && _variables.TryGetValue(global.Name, out var variable))
            {
                Emit(OpPushVar, variable);
            }
            else
            {
                EvaluateValue(argument);
                Emit(OpPushA);
            }
        }
    }

    private void CheckNativeArguments(CallExpr call, ScriptNative native)
    {
        for (var i = 0; i < Math.Min(call.Arguments.Count, native.Parameters.Count); i++)
        {
            var argument = call.Arguments[i];
            var parameter = native.Parameters[i];
            if (parameter.Kind == ScriptValueKind.Text && argument is NumberExpr)
            {
                Error(argument, $"{native.Name}'s {parameter.Name} is text: put it in quotes.");
            }
            else if (parameter.Kind == ScriptValueKind.Number && argument is TextExpr)
            {
                Error(argument, $"{native.Name}'s {parameter.Name} is a number, not text.");
            }
        }

        string? TextArgument(int index) =>
            index < call.Arguments.Count && call.Arguments[index] is TextExpr text ? text.Value : null;

        if (FlagNatives.Contains(native.Name) && TextArgument(0) is { } flag && !StoryFlags.IsFlag(flag, _options.AddedFlags))
        {
            Warning(call.Arguments[0], $"\"{flag}\" {StoryFlags.WhyNoFlag(flag, _options.AddedFlags)} Pick one from the Story flags list.");
        }

        if (native.Name == "startDialog" && TextArgument(1) is { } file && _options.FileExists != null &&
            !_options.FileExists(file))
        {
            Error(call.Arguments[1], $"This level's archive has no \"{file}\". The game doesn't check, so starting " +
                                     "a missing dialogue would crash it.");
        }

        if (TextKeyNatives.Contains(native.Name) && _options.TextExists != null)
        {
            var keys = native.Name is "addQuest" or "addHelpMessage" ? 2 : 1;
            for (var i = 0; i < keys; i++)
            {
                if (TextArgument(i) is { } key && !_options.TextExists(key))
                {
                    Warning(call.Arguments[i], $"There's no text \"{key}\" in this level's text or GTEXT, so the game " +
                                               $"would show NF:{key}. Quest and message texts go in GTEXT.LMP: open it and add the key in its Text view.");
                }
            }
        }

        if (SlotNatives.Contains(native.Name) && call.Arguments.Count > 0 && Fold(call.Arguments[0]) is { } slot &&
            (slot < 0 || slot >= TaskSlots))
        {
            Error(call.Arguments[0], $"A task has {TaskSlots} monster slots, 0 to {TaskSlots - 1}.");
        }
    }

    // ── conditions ───────────────────────────────────────────────────────────

    private void JumpIfFalse(Expr condition, int label) => Branch(condition, label, whenTrue: false);

    private void JumpIfTrue(Expr condition, int label) => Branch(condition, label, whenTrue: true);

    /// <summary>Jumps to <paramref name="label"/> when the condition is <paramref name="whenTrue"/>.</summary>
    private void Branch(Expr condition, int label, bool whenTrue)
    {
        var folded = Fold(condition);
        if (folded != null)
        {
            CheckNames(condition);
            if ((folded.Value != 0) == whenTrue) EmitJump(OpJump, label);
            return;
        }

        switch (condition)
        {
            case UnaryExpr { Operator: "!" } not:
                Branch(not.Operand, label, !whenTrue);
                return;
            case BinaryExpr { Operator: "&&" } and:
                if (whenTrue)
                {
                    var skip = NewLabel();
                    Branch(and.Left, skip, false);
                    Branch(and.Right, label, true);
                    Place(skip);
                }
                else
                {
                    Branch(and.Left, label, false);
                    Branch(and.Right, label, false);
                }

                return;
            case BinaryExpr { Operator: "||" } or:
                if (whenTrue)
                {
                    Branch(or.Left, label, true);
                    Branch(or.Right, label, true);
                }
                else
                {
                    var skip = NewLabel();
                    Branch(or.Left, skip, true);
                    Branch(or.Right, label, false);
                    Place(skip);
                }

                return;
            case BinaryExpr { Operator: "==" or "!=" or "<" or "<=" or ">" or ">=" } compare:
            {
                var op = compare.Operator;
                if (Fold(compare.Right) == 0 && op is "==" or "!=")
                {
                    EvaluateValue(compare.Left);
                    var isTrueWhenZero = op == "==";
                    EmitJump(isTrueWhenZero == whenTrue ? OpJumpZero : OpJumpNotZero, label);
                    return;
                }

                LoadOperands(compare.Left, compare.Right);
                if (!whenTrue) op = Negate(op);
                // s3 holds the left operand, a the right one.
                EmitJump(op switch
                {
                    "==" => OpJumpEqual,
                    "!=" => OpJumpNotEqual,
                    "<" => OpJumpAGreater,
                    "<=" => OpJumpAGreaterEqual,
                    ">" => OpJumpALess,
                    _ => OpJumpALessEqual
                }, label);
                return;
            }
        }

        EvaluateValue(condition);
        EmitJump(whenTrue ? OpJumpNotZero : OpJumpZero, label);
    }

    private static string Negate(string op) => op switch
    {
        "==" => "!=",
        "!=" => "==",
        "<" => ">=",
        "<=" => ">",
        ">" => "<=",
        _ => "<"
    };

    // ── constants ────────────────────────────────────────────────────────────

    /// <summary>The value of an expression made of numbers and constants, worked out as the game would; else null.</summary>
    private int? Fold(Expr expression)
    {
        switch (expression)
        {
            case NumberExpr number:
                return number.Value;
            case NameExpr name when !TryLocal(name.Name, out _) && _constants.TryGetValue(name.Name, out var constant):
                return constant;
            case UnaryExpr unary when Fold(unary.Operand) is { } operand:
                return unary.Operator switch
                {
                    "-" => unchecked(-operand),
                    "~" => ~operand,
                    _ => operand == 0 ? 1 : 0
                };
            case ConditionalExpr conditional when Fold(conditional.Condition) is { } test:
                return test != 0 ? Fold(conditional.WhenTrue) : Fold(conditional.WhenFalse);
            case BinaryExpr binary:
            {
                var left = Fold(binary.Left);
                if (left == null) return null;
                if (binary.Operator == "&&" && left == 0) return 0;
                if (binary.Operator == "||" && left != 0) return 1;
                var right = Fold(binary.Right);
                if (right == null) return null;
                return Calculate(binary.Operator, left.Value, right.Value);
            }
        }

        return null;
    }

    /// <summary>An operator as the game's interpreter works it out (division rounds down; % takes the divisor's sign).</summary>
    public static int? Calculate(string op, int left, int right)
    {
        unchecked
        {
            switch (op)
            {
                case "+": return left + right;
                case "-": return left - right;
                case "*": return left * right;
                case "/":
                case "%":
                {
                    // The interpreter's steps, in 32 bits: mod = ((x rem y) + y) rem y, then (x - mod) / y.
                    if (right == 0) return null;
                    static int Rem(int x, int y) => y == -1 ? 0 : x % y;
                    static int Div(int x, int y) => y == -1 ? -x : x / y;
                    var mod = Rem(Rem(left, right) + right, right);
                    return op == "%" ? mod : Div(left - mod, right);
                }
                case "&": return left & right;
                case "|": return left | right;
                case "^": return left ^ right;
                case "<<": return left << (right & 31);
                case ">>": return left >> (right & 31);
                case "==": return left == right ? 1 : 0;
                case "!=": return left != right ? 1 : 0;
                case "<": return left < right ? 1 : 0;
                case "<=": return left <= right ? 1 : 0;
                case ">": return left > right ? 1 : 0;
                case ">=": return left >= right ? 1 : 0;
                case "&&": return left != 0 && right != 0 ? 1 : 0;
                case "||": return left != 0 || right != 0 ? 1 : 0;
            }
        }

        return null;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Output
    // ─────────────────────────────────────────────────────────────────────────

    private void Emit(int op, params int[] operands)
    {
        _code.Add(op);
        _code.AddRange(operands);
    }

    private int NewLabel()
    {
        _labels.Add(-1);
        return _labels.Count - 1;
    }

    private void Place(int label) => _labels[label] = _code.Count;

    private void EmitJump(int op, int label)
    {
        _code.Add(op);
        EmitLabelWord(label);
    }

    private void EmitLabelWord(int label)
    {
        _labelFixups.Add((_code.Count, label));
        _code.Add(0);
    }

    /// <summary>Text in the data, once per text: its data offset.</summary>
    private int AddText(string text)
    {
        if (_texts.TryGetValue(text, out var offset)) return offset;
        offset = _base.Data.Length + _data.Count;
        _data.AddRange(ScriptImage.EncodeText(text));
        _texts[text] = offset;
        return offset;
    }

    private ScriptCompilation Link(ProgramSyntax program)
    {
        var codeBase = _base.Code.Length;

        foreach (var (word, label) in _labelFixups) _code[word] = codeBase + 4 * _labels[label];
        foreach (var (word, name) in _functionFixups)
        {
            // "\0name": the game's own code of a function the source replaces.
            _code[word] = name.StartsWith('\0') ? _base.AddressOf(name[1..])
                : _functionStarts.TryGetValue(name, out var start) ? codeBase + 4 * start : _base.AddressOf(name);
        }

        var image = _base.Clone();
        image.Code = _base.Code.Concat(_code.SelectMany(BitConverter.GetBytes)).ToArray();
        image.Data = _base.Data.Concat(_data).ToArray();
        image.Externals.Clear();
        image.Externals.AddRange(_externals);

        var replaced = new Dictionary<string, int>(StringComparer.Ordinal);
        var added = new List<string>();
        foreach (var function in program.Functions)
        {
            var address = codeBase + 4 * _functionStarts[function.Name];
            var index = image.Functions.FindIndex(f => f.Name == function.Name);
            if (index >= 0)
            {
                replaced[function.Name] = image.Functions[index].Address;
                image.Functions[index] = new ScriptSymbol(function.Name, address);
            }
            else
            {
                image.Functions.Add(new ScriptSymbol(function.Name, address));
                added.Add(function.Name);
            }
        }

        var result = Result();
        result.Image = image;
        result.AddedFunctions = added;
        result.ReplacedFunctions = replaced;
        result.AddedImports = _externals.Skip(_base.Externals.Count).ToList();
        result.CodeLength = 4 * _code.Count;
        result.DataLength = _data.Count;
        return result;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Messages
    // ─────────────────────────────────────────────────────────────────────────

    private void Error(SyntaxNode at, string message) => Error(at.Line, at.Column, message);

    private void Error(int line, int column, string message) => _diagnostics.Add(new ScriptDiagnostic(line, column, message));

    private void Warning(SyntaxNode at, string message) =>
        _diagnostics.Add(new ScriptDiagnostic(at.Line, at.Column, message, IsWarning: true));

    private static string Count(int n, string noun) => n == 1 ? $"1 {noun}" : $"{n} {noun}s";

    /// <summary>" Did you mean x?" for a near miss among the names in scope, or "".</summary>
    private string Suggest(string name)
    {
        var candidates = _scopes.SelectMany(s => s.Keys).Concat(_globals.Keys).Concat(_functions.Keys)
            .Concat(_gameFunctions).Concat(ScriptFunctions.All.Select(n => n.Name)).Distinct();
        var best = candidates.Select(c => (Name: c, Distance: Distance(c.ToLowerInvariant(), name.ToLowerInvariant())))
            .Where(c => c.Distance <= Math.Max(1, name.Length / 4)).OrderBy(c => c.Distance).FirstOrDefault();
        return best.Name != null ? $" Did you mean {best.Name}?" : "";
    }

    private static int Distance(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (var j = 0; j <= b.Length; j++) d[0, j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            for (var j = 1; j <= b.Length; j++)
            {
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            }
        }

        return d[a.Length, b.Length];
    }
}
