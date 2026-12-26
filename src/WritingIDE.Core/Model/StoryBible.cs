using System.Collections.ObjectModel;

namespace WritingIDE.Core.Model;

/// <summary>
/// The parts of a Novel Forge story bible that are about the story as a whole: its header, premise, setting overview,
/// plot structure notes and changelog. Entries (characters, places, rules...) are the project's story elements, and
/// arcs, threads and dynamic state have their own collections on the project.
/// </summary>
/// <remarks>
/// The lists only hold what was written: a missing field means "not said". Where the project already knows the answer
/// (its name, genre, logline and target length), an empty field falls back to it when the bible is written out.
/// </remarks>
public sealed class StoryBible : ObservableObject {
    public StoryBible() {
        Track(Header, nameof(Header));
        Track(Premise, nameof(Premise));
        Track(Setting, nameof(Setting));
        Track(PlotStructure, nameof(PlotStructure));
        Track(Changelog, nameof(Changelog));
    }

    /// <summary>Series / Book, Genre / Subgenre, Target length, Audience &amp; content notes, Last updated, State as of.</summary>
    public FieldList Header { get; } = [];

    /// <summary>Section 1: Logline, Hook, Central question, Themes, Tone &amp; comps, Romance spine.</summary>
    public FieldList Premise { get; } = [];

    /// <summary>The overview at the top of section 3: era, geography, calendar and travel times. The places follow it.</summary>
    public FieldList Setting { get; } = [];

    /// <summary>The top of section 7: Structure model and POV plan. The arcs follow it.</summary>
    public FieldList PlotStructure { get; } = [];

    /// <summary>Section 10, oldest first.</summary>
    public ObservableCollection<ChangelogEntry> Changelog { get; } = [];

    /// <summary>The chapter the Dynamic State section is true as of ("ch-06"), or "" before the first sync.</summary>
    public string StateAsOf {
        get => Header.Get("State as of");
        set => Header.Set("State as of", value);
    }

    public bool IsEmpty => (Header.Count == 0) && (Premise.Count == 0) && (Setting.Count == 0) && (PlotStructure.Count == 0) && (Changelog.Count == 0);

    /// <summary>Adds a changelog line dated today.</summary>
    public void Log(string command, string change) {
        Changelog.Add(new ChangelogEntry(DateOnly.FromDateTime(DateTime.Now).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), command, change));
    }
}

/// <summary>A line of the bible's changelog: <c>YYYY-MM-DD · command · what changed</c>.</summary>
public sealed record ChangelogEntry(string Date, string Command, string Change) {
    public override string ToString() {
        return $"{Date} \u00B7 {Command} \u00B7 {Change}";
    }
}

/// <summary>
/// A plot arc from section 7 of the bible: a table of beats, each with a target chapter, a summary and a status. The
/// project's beat sheet is its main arc; further arcs (a romance, a subplot) are kept as these.
/// </summary>
public sealed class PlotArc : ObservableObject {
    public PlotArc(string name) {
        Name = name;
        Track(Beats, nameof(Beats));
    }

    /// <summary>The arc's permanent Novel Forge ID, such as <c>ARC-main</c>. Given by the project when the arc is added.</summary>
    public string ForgeId { get; set => SetProperty(ref field, value); } = "";

    public string Name { get; set => SetProperty(ref field, value); }

    public ObservableCollection<Beat> Beats { get; } = [];

    public override string ToString() {
        return Name;
    }
}

/// <summary>
/// Text from an imported file that fitted nowhere. Nothing a writer wrote is ever dropped: it is kept here, with where
/// it came from, to be filed by hand.
/// </summary>
public sealed class UnsortedText : ObservableObject {
    public UnsortedText() {
    }

    public UnsortedText(string source, string text) {
        Source = source;
        Text = text;
    }

    /// <summary>The file, and the heading in it, that the text was under ("story-bible.md \u203A 4. Characters").</summary>
    public string Source { get; set => SetProperty(ref field, value); } = "";

    public string Text { get; set => SetProperty(ref field, value); } = "";
}