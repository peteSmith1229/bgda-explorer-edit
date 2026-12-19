using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace WorldExplorer.Views;

/// <summary>
/// Summary page for containers: facts with the Contents tree beside them, then notes, the level budget and unsaved
/// changes. Clicking a file in the Contents tree (or pressing Enter on it) opens it as the explorer does; clicking a
/// group's row opens or closes it.
/// </summary>
public partial class OverviewView : UserControl
{
    /// <summary>The width the facts and everything below them keep on a wide page.</summary>
    private const double PageWidth = 920;

    /// <summary>Narrower than this, Contents goes under the facts instead of beside them.</summary>
    private const double SideBySideWidth = 900;

    /// <summary>The Contents card's width beside the facts, and the gap before it.</summary>
    private const double ContentsWidth = 420, ContentsGap = 14;

    public OverviewView()
    {
        InitializeComponent();
        SizeChanged += (_, _) => ArrangeTopRow();
        DataContextChanged += (_, _) => ArrangeTopRow();
    }

    /// <summary>The vertical scroll bar coming or going changes the room the page has.</summary>
    private void Scroller_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.ViewportWidthChange != 0) ArrangeTopRow();
    }

    /// <summary>Puts Contents to the right of the facts when there is room, else under them.</summary>
    private void ArrangeTopRow()
    {
        // The scroll viewer's visible width leaves out its vertical scroll bar; the view's own width doesn't, and
        // a row that wide had its right edge (the Contents card's border) cut off by the bar's width.
        var width = Scroller.ViewportWidth > 0 ? Scroller.ViewportWidth : ActualWidth;
        var available = width - 56;   // the page's side margins
        if (available <= 0) return;
        var hasContents = (DataContext as OverviewModel)?.HasContents == true;
        var sideBySide = hasContents && available >= SideBySideWidth;
        if (sideBySide)
        {
            Grid.SetRow(ContentsCard, 0);
            Grid.SetColumn(ContentsCard, 1);
            ContentsCard.Margin = new Thickness(ContentsGap, 0, 0, 0);
            ContentsCard.Width = ContentsWidth;
            TopRow.Width = Math.Min(available, PageWidth + ContentsGap + ContentsWidth);
        }
        else
        {
            Grid.SetRow(ContentsCard, 1);
            Grid.SetColumn(ContentsCard, 0);
            ContentsCard.Margin = new Thickness(0, ContentsGap, 0, 0);
            ContentsCard.Width = double.NaN;   // as wide as the facts
            TopRow.Width = Math.Min(available, PageWidth);
        }
    }

    /// <summary>A click on a group's row opens or closes it (the expander arrow does that itself).</summary>
    private void ContentsTree_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var source = e.OriginalSource as DependencyObject;
        if (Ancestor<ToggleButton>(source) != null) return;
        if (ItemAt(source) is { DataContext: OverviewContentGroup group } item)
        {
            group.IsExpanded = !group.IsExpanded;
            item.IsSelected = true;
            item.Focus();
            e.Handled = true;
        }
    }

    /// <summary>A click on a file opens it, as the explorer does.</summary>
    private void ContentsTree_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (ItemAt(e.OriginalSource as DependencyObject)?.DataContext is OverviewContentFile file)
        {
            file.Open();
            e.Handled = true;
        }
    }

    private void ContentsTree_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        switch (ContentsTree.SelectedItem)
        {
            case OverviewContentFile file:
                file.Open();
                e.Handled = true;
                break;
            case OverviewContentGroup group:
                group.IsExpanded = !group.IsExpanded;
                e.Handled = true;
                break;
        }
    }

    /// <summary>The innermost tree row <paramref name="source"/> is in, if any.</summary>
    private static TreeViewItem? ItemAt(DependencyObject? source) => Ancestor<TreeViewItem>(source);

    private static T? Ancestor<T>(DependencyObject? source) where T : DependencyObject
    {
        while (source != null && source is not T)
        {
            source = source is Visual ? VisualTreeHelper.GetParent(source) : LogicalTreeHelper.GetParent(source);
        }

        return source as T;
    }
}
