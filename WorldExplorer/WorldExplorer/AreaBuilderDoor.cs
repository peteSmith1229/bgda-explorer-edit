// One side of a way between two levels, as it is filled in in Build Area: no window in it, so it can be tested.
using System;
using System.Globalization;
using WorldExplorer.Infrastructure;

namespace WorldExplorer;

public sealed class AreaBuilderDoor : ObservableObject
{
    /// <summary>How near a hero must be to the door spot for its prompt to show, in the game's units.</summary>
    public const double Reach = 48;

    private string _doorX = "", _doorY = "", _arriveX = "", _arriveY = "", _facing = "", _icon = "north", _english = "", _key = "";
    private string _french = "", _german = "", _italian = "", _spanish = "";

    public string DoorX { get => _doorX; set => SetProperty(ref _doorX, value); }
    public string DoorY { get => _doorY; set => SetProperty(ref _doorY, value); }
    public string ArriveX { get => _arriveX; set => SetProperty(ref _arriveX, value); }
    public string ArriveY { get => _arriveY; set => SetProperty(ref _arriveY, value); }

    /// <summary>Degrees (0 is +x, 90 is +y), or empty: away from the door.</summary>
    public string Facing { get => _facing; set => SetProperty(ref _facing, value ?? ""); }

    public string Icon { get => _icon; set => SetProperty(ref _icon, value ?? "north"); }
    public string English { get => _english; set => SetProperty(ref _english, value); }
    public string French { get => _french; set => SetProperty(ref _french, value); }
    public string German { get => _german; set => SetProperty(ref _german, value); }
    public string Italian { get => _italian; set => SetProperty(ref _italian, value); }
    public string Spanish { get => _spanish; set => SetProperty(ref _spanish, value); }

    /// <summary>The prompt's key in the level's text, or empty: one is made from the other level's name.</summary>
    public string Key { get => _key; set => SetProperty(ref _key, value); }

    private static (double X, double Y)? At(string x, string y) =>
        double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out var px) && double.TryParse(y, NumberStyles.Float, CultureInfo.InvariantCulture, out var py)
            ? (px, py) : null;

    public (double X, double Y)? Door => At(DoorX, DoorY);
    public (double X, double Y)? Arrive => At(ArriveX, ArriveY);

    /// <summary>The way the heroes face as they arrive, in degrees.</summary>
    public double FacingDegrees
    {
        get
        {
            if (double.TryParse(Facing, NumberStyles.Float, CultureInfo.InvariantCulture, out var degrees)) return degrees;
            if (Door is not { } door || Arrive is not { } arrive || (door.X == arrive.X && door.Y == arrive.Y)) return 90;
            return ((Math.Atan2(arrive.Y - door.Y, arrive.X - door.X) * 180 / Math.PI) + 360) % 360;
        }
    }

    /// <summary>What is still to fill in, or null when nothing is.</summary>
    public string? Missing =>
        Door == null ? "click where the door is"
        : Arrive == null ? "click where the heroes arrive"
        : string.IsNullOrWhiteSpace(English) ? "write the prompt"
        : null;

    public AreaBuilderDoorFields ToFields(string otherLevel)
    {
        var other = AreaBuilderModel.CleanName(otherLevel);
        return new AreaBuilderDoorFields
        {
            TriggerX = DoorX, TriggerY = DoorY, ArriveX = ArriveX, ArriveY = ArriveY,
            Facing = FacingDegrees.ToString("0.##", CultureInfo.InvariantCulture), Icon = Icon,
            PromptKey = Key.Trim().Length > 0 ? Key.Trim() : other.Length == 0 ? "" : $"To{char.ToUpperInvariant(other[0])}{other[1..]}",
            Prompts = new[] { English, French, German, Italian, Spanish },
        };
    }
}
