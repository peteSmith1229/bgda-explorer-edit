using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WorldExplorer.Views;

/// <summary>
/// A dialogue tree as a graph. A line's box is moved by its header; a reply's dot is dragged onto a line to link
/// the reply there, or onto empty space to add a line it leads to. Dragging empty space, or dragging anywhere with
/// the middle button, moves the view over the tree. Double-click empty space for a new line, Ctrl+wheel zooms, Del deletes the selected reply or line. The details panel's boxes apply on Enter or when
/// they lose focus; Esc puts the value back.
/// </summary>
public partial class DialogueView : UserControl
{
    private DialogueEditorViewModel? _editor;

    // A box being moved: the line, where the drag began, and the box's place then.
    private DialogueNodeViewModel? _dragNode;
    private Point _dragStart;
    private Point _dragOrigin;
    private bool _dragMoved;

    // A link being drawn from a reply's dot.
    private DialogueReplyViewModel? _linkFrom;

    // The view being dragged over the tree: with which button, and where the mouse and the scroll bars were.
    private MouseButton? _panButton;
    private Point _panStart;
    private Point _panOffset;
    private bool _panMoved;

    public DialogueView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as DialogueEditorViewModel);
    }

    private void Attach(DialogueEditorViewModel? editor)
    {
        if (_editor != null) _editor.RevealRequested -= Reveal;
        _editor = editor;
        if (_editor != null) _editor.RevealRequested += Reveal;
    }

    /// <summary>Scrolls a line's box into view (after undo or redo, or from the preview).</summary>
    private void Reveal(DialogueNodeViewModel node)
    {
        if (_editor == null) return;
        var zoom = _editor.Zoom;
        var left = node.X * zoom;
        var top = node.Y * zoom;
        var right = (node.X + node.Width) * zoom;
        var bottom = (node.Y + node.Height) * zoom;
        if (left < GraphScroll.HorizontalOffset || right > GraphScroll.HorizontalOffset + GraphScroll.ViewportWidth)
            GraphScroll.ScrollToHorizontalOffset(Math.Max(0, left - 40));
        if (top < GraphScroll.VerticalOffset || bottom > GraphScroll.VerticalOffset + GraphScroll.ViewportHeight)
            GraphScroll.ScrollToVerticalOffset(Math.Max(0, top - 40));
    }

    // ─────────────────────────────────────────────────────────────────────────
    // The graph
    // ─────────────────────────────────────────────────────────────────────────

    private void Node_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_editor == null || (sender as FrameworkElement)?.DataContext is not DialogueNodeViewModel node) return;
        _editor.SelectedNode = node;
        GraphScroll.Focus();
        e.Handled = true;
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_editor == null || (sender as FrameworkElement)?.DataContext is not DialogueNodeViewModel node) return;
        _editor.SelectedNode = node;
        _dragNode = node;
        _dragStart = e.GetPosition(GraphRoot);
        _dragOrigin = new Point(node.X, node.Y);
        _dragMoved = false;
        GraphRoot.CaptureMouse();
        GraphScroll.Focus();
        e.Handled = true;
    }

    private void Reply_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_editor == null || (sender as FrameworkElement)?.DataContext is not DialogueReplyViewModel reply) return;
        _editor.SelectedReply = reply;
        GraphScroll.Focus();
        e.Handled = true;
    }

    private void Port_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_editor == null || (sender as FrameworkElement)?.DataContext is not DialogueReplyViewModel reply) return;
        _editor.SelectedReply = reply;
        if (_editor.IsReadOnly)
        {
            e.Handled = true;
            return;
        }

        _linkFrom = reply;
        DrawLink(e.GetPosition(GraphRoot));
        DragLine.Visibility = Visibility.Visible;
        GraphRoot.CaptureMouse();
        e.Handled = true;
    }

    private void Graph_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_editor == null) return;
        GraphScroll.Focus();
        if (e.ClickCount == 2 && !_editor.IsReadOnly)
        {
            _editor.AddNode(e.GetPosition(GraphRoot));
        }
        else
        {
            // Drags the view; a click that doesn't move lets go of the selection (EndPan).
            StartPan(e);
        }

        e.Handled = true;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Dragging the view over the tree
    // ─────────────────────────────────────────────────────────────────────────

    private void StartPan(MouseButtonEventArgs e)
    {
        if (!GraphScroll.CaptureMouse()) return;
        _panButton = e.ChangedButton;
        _panStart = e.GetPosition(GraphScroll);
        _panOffset = new Point(GraphScroll.HorizontalOffset, GraphScroll.VerticalOffset);
        _panMoved = false;
    }

    private void GraphScroll_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_panButton != null)
        {
            e.Handled = true;   // another button while dragging does nothing
            return;
        }

        // The middle button drags the view from anywhere, over the boxes too.
        if (e.ChangedButton != MouseButton.Middle || _dragNode != null || _linkFrom != null) return;
        GraphScroll.Focus();
        StartPan(e);
        e.Handled = true;
    }

    private void GraphScroll_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_panButton == null) return;
        var moved = e.GetPosition(GraphScroll) - _panStart;
        if (!_panMoved && Math.Abs(moved.X) < 3 && Math.Abs(moved.Y) < 3) return;
        if (!_panMoved)
        {
            _panMoved = true;
            GraphScroll.Cursor = Cursors.ScrollAll;
            GraphScroll.ForceCursor = true;
        }

        GraphScroll.ScrollToHorizontalOffset(_panOffset.X - moved.X);
        GraphScroll.ScrollToVerticalOffset(_panOffset.Y - moved.Y);
        e.Handled = true;
    }

    private void GraphScroll_PreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_panButton is not { } button || e.ChangedButton != button) return;
        var clicked = !_panMoved && button == MouseButton.Left;
        GraphScroll.ReleaseMouseCapture();   // ends it (LostMouseCapture)
        if (clicked && _editor != null) _editor.SelectedNode = null;
        e.Handled = true;
    }

    private void GraphScroll_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, GraphScroll)) return;
        _panButton = null;
        _panMoved = false;
        GraphScroll.ForceCursor = false;
        GraphScroll.Cursor = null;
    }

    private void Graph_MouseMove(object sender, MouseEventArgs e)
    {
        if (_editor == null) return;
        var at = e.GetPosition(GraphRoot);
        if (_dragNode != null)
        {
            var dx = at.X - _dragStart.X;
            var dy = at.Y - _dragStart.Y;
            if (!_dragMoved && Math.Abs(dx) < 3 && Math.Abs(dy) < 3) return;
            _dragMoved = true;
            _editor.MoveNode(_dragNode, _dragOrigin.X + dx, _dragOrigin.Y + dy);
        }
        else if (_linkFrom != null)
        {
            DrawLink(at);
        }
    }

    private void Graph_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_editor == null) return;
        var at = e.GetPosition(GraphRoot);
        if (_dragNode != null)
        {
            var moved = _dragMoved;
            EndDrag();
            if (moved) _editor.SaveLayout();
        }
        else if (_linkFrom != null)
        {
            var from = _linkFrom;
            EndDrag();
            var onto = NodeAt(at);
            var distance = (at - new Point(from.PortX, from.PortY)).Length;
            if (onto != null)
            {
                _editor.Link(from, onto.Index);
            }
            else if (distance > 30)
            {
                // Dropped on empty space: a new line, which the reply leads to.
                _editor.AddNode(new Point(at.X + 8, Math.Max(0, at.Y - DialogueEditorViewModel.HeaderHeight / 2)), from);
            }
        }

        e.Handled = true;
    }

    private void Graph_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if (_dragNode != null && _dragMoved) _editor?.SaveLayout();
        _dragNode = null;
        _linkFrom = null;
        DragLine.Visibility = Visibility.Collapsed;
    }

    private void EndDrag()
    {
        _dragNode = null;
        _linkFrom = null;
        DragLine.Visibility = Visibility.Collapsed;
        if (GraphRoot.IsMouseCaptured) GraphRoot.ReleaseMouseCapture();
    }

    /// <summary>The line whose box is under <paramref name="at"/> (graph coordinates), or null.</summary>
    private DialogueNodeViewModel? NodeAt(Point at) => _editor?.Nodes.LastOrDefault(n =>
        at.X >= n.X && at.X <= n.X + n.Width && at.Y >= n.Y && at.Y <= n.Y + n.Height);

    private void DrawLink(Point to)
    {
        if (_linkFrom == null) return;
        var from = new Point(_linkFrom.PortX + 6, _linkFrom.PortY);
        var reach = Math.Max(40, Math.Abs(to.X - from.X) / 2);
        var figure = new PathFigure(from, new PathSegment[]
        {
            new BezierSegment(new Point(from.X + reach, from.Y), new Point(to.X - reach, to.Y), to, true)
        }, false);
        DragLine.Data = new PathGeometry(new[] { figure });
    }

    private void GraphScroll_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_editor == null || (Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        _editor.Zoom *= e.Delta > 0 ? 1.1 : 1 / 1.1;
        e.Handled = true;
    }

    private void Graph_KeyDown(object sender, KeyEventArgs e)
    {
        if (_editor == null || e.Key != Key.Delete || Keyboard.FocusedElement is TextBox or ComboBox) return;
        var command = _editor.SelectedReply != null ? _editor.DeleteReplyCommand : _editor.DeleteNodeCommand;
        if (command.CanExecute(null)) command.Execute(null);
        e.Handled = true;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // A line's menu
    // ─────────────────────────────────────────────────────────────────────────

    private static DialogueNodeViewModel? MenuNode(object sender) =>
        (sender as FrameworkElement)?.DataContext as DialogueNodeViewModel;

    private void Run(ICommand command, object? parameter)
    {
        if (command.CanExecute(parameter)) command.Execute(parameter);
    }

    private void NodeMenu_AddReply(object sender, RoutedEventArgs e)
    {
        if (_editor != null && MenuNode(sender) is { } node) Run(_editor.AddReplyCommand, node);
    }

    private void NodeMenu_Duplicate(object sender, RoutedEventArgs e)
    {
        if (_editor != null && MenuNode(sender) is { } node) Run(_editor.DuplicateNodeCommand, node);
    }

    private void NodeMenu_Preview(object sender, RoutedEventArgs e)
    {
        if (_editor != null && MenuNode(sender) is { } node) Run(_editor.PreviewFromCommand, node);
    }

    private void NodeMenu_Delete(object sender, RoutedEventArgs e)
    {
        if (_editor != null && MenuNode(sender) is { } node) Run(_editor.DeleteNodeCommand, node);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // The details panel's boxes
    // ─────────────────────────────────────────────────────────────────────────

    private static DialogueValueViewModel? ValueOf(object sender) => sender switch
    {
        ComboBox box => box.Tag as DialogueValueViewModel,
        FrameworkElement element => element.DataContext as DialogueValueViewModel,
        _ => null
    };

    private void ValueBox_KeyDown(object sender, KeyEventArgs e)
    {
        var value = ValueOf(sender);
        if (value == null) return;
        if (e.Key == Key.Enter)
        {
            value.Commit();
            (sender as TextBox)?.SelectAll();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            value.ResetDraft();
            e.Handled = true;
        }
    }

    private void ValueBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => ValueOf(sender)?.Commit();

    private void NameBox_KeyDown(object sender, KeyEventArgs e) => ValueBox_KeyDown(sender, e);

    private void NameBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        // The editable box's own text box losing focus to its list isn't leaving the box.
        if (sender is ComboBox { IsKeyboardFocusWithin: true }) return;
        ValueOf(sender)?.Commit();
    }

    private void NameBox_DropDownClosed(object sender, EventArgs e) => ValueOf(sender)?.Commit();
}
