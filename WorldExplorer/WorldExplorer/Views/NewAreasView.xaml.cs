using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace WorldExplorer.Views;

/// <summary>
/// The New Areas tab of Executable Tuning (DataContext: NewAreasModel). Everything is edited in the model; this only passes the
/// buttons on to it (selecting and scrolling to a level that is added), commits the grids' cells before a save, and
/// hands the mouse wheel on to the page.
/// </summary>
public partial class NewAreasView : UserControl
{
    public NewAreasView()
    {
        InitializeComponent();
    }

    private NewAreasModel? Model => DataContext as NewAreasModel;

    /// <summary>Commits a cell or row still being edited in any of the grids (before a save, or a button, reads the model).</summary>
    public void CommitEdits()
    {
        foreach (var grid in new[] { levelGrid, savedGrid, roomGrid })
        {
            grid.CommitEdit(DataGridEditingUnit.Cell, true);
            grid.CommitEdit(DataGridEditingUnit.Row, true);
        }
    }

    private void AddLevel_Click(object sender, RoutedEventArgs e)
    {
        if (Model?.AddLevel() is not { } row) return;
        levelGrid.ScrollIntoView(row);
        levelGrid.CurrentCell = new DataGridCellInfo(row, levelGrid.Columns[1]);
        levelGrid.Focus();
        levelGrid.BeginEdit();
    }

    private void RemoveLevel_Click(object sender, RoutedEventArgs e) => Model?.RemoveLevel();

    private void AddSaved_Click(object sender, RoutedEventArgs e)
    {
        if (Model?.AddSaved() is not { } row) return;
        savedGrid.ScrollIntoView(row);
        savedGrid.CurrentCell = new DataGridCellInfo(row, savedGrid.Columns[1]);
        savedGrid.Focus();
        savedGrid.BeginEdit();
    }

    private void RemoveSaved_Click(object sender, RoutedEventArgs e) => Model?.RemoveSaved();

    private void FindRoom_Click(object sender, RoutedEventArgs e)
    {
        CommitEdits();
        Model?.FindRoom();
    }

    private void GiveBack_Click(object sender, RoutedEventArgs e)
    {
        CommitEdits();
        Model?.GiveBack();
    }

    private void Grid_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || sender is not FrameworkElement { Parent: UIElement parent }) return;
        e.Handled = true;
        parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
        {
            RoutedEvent = UIElement.MouseWheelEvent,
            Source = sender
        });
    }
}
