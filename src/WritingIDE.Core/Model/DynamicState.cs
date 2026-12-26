namespace WritingIDE.Core.Model;

/// <summary>
/// One value of a character's current state ("Location = LOC-saltgate-harbor, as of ch-06"). Unlike an attribute, which
/// is a fixed fact, a state value changes as the story moves and records the chapter that last changed it.
/// </summary>
public sealed class StateValue : ObservableObject {
    public StateValue() {
    }

    public StateValue(string field, string value, string asOf) {
        Field = field;
        Value = value;
        AsOf = asOf;
    }

    public string Field { get; set => SetProperty(ref field, value); } = "";

    public string Value { get; set => SetProperty(ref field, value); } = "";

    /// <summary>The chapter that last changed the value, as a chapter ID ("ch-06").</summary>
    public string AsOf { get; set => SetProperty(ref field, value); } = "";
}

/// <summary>A row of the bible's Relationship Matrix: where two characters stand, and which way it is heading.</summary>
public sealed class RelationshipState : ObservableObject {
    public const string Rising = "\u2191";
    public const string Falling = "\u2193";
    public const string Steady = "\u2192";

    /// <summary>The two entries, as Novel Forge writes them ("CHR-wren-ashby \u2194 CHR-kael-ashby").</summary>
    public string Pair { get; set => SetProperty(ref field, value); } = "";

    public string Status { get; set => SetProperty(ref field, value); } = "";

    /// <summary><see cref="Rising"/>, <see cref="Falling"/> or <see cref="Steady"/>.</summary>
    public string Trend { get; set => SetProperty(ref field, value); } = "";

    public string LastShift { get; set => SetProperty(ref field, value); } = "";

    public string AsOf { get; set => SetProperty(ref field, value); } = "";
}

/// <summary>A row of the bible's World State table: something about the world that changes ("The harbour: blockaded, as of ch-04").</summary>
public sealed class WorldStateValue : ObservableObject {
    public string Element { get; set => SetProperty(ref field, value); } = "";

    public string State { get; set => SetProperty(ref field, value); } = "";

    public string AsOf { get; set => SetProperty(ref field, value); } = "";
}