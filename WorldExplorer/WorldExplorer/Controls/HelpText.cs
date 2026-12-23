using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;

namespace WorldExplorer.Controls;

/// <summary>
/// An explanation in one short line, with the whole story behind a "More info" link: pointing at the link shows it,
/// clicking keeps it open below the line. View › Always Show More Info opens them all (<see cref="ShowAll"/>).
///
/// <para>Give the short line as <see cref="Text"/> and the rest as <see cref="More"/> (line breaks make paragraphs), or a
/// text made elsewhere as <see cref="Full"/>, whose first sentence is then the short line. With no short line at all the
/// link stands alone, as beside a heading.</para>
/// </summary>
public sealed class HelpText : StackPanel
{
    public const string ShowAllSetting = "Appearance.ShowMoreInfo";

    /// <summary>Longer than this, the text shown when pointing at the link is cut: a tool tip can't be scrolled.</summary>
    private const int LongestTip = 900;

    public static readonly DependencyProperty TextProperty = Register(nameof(Text));
    public static readonly DependencyProperty MoreProperty = Register(nameof(More));
    public static readonly DependencyProperty FullProperty = Register(nameof(Full));

    private static DependencyProperty Register(string name) => DependencyProperty.Register(name, typeof(string), typeof(HelpText),
        new PropertyMetadata(null, (d, _) => ((HelpText)d).Build()));

    /// <summary>The short line.</summary>
    public string? Text
    {
        get => (string?)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>The whole story.</summary>
    public string? More
    {
        get => (string?)GetValue(MoreProperty);
        set => SetValue(MoreProperty, value);
    }

    /// <summary>A text to divide into the two (<see cref="TextSummary"/>), instead of giving them.</summary>
    public string? Full
    {
        get => (string?)GetValue(FullProperty);
        set => SetValue(FullProperty, value);
    }

    // ── opening them all ──

    private static bool _showAll;
    private static event Action? ShowAllChanged;

    /// <summary>Every one of them open, for people who like to read. Remembered in the settings by who sets it.</summary>
    public static bool ShowAll
    {
        get => _showAll;
        set
        {
            if (_showAll == value) return;
            _showAll = value;
            ShowAllChanged?.Invoke();
        }
    }

    private readonly TextBlock _line = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _details = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Border _box;
    private readonly Run _linkText = new("More info");
    private readonly Hyperlink _link;
    private readonly TextBlock _tip = new() { TextWrapping = TextWrapping.Wrap };
    private bool? _open;   // clicked open or shut; null: as ShowAll says

    public HelpText()
    {
        Margin = new Thickness(0, 0, 0, 8);
        TextElement.SetFontSize(this, 12);
        SetResourceReference(TextElement.ForegroundProperty, "Brush.TextSecondary");

        // focused, it is underlined: the dotted box would be drawn round it each time a page opens with it as the first thing on it
        _link = new Hyperlink(_linkText) { TextDecorations = null, Cursor = Cursors.Hand, FocusVisualStyle = null };
        _link.GotKeyboardFocus += (_, _) => _link.TextDecorations = TextDecorations.Underline;
        _link.LostKeyboardFocus += (_, _) => _link.TextDecorations = null;
        _link.SetResourceReference(TextElement.ForegroundProperty, "Brush.Accent");
        _link.MouseEnter += (_, _) => _link.TextDecorations = TextDecorations.Underline;
        _link.MouseLeave += (_, _) => _link.TextDecorations = null;
        _link.Click += (_, _) =>
        {
            _open = !IsOpen;
            ShowDetails();
        };
        ToolTipService.SetInitialShowDelay(_link, 250);
        ToolTipService.SetShowDuration(_link, 120000);

        _box = new Border
        {
            BorderThickness = new Thickness(2, 0, 0, 0),
            Padding = new Thickness(10, 2, 0, 2),
            Margin = new Thickness(0, 6, 0, 2),
            Visibility = Visibility.Collapsed,
            Child = new ScrollViewer
            {
                MaxHeight = 220,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(0, 0, 8, 0),
                Focusable = false,
                Content = _details
            }
        };
        _box.SetResourceReference(Border.BorderBrushProperty, "Brush.Accent");

        Children.Add(_line);
        Children.Add(_box);

        // Only while on screen: the event is static, and would keep a closed window alive.
        Loaded += (_, _) =>
        {
            ShowAllChanged -= OnShowAllChanged;
            ShowAllChanged += OnShowAllChanged;
            ShowDetails();
        };
        Unloaded += (_, _) => ShowAllChanged -= OnShowAllChanged;
    }

    private bool IsOpen => _open ?? _showAll;

    private void OnShowAllChanged()
    {
        _open = null;
        ShowDetails();
    }

    private void Build()
    {
        var (line, more) = Full != null ? TextSummary.Split(Full) : (Text?.Trim() ?? "", More?.Trim() ?? "");
        _line.Inlines.Clear();
        if (line.Length > 0) _line.Inlines.Add(new Run(line));
        if (more.Length > 0)
        {
            if (line.Length > 0) _line.Inlines.Add(new Run("  "));
            _line.Inlines.Add(_link);
            // a little air between the paragraphs
            _details.Text = more.Replace("\n", "\n\n");
            _tip.Text = more.Length <= LongestTip
                ? _details.Text
                : _details.Text[..LongestTip].TrimEnd() + " …\n\nClick to read all of it.";
            _link.ToolTip = _tip;
        }

        AutomationProperties.SetName(this, more.Length > 0 ? line + " " + more : line);
        // not this element's own Visibility: that may be bound
        _line.Visibility = line.Length + more.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowDetails();
    }

    private void ShowDetails()
    {
        var open = IsOpen && _line.Inlines.Contains(_link);
        _box.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        _linkText.Text = open ? "Less" : "More info";
        ToolTipService.SetIsEnabled(_link, !open);
    }
}
