using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace WorldExplorer.Views;

/// <summary>
/// A level script's code: the editor (Tab indents four spaces, Enter keeps the line's indent), its errors
/// (double-click one to go there), and the engine functions, story flags, functions and templates beside it.
/// </summary>
public partial class CodeView : UserControl
{
    private const string Indent = "    ";
    private ScriptCodeViewModel? _code;

    public CodeView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as ScriptCodeViewModel);
    }

    private void Attach(ScriptCodeViewModel? code)
    {
        if (_code != null)
        {
            _code.GoToRequested -= GoTo;
            _code.InsertRequested -= Insert;
            _code.EndRequested -= ShowEnd;
            _code.Confirm = null;
        }

        _code = code;
        if (_code == null) return;
        _code.GoToRequested += GoTo;
        _code.InsertRequested += Insert;
        _code.EndRequested += ShowEnd;
        _code.Confirm = (title, message) =>
            MessageBox.Show(Window.GetWindow(this)!, message, title, MessageBoxButton.YesNo, MessageBoxImage.Question) ==
            MessageBoxResult.Yes;
    }

    /// <summary>Puts the caret at a line and column (1-based) and shows it.</summary>
    private void GoTo(int line, int column)
    {
        var text = Editor.Text;
        var index = 0;
        for (var l = 1; l < line && index >= 0; l++)
        {
            index = text.IndexOf('\n', index);
            if (index >= 0) index++;
        }

        if (index < 0) index = text.Length;
        var lineEnd = text.IndexOf('\n', index);
        if (lineEnd < 0) lineEnd = text.Length;
        Editor.Focus();
        Editor.CaretIndex = Math.Min(index + Math.Max(0, column - 1), lineEnd);
        // Before the box is laid out it has no lines to scroll to; focusing it scrolls the caret into view anyway.
        if (line - 1 < Editor.LineCount) Editor.ScrollToLine(Math.Max(0, line - 1));
    }

    private void Insert(string text)
    {
        if (Editor.IsReadOnly) return;
        Editor.Focus();
        Editor.SelectedText = text;
        Editor.CaretIndex = Editor.SelectionStart + Editor.SelectionLength;
        Editor.SelectionLength = 0;
    }

    private void ShowEnd()
    {
        Editor.Focus();
        Editor.CaretIndex = Editor.Text.Length;
        Editor.ScrollToEnd();
    }

    /// <summary>
    /// Works the caret's line and column out from the text: the box's own line methods need it laid out, and the
    /// text arrives (raising this) while the Code tab isn't showing, when the box has no lines yet.
    /// </summary>
    private void Editor_SelectionChanged(object sender, RoutedEventArgs e)
    {
        if (_code == null) return;
        var text = Editor.Text;
        var caret = Math.Clamp(Editor.CaretIndex, 0, text.Length);
        var line = 1;
        for (var i = text.IndexOf('\n'); i >= 0 && i < caret; i = text.IndexOf('\n', i + 1)) line++;
        var lineStart = caret == 0 ? 0 : text.LastIndexOf('\n', caret - 1) + 1;
        _code.SetCaret(line, caret - lineStart + 1);
    }

    private void Editor_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Editor.IsReadOnly) return;
        if (e.Key == Key.Tab && Keyboard.Modifiers == ModifierKeys.None && Editor.SelectionLength == 0)
        {
            Editor.SelectedText = Indent;
            Editor.CaretIndex = Editor.SelectionStart + Indent.Length;
            Editor.SelectionLength = 0;
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None)
        {
            // A new line starts with the indent of the line it was made from, one more after a '{'.
            var text = Editor.Text;
            var caret = Editor.CaretIndex;
            var lineStart = caret == 0 ? 0 : text.LastIndexOf('\n', caret - 1) + 1;
            var indent = 0;
            while (lineStart + indent < caret && text[lineStart + indent] == ' ') indent++;
            var before = text[lineStart..caret].TrimEnd();
            var newLine = Environment.NewLine + new string(' ', indent) + (before.EndsWith('{') ? Indent : "");
            Editor.SelectedText = newLine;
            Editor.CaretIndex = Editor.SelectionStart + newLine.Length;
            Editor.SelectionLength = 0;
            e.Handled = true;
        }
    }

    private void DiagnosticList_MouseDoubleClick(object sender, MouseButtonEventArgs e) =>
        _code?.GoTo(DiagnosticList.SelectedItem as ScriptDiagnosticItem);

    private void DiagnosticList_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        _code?.GoTo(DiagnosticList.SelectedItem as ScriptDiagnosticItem);
        e.Handled = true;
    }

    private void NativeList_MouseDoubleClick(object sender, MouseButtonEventArgs e) =>
        _code?.InsertNative(NativeList.SelectedItem as ScriptNativeItem);

    private void FlagList_MouseDoubleClick(object sender, MouseButtonEventArgs e) =>
        _code?.InsertFlag(FlagList.SelectedItem as StoryFlagItem);

    private void FunctionList_MouseDoubleClick(object sender, MouseButtonEventArgs e) =>
        _code?.InsertFunction(FunctionList.SelectedItem as LevelFunctionItem);
}
