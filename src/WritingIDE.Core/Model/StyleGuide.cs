using System.Collections.ObjectModel;

namespace WritingIDE.Core.Model;

/// <summary>A rule of the style guide: a permanent ID and one instruction, such as <c>S-POV-1 Person: close third</c>.</summary>
public sealed class StyleRule : ObservableObject {
    public StyleRule() {
    }

    public StyleRule(string id, string text) {
        Id = id;
        Text = text;
    }

    public string Id { get; set => SetProperty(ref field, value); } = "";

    public string Text { get; set => SetProperty(ref field, value); } = "";
}

/// <summary>What Novel Forge calls a section of the style guide, the prefix of its rule IDs and its file in folder form.</summary>
public sealed record StyleSectionInfo(int Number, string Title, string RulePrefix, string FileName) {
    public bool HasRules => RulePrefix.Length > 0;
}

/// <summary>One numbered section of the style guide.</summary>
public sealed class StyleSection : ObservableObject {
    public StyleSection() {
        Track(Rules, nameof(Rules));
    }

    public int Number { get; set => SetProperty(ref field, value); }

    public string Title { get; set => SetProperty(ref field, value); } = "";

    public ObservableCollection<StyleRule> Rules { get; } = [];

    /// <summary>
    /// The section's text other than its rules: all of it for the Do / Don't sheet and the reference passages, which
    /// have no rule IDs.
    /// </summary>
    public string Body { get; set => SetProperty(ref field, value); } = "";

    public StyleSectionInfo? Info => StyleGuide.StandardSections.FirstOrDefault(info => info.Number == Number);
}

/// <summary>
/// The style guide: how the prose is written. It holds no character names, places or plot, so one guide can serve
/// several books; a guide shared that way lives outside the project and is named by <see cref="ExternalPath"/>.
/// </summary>
public sealed class StyleGuide : ObservableObject {
    public static IReadOnlyList<StyleSectionInfo> StandardSections { get; } = [
        new(1, "Point of View & Narrative Distance", "S-POV", "01-pov.md"),
        new(2, "Tense", "S-TNS", "02-tense.md"),
        new(3, "Pacing & Structure", "S-PAC", "03-pacing.md"),
        new(4, "Sentence Rhythm & Syntax", "S-RHY", "04-rhythm.md"),
        new(5, "Dialogue Mechanics", "S-DLG", "05-dialogue.md"),
        new(6, "Vocabulary & Diction", "S-VOC", "06-vocabulary.md"),
        new(7, "Interiority & Emotion", "S-INT", "07-interiority.md"),
        new(8, "Content & Heat Levels", "S-CNT", "08-content.md"),
        new(9, "Formatting", "S-FMT", "09-formatting.md"),
        new(10, "Do / Don't Quick Sheet", "", "index.md"),
        new(11, "Reference Passages", "", "11-exemplars.md")
    ];

    public StyleGuide() {
        Track(Header, nameof(Header));
        Track(Sections, nameof(Sections));
    }

    /// <summary>Guide name, Version, Derived from, Last updated, Portability check.</summary>
    public FieldList Header { get; } = [];

    /// <summary>The guide's sections, in order.</summary>
    public ObservableCollection<StyleSection> Sections { get; } = [];

    /// <summary>
    /// The file or folder of a guide kept outside the project and shared between books; "" for a guide of the
    /// project's own. Editing a shared guide changes it for every book that uses it, so the app warns first.
    /// </summary>
    public string ExternalPath { get; set => SetProperty(ref field, value); } = "";

    /// <summary>Anything in the guide that fitted no section, kept as it was written.</summary>
    public string Unsorted { get; set => SetProperty(ref field, value); } = "";

    public bool IsShared => ExternalPath.Length > 0;

    public string Name => Header.Get("Guide name");

    public IEnumerable<StyleRule> Rules => Sections.SelectMany(static section => section.Rules);

    public StyleRule? FindRule(string id) {
        return Rules.FirstOrDefault(rule => rule.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The next unused rule ID of a section ("S-POV-4"). Rule IDs are permanent, so gaps are never filled.</summary>
    public string NextRuleId(StyleSectionInfo section) {
        int highest = 0;
        foreach (StyleRule rule in Rules) {
            if (rule.Id.StartsWith(section.RulePrefix + "-", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(rule.Id.AsSpan(section.RulePrefix.Length + 1), out int number)) {
                highest = Math.Max(highest, number);
            }
        }
        return $"{section.RulePrefix}-{highest + 1}";
    }
}