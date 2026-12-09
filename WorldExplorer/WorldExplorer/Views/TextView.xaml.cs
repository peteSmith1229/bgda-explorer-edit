using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace WorldExplorer.Views;

/// <summary>
/// A text table's keys with their five languages. A text is applied on Enter or when its box loses focus; Esc puts
/// it back. Focusing a box selects its key (for the preview, Remove and Fill missing).
/// </summary>
public partial class TextView : UserControl
{
    private TextEditorViewModel? _editor;

    public TextView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as TextEditorViewModel);
    }

    private void Attach(TextEditorViewModel? editor)
    {
        if (_editor != null) _editor.RevealRequested -= Reveal;
        _editor = editor;
        if (_editor != null) _editor.RevealRequested += Reveal;
    }

    private void Reveal(TextRowViewModel row) => RowList.ScrollIntoView(row);

    private static TextCellViewModel? CellOf(object sender) =>
        (sender as FrameworkElement)?.DataContext as TextCellViewModel;

    private void CellBox_KeyDown(object sender, KeyEventArgs e)
    {
        var cell = CellOf(sender);
        if (cell == null) return;
        if (e.Key == Key.Enter)
        {
            cell.Commit();
            (sender as TextBox)?.SelectAll();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            cell.ResetDraft();
            e.Handled = true;
        }
    }

    private void CellBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => CellOf(sender)?.Commit();

    private void CellBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (_editor != null && CellOf(sender) is { } cell) _editor.SelectedRow = cell.Row;
    }

    private void Find_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        FilterBox.Focus();
        FilterBox.SelectAll();
    }

    private void FilterBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _editor != null)
        {
            _editor.FilterText = "";
            e.Handled = true;
        }
    }
}
