using System.Collections.ObjectModel;

namespace WritingIDE.Core.Model;

/// <summary>Where a chapter's beat sheet stands. Novel Forge writes these as draft-outline, approved and drafted.</summary>
public enum OutlineStatus {
    DraftOutline,
    Approved,
    Drafted
}

/// <summary>One numbered beat of an outlined scene.</summary>
public sealed class OutlineBeat : ObservableObject {
    public OutlineBeat() {
    }

    public OutlineBeat(string text) {
        Text = text;
    }

    public string Text { get; set => SetProperty(ref field, value); } = "";
}

/// <summary>A scene of a chapter's beat sheet: <c>## Scene N — Title</c>, its fields and its numbered beats.</summary>
public sealed class OutlineScene : ObservableObject {
    public const string OutcomeYes = "yes";
    public const string OutcomeNo = "no";
    public const string OutcomeYesBut = "yes-but";
    public const string OutcomeNoAnd = "no-and";

    public static IReadOnlyList<string> Outcomes { get; } = [OutcomeYes, OutcomeNo, OutcomeYesBut, OutcomeNoAnd];

    public OutlineScene() {
        Track(Fields, nameof(Fields));
        Track(Beats, nameof(Beats));
    }

    public int Number { get; set => SetProperty(ref field, value); }

    public string Title { get; set => SetProperty(ref field, value); } = "";

    /// <summary>
    /// POV (one per scene), Location / time, Present, Entering state, Scene goal, Conflict / obstacle, Turning point,
    /// Outcome, Exit state, Continuity anchors, Must include, Target words; plus any field of the writer's own.
    /// </summary>
    public FieldList Fields { get; } = [];

    public ObservableCollection<OutlineBeat> Beats { get; } = [];

    public string PointOfView => Fields.Get("POV");

    public string Outcome => Fields.Get("Outcome");
}

/// <summary>A chapter's beat sheet (<c>outlines/ch-NN.md</c>): what each scene is for, before any prose exists.</summary>
public sealed class ChapterOutline : ObservableObject {
    public ChapterOutline() {
        Track(Header, nameof(Header));
        Track(Scenes, nameof(Scenes));
    }

    public OutlineStatus Status { get; set => SetProperty(ref field, value); } = OutlineStatus.DraftOutline;

    /// <summary>
    /// Chapter POV(s), Story date / time, Picks up from, Chapter purpose, Arc beats served, Threads, Target length,
    /// Characters present, Last updated.
    /// </summary>
    public FieldList Header { get; } = [];

    public ObservableCollection<OutlineScene> Scenes { get; } = [];

    /// <summary>Chapter Turn: the image or line the chapter ends on.</summary>
    public string EndsOn { get; set => SetProperty(ref field, value); } = "";

    /// <summary>Chapter Turn: the question the reader is left with.</summary>
    public string OpenQuestion { get; set => SetProperty(ref field, value); } = "";

    public string DraftingNotes { get; set => SetProperty(ref field, value); } = "";

    /// <summary>Anything in the outline file that fitted none of the above, kept as it was written.</summary>
    public string Unsorted { get; set => SetProperty(ref field, value); } = "";

    /// <summary>The status as Novel Forge writes it.</summary>
    public static string FormatStatus(OutlineStatus status) {
        return status switch {
            OutlineStatus.Approved => "approved",
            OutlineStatus.Drafted => "drafted",
            _ => "draft-outline"
        };
    }

    public static OutlineStatus ParseStatus(string text) {
        string status = ForgeFields.Normalize(ForgeTags.Strip(text));
        return status switch {
            "approved" => OutlineStatus.Approved,
            "drafted" => OutlineStatus.Drafted,
            _ => OutlineStatus.DraftOutline
        };
    }
}