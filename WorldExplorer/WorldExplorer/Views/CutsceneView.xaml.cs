using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace WorldExplorer.Views;

/// <summary>
/// Shows a cutscene's settings, cast and keyframes and lets their values be
/// changed. A value is applied on Enter or when the box loses focus (a box with
/// a list also when the list closes on a choice); Esc puts the current value back.
/// </summary>
public partial class CutsceneView : UserControl
{
    private CutsceneEditorViewModel? _editor;

    public CutsceneView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as CutsceneEditorViewModel);
    }

    private void Attach(CutsceneEditorViewModel? editor)
    {
        if (_editor != null)
        {
            _editor.RevealRequested -= Reveal;
            if (_editor.Preview != null) _editor.Preview.PropertyChanged -= PreviewChanged;
        }

        _editor = editor;
        if (_editor != null)
        {
            _editor.RevealRequested += Reveal;
            if (_editor.Preview != null) _editor.Preview.PropertyChanged += PreviewChanged;
        }

        LayOutPreview();
    }

    // ───────────────────────────── the preview ─────────────────────────────

    private const string PreviewHeightSetting = "Cutscene.PreviewHeight";

    private void PreviewChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CutscenePreviewViewModel.IsShown)) LayOutPreview();
    }

    /// <summary>Gives the preview its room above the keyframes, or takes it away.</summary>
    private void LayOutPreview()
    {
        var shown = _editor?.Preview?.IsShown == true;
        PreviewView.Visibility = PreviewSplitter.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        PreviewRow.Height = shown ? new GridLength(Math.Clamp(App.Settings.Get(PreviewHeightSetting, 340.0), 120, 2000)) : new GridLength(0);
    }

    private void PreviewSplitter_DragCompleted(object sender, System.Windows.Controls.Primitives.DragCompletedEventArgs e) =>
        App.Settings[PreviewHeightSetting] = PreviewRow.ActualHeight;

    /// <summary>A click anywhere on a keyframe, but for its buttons, shows its moment in the preview.</summary>
    private void KeyframeList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!IsIn<Button>(e.OriginalSource)) ShowMomentOf(e.OriginalSource);
    }

    /// <summary>So does coming to one of its boxes with the keyboard.</summary>
    private void KeyframeList_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (Mouse.LeftButton != MouseButtonState.Pressed && !IsIn<Button>(e.OriginalSource)) ShowMomentOf(e.OriginalSource);
    }

    private void ShowMomentOf(object source)
    {
        for (var at = source as DependencyObject; at != null && !ReferenceEquals(at, KeyframeList); at = ParentOf(at))
        {
            if (at is not ListBoxItem { DataContext: CutsceneKeyframeViewModel row }) continue;
            _editor?.Preview?.JumpTo(row.Keyframe);
            return;
        }
    }

    private static bool IsIn<T>(object source) where T : DependencyObject
    {
        for (var at = source as DependencyObject; at != null; at = ParentOf(at))
        {
            if (at is T) return true;
        }

        return false;
    }

    /// <summary>What an element is in; for a piece of text, which isn't a visual, what its text is in.</summary>
    private static DependencyObject? ParentOf(DependencyObject at) =>
        at is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D ? System.Windows.Media.VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at);

    private void Reveal(CutsceneKeyframeViewModel keyframe)
    {
        if (_editor?.KeyframesView.Contains(keyframe) == true) KeyframeList.ScrollIntoView(keyframe);
    }

    private static EditValueViewModel? ValueOf(object sender) =>
        (sender as FrameworkElement)?.DataContext as EditValueViewModel;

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

    private void ValueBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        => ValueOf(sender)?.Commit();

    /// <summary>A value picked from a list is applied as soon as the list closes on it.</summary>
    private void Choice_DropDownClosed(object? sender, EventArgs e)
    {
        if (sender is ComboBox { SelectedItem: not null }) ValueOf(sender)?.Commit();
    }

    /// <summary>What was typed in a box with a list is applied when the focus leaves the box and its list.</summary>
    private void Choice_IsKeyboardFocusWithinChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is false && sender is ComboBox { IsDropDownOpen: false }) ValueOf(sender)?.Commit();
    }

    private void Find_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        if (_editor == null) return;
        if (!_editor.ShowKeyframes)
        {
            _editor.SelectedSection = _editor.Sections.FirstOrDefault(s => s.Kind == CutsceneSectionKind.Keyframes);
        }

        // The filter box appears with the keyframes; focus it once it is shown.
        Dispatcher.BeginInvoke(() =>
        {
            FilterBox.Focus();
            FilterBox.SelectAll();
        }, System.Windows.Threading.DispatcherPriority.Input);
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
