using JetBlackEngineLib.Data.Appearance;
using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;

namespace WorldExplorer.Controls;

/// <summary>One part of a character or of a piece of armour in <see cref="PartColourPanel"/>'s list, with what is done to it.</summary>
internal sealed class ColourPart : INotifyPropertyChanged
{
    private AreaEdit _edit;

    public ColourPart(int index, AppearanceArea area, AreaEdit edit)
    {
        Index = index;
        Name = PlaceFirst(area.Name);
        Share = area.Share < 0.005 ? "<1%" : $"{area.Share * 100:0}%";
        Before = BrushOf(edit.Original);
        Area = area;
        _edit = edit;
    }

    /// <summary>
    /// "Dark brown (upper body)" as "Upper body (dark brown)": where it is stays true when its colour is changed.
    /// </summary>
    private static string PlaceFirst(string name)
    {
        var at = name.IndexOf(" (", StringComparison.Ordinal);
        if (at <= 0 || !name.EndsWith(')')) return name;
        var place = name[(at + 2)..^1];
        return $"{char.ToUpperInvariant(place[0])}{place[1..]} ({char.ToLowerInvariant(name[0])}{name[1..at]})";
    }

    /// <summary>Its number among the areas.</summary>
    public int Index { get; }
    public string Name { get; }
    public string Share { get; }
    public Brush Before { get; }

    /// <summary>What was found, with the colours it has in the file.</summary>
    public AppearanceArea Area { get; }

    public Brush After => BrushOf(_edit.Gradient);
    public bool IsChanged => _edit.Changes;

    public AreaEdit Edit
    {
        get => _edit;
        set
        {
            _edit = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(After)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChanged)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public override string ToString() => Name;

    /// <summary>A gradient from shadows to highlights.</summary>
    public static Brush BrushOf(AreaGradient gradient)
    {
        var steps = gradient.Steps(9);
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        for (var i = 0; i < steps.Count; i++) brush.GradientStops.Add(new GradientStop(Color.FromRgb(steps[i].R, steps[i].G, steps[i].B), i / (steps.Count - 1.0)));
        brush.Freeze();
        return brush;
    }
}
