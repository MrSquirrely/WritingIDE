using System.Collections.ObjectModel;

namespace WritingIDE.Core.Model;

/// <summary>An arc digest (recap section B): several older chapters compressed into one block.</summary>
public sealed class ArcDigest : ObservableObject {
    /// <summary>The block's heading, usually a chapter range ("ch-01 to ch-05 \u2014 The Lighthouse").</summary>
    public string Title { get; set => SetProperty(ref field, value); } = "";

    public string Events { get; set => SetProperty(ref field, value); } = "";

    public string Turns { get; set => SetProperty(ref field, value); } = "";

    public string StillLoadBearing { get; set => SetProperty(ref field, value); } = "";
}

/// <summary>
/// What a synced chapter did (recap section C, or <c>recap/ch-NN.md</c>). The chapter is named by its ID rather than
/// held as an object, because a recap can cover chapters the project no longer has.
/// </summary>
public sealed class ChapterRecap : ObservableObject {
    public ChapterRecap() {
        Track(Fields, nameof(Fields));
    }

    public string ChapterId { get; set => SetProperty(ref field, value); } = "";

    public string Title { get; set => SetProperty(ref field, value); } = "";

    /// <summary>
    /// POV, When / where, Duration, Summary, Character changes, Reveals / info gained, Threads, Notable lines &amp;
    /// images, Ends on, Words.
    /// </summary>
    public FieldList Fields { get; } = [];

    /// <summary>The digest this chapter was folded into once it left the recent chapters; "" while it is still recent.</summary>
    public string FoldedInto { get; set => SetProperty(ref field, value); } = "";

    public bool IsFolded => FoldedInto.Length > 0;

    public string EndsOn => Fields.Get("Ends on");
}

/// <summary>A row of the recap's timeline (section D).</summary>
public sealed class TimelineRow : ObservableObject {
    public string Chapter { get; set => SetProperty(ref field, value); } = "";

    public string StoryDate { get; set => SetProperty(ref field, value); } = "";

    public string Elapsed { get; set => SetProperty(ref field, value); } = "";

    public string Locations { get; set => SetProperty(ref field, value); } = "";

    public string PointOfView { get; set => SetProperty(ref field, value); } = "";
}

/// <summary>A continuity flag (section E): a small fact a chapter fixed, such as <c>ch-01 · The inn has three floors.</c></summary>
public sealed class ContinuityFlag : ObservableObject {
    public ContinuityFlag() {
    }

    public ContinuityFlag(string chapter, string text) {
        Chapter = chapter;
        Text = text;
    }

    public string Chapter { get; set => SetProperty(ref field, value); } = "";

    public string Text { get; set => SetProperty(ref field, value); } = "";
}

/// <summary>The story recap: a compressed memory of what has happened so far, updated when a finished chapter is synced.</summary>
public sealed class StoryRecap : ObservableObject {
    /// <summary>How many chapters section C keeps in full unless <c>novel-forge.md</c> says otherwise.</summary>
    public const int DefaultRecentChapters = 5;

    /// <summary>The longest section A may be, in words.</summary>
    public const int StorySoFarWordLimit = 300;

    public StoryRecap() {
        Track(Header, nameof(Header));
        Track(Digests, nameof(Digests));
        Track(Chapters, nameof(Chapters));
        Track(Timeline, nameof(Timeline));
        Track(Flags, nameof(Flags));
    }

    /// <summary>Last synced chapter, Total drafted words, Last updated.</summary>
    public FieldList Header { get; } = [];

    /// <summary>Section A: the whole book to date.</summary>
    public string StorySoFar { get; set => SetProperty(ref field, value); } = "";

    /// <summary>Section B.</summary>
    public ObservableCollection<ArcDigest> Digests { get; } = [];

    /// <summary>Every synced chapter in reading order: the recent ones in full (section C), and older ones marked as folded.</summary>
    public ObservableCollection<ChapterRecap> Chapters { get; } = [];

    /// <summary>Section D.</summary>
    public ObservableCollection<TimelineRow> Timeline { get; } = [];

    /// <summary>Section E.</summary>
    public ObservableCollection<ContinuityFlag> Flags { get; } = [];

    /// <summary>Anything in the recap file that fitted none of the above, kept as it was written.</summary>
    public string Unsorted { get; set => SetProperty(ref field, value); } = "";

    public string LastSyncedChapter {
        get => Header.Get("Last synced chapter");
        set => Header.Set("Last synced chapter", value);
    }

    /// <summary>The chapters section C shows: those not yet folded into a digest.</summary>
    public IEnumerable<ChapterRecap> RecentChapters => Chapters.Where(static chapter => !chapter.IsFolded);

    public bool IsEmpty => (Header.Count == 0) && (StorySoFar.Length == 0) && (Digests.Count == 0) && (Chapters.Count == 0)
        && (Timeline.Count == 0) && (Flags.Count == 0) && (Unsorted.Length == 0);

    public ChapterRecap? Find(string chapterId) {
        return Chapters.FirstOrDefault(chapter => chapter.ChapterId.Equals(chapterId, StringComparison.OrdinalIgnoreCase));
    }
}