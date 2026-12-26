using System.Text.RegularExpressions;

using WritingIDE.Core.Model;

namespace WritingIDE.Core.Import;

public enum ForgeItemKind {
    Bible,
    Entry,
    Arc,
    Thread,
    State,
    Chapter,
    Recap,
    StyleGuide,
    Settings,
    Unsorted
}

public enum ForgeItemStatus {
    /// <summary>Nothing in the project has this ID or this name.</summary>
    New,

    /// <summary>The project has an item with the same ID: it will be updated.</summary>
    Update,

    /// <summary>The ID is not in the project but an item with the same name is: the writer decides.</summary>
    NameMatch
}

public enum ForgeChoice {
    /// <summary>Add a new item, update the one with the same ID, or merge into the one with the same name.</summary>
    Apply,

    /// <summary>Import next to the item with the same name, as a separate item.</summary>
    KeepBoth,

    /// <summary>Leave the project as it is.</summary>
    Skip
}

/// <summary>One line of the import preview, and what the writer chose to do with it.</summary>
public sealed class ForgePlanItem : ObservableObject {
    public ForgeItemKind Kind { get; init; }

    /// <summary>What the preview calls it: "Character", "Chapter", "Thread".</summary>
    public string Type { get; init; } = "";

    public string Id { get; init; } = "";

    public string Name { get; init; } = "";

    public ForgeItemStatus Status { get; init; }

    public string Detail { get; init; } = "";

    /// <summary>What to do with the item. Null for a name match the writer has not decided yet.</summary>
    public ForgeChoice? Choice {
        get;
        set {
            if (SetProperty(ref field, value)) {
                OnPropertyChanged(nameof(ChoiceIndex));
            }
        }
    }

    /// <summary>The choices this item allows, in the order a list shows them.</summary>
    public IReadOnlyList<ForgeChoice> Choices => Status == ForgeItemStatus.NameMatch
        ? [ForgeChoice.Apply, ForgeChoice.KeepBoth, ForgeChoice.Skip]
        : [ForgeChoice.Apply, ForgeChoice.Skip];

    public IReadOnlyList<string> ChoiceNames => Choices.Select(ChoiceName).ToList();

    /// <summary>The place of <see cref="Choice"/> in <see cref="Choices"/>, or -1 while it is undecided. For a combo box.</summary>
    public int ChoiceIndex {
        get => Choice is ForgeChoice choice ? Choices.ToList().IndexOf(choice) : -1;
        set => Choice = (value >= 0) && (value < Choices.Count) ? Choices[value] : null;
    }

    public string StatusName => Status switch {
        ForgeItemStatus.Update => "Update",
        ForgeItemStatus.NameMatch => "Same name",
        _ => "New"
    };

    internal object? Imported { get; init; }

    internal object? Existing { get; init; }

    private string ChoiceName(ForgeChoice choice) {
        return choice switch {
            ForgeChoice.KeepBoth => "Keep both",
            ForgeChoice.Skip => "Skip",
            _ => Status switch {
                ForgeItemStatus.Update => "Update",
                ForgeItemStatus.NameMatch => "Merge",
                _ => "Add"
            }
        };
    }
}

/// <summary>How many items of one type the import holds.</summary>
public sealed record ForgeCount(string Type, int New, int Updates, int NameMatches) {
    public int Total => New + Updates + NameMatches;
}

/// <summary>An ID that a field names but that no entry, thread, arc or style rule has.</summary>
public sealed record ForgeBrokenReference(string Id, string Where) {
    public override string ToString() {
        return $"{Id} (in {Where})";
    }
}

public sealed record ForgeImportOptions {
    /// <summary>In a series: the book the chapters go into. Chapter IDs start again in every book.</summary>
    public Book? Book { get; init; }

    /// <summary>The current text of a chapter, which may be newer in an open editor than in the model.</summary>
    public Func<Chapter, string>? GetChapterText { get; init; }

    /// <summary>Replaces a chapter's text, through its editor when it is open.</summary>
    public Action<Chapter, string>? SetChapterText { get; init; }

    /// <summary>Keep the style guide tied to the place it was read from instead of copying it into the project.</summary>
    public bool LinkStyleGuide { get; init; }
}

/// <summary>What an import will do, shown to the writer before anything changes.</summary>
public sealed class ForgeImportPlan {
    public required ForgeDocument Document { get; init; }

    public required ForgeImportOptions Options { get; set; }

    public List<ForgePlanItem> Items { get; } = [];

    public List<ForgeBrokenReference> BrokenReferences { get; } = [];

    public IReadOnlyList<ForgeProblem> Problems => Document.Problems;

    public IEnumerable<ForgeProblem> Unreadable => Document.Problems.Where(static problem => problem.IsUnreadable);

    /// <summary>False while a name match still waits for the writer's decision.</summary>
    public bool IsReady => Items.All(static item => item.Choice is not null);

    public IReadOnlyList<ForgeCount> Counts => Items
        .GroupBy(static item => item.Type)
        .Select(static group => new ForgeCount(group.Key,
            group.Count(static item => item.Status == ForgeItemStatus.New),
            group.Count(static item => item.Status == ForgeItemStatus.Update),
            group.Count(static item => item.Status == ForgeItemStatus.NameMatch)))
        .ToList();
}

/// <summary>What an import did.</summary>
public sealed record ForgeImportSummary(int Added, int Updated, int Skipped) {
    /// <summary>The chapters that were added or changed, in manuscript order.</summary>
    public IReadOnlyList<Chapter> Chapters { get; init; } = [];

    /// <summary>How many chapters had their old text saved as a snapshot before it was replaced.</summary>
    public int Snapshots { get; init; }

    /// <summary>How many links between entries were made from ID references.</summary>
    public int Links { get; init; }

    public int BrokenReferences { get; init; }

    public int UnsortedTexts { get; init; }

    /// <summary>The zip of the saved project made before anything was updated, or null when nothing needed one.</summary>
    public string? BackupPath { get; init; }

    public int Total => Added + Updated;

    public override string ToString() {
        List<string> parts = [$"{Added} added", $"{Updated} updated"];
        if (Skipped > 0) {
            parts.Add($"{Skipped} skipped");
        }
        if (Links > 0) {
            parts.Add($"{Links} links");
        }
        if (BrokenReferences > 0) {
            parts.Add($"{BrokenReferences} broken references");
        }
        if (UnsortedTexts > 0) {
            parts.Add($"{UnsortedTexts} unsorted");
        }
        return string.Join(", ", parts);
    }
}

/// <summary>Finds the IDs a piece of text names: entries, threads, arcs and style rules.</summary>
public static partial class ForgeReferences {
    /// <summary>The entry, thread and arc IDs in a text, in the order they appear.</summary>
    public static IEnumerable<string> Ids(string text) {
        return IdPattern().Matches(text).Select(static match => match.Value);
    }

    /// <summary>The style rule IDs in a text ("S-POV-1").</summary>
    public static IEnumerable<string> RuleIds(string text) {
        return RulePattern().Matches(text).Select(static match => match.Value);
    }

    [GeneratedRegex(@"(?<![A-Za-z0-9-])(?:RUL|LOC|CHR|FAC|HIS|CUL|ITM|TRM|ARC|THR)-[a-z0-9]+(?:-[a-z0-9]+)*")]
    private static partial Regex IdPattern();

    [GeneratedRegex(@"(?<![A-Za-z0-9-])S-[A-Z]{2,4}-\d+\b")]
    private static partial Regex RulePattern();
}