using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace WritingIDE.Core.Model;

public enum ChapterStatus {
    Outline,
    Draft,
    Revised,
    Final
}

/// <summary>
/// How far a chapter is through the Novel Forge cycle. It sits beside <see cref="ChapterStatus"/>, which is the
/// writer's own editorial label, and is worked out from what exists rather than set by hand.
/// </summary>
public enum ForgeStage {
    /// <summary>Nothing yet: no outline and no prose.</summary>
    None,

    /// <summary>Has a beat sheet.</summary>
    Outlined,

    /// <summary>Has prose.</summary>
    Drafted,

    /// <summary>Its events are recorded in the recap and the dynamic state.</summary>
    Synced,

    /// <summary>Synced, and has an audit report.</summary>
    Audited
}

/// <summary>A manuscript document. The novel equivalent of a source file.</summary>
public sealed class Chapter : ObservableObject {
    public Chapter(string title) {
        Title = title;
        Comments.CollectionChanged += OnCommentsChanged;
    }

    public Guid Id { get; init; } = Guid.NewGuid();

    public string Title { get; set => SetProperty(ref field, value); }

    /// <summary>The book this chapter belongs to in a series; null in a single-novel project.</summary>
    public Guid? BookId { get; set => SetProperty(ref field, value); }

    /// <summary>Path of the text file relative to the project directory.</summary>
    public string FileName { get; set => SetProperty(ref field, value); } = "";

    public string Synopsis { get; set => SetProperty(ref field, value); } = "";

    public ChapterStatus Status { get; set => SetProperty(ref field, value); } = ChapterStatus.Draft;

    /// <summary>
    /// The chapter's Novel Forge ID, such as <c>ch-07</c> or <c>ch-00-prologue</c>. The project numbers chapters in
    /// manuscript order (see <see cref="NovelProject.RenumberChapters"/>); once a chapter is synced its ID is fixed,
    /// because the recap and the dynamic state refer to it.
    /// </summary>
    public string ForgeId { get; set => SetProperty(ref field, value); } = "";

    /// <summary>True once the chapter's events have been recorded in the recap and the dynamic state.</summary>
    public bool IsSynced { get; set => SetProperty(ref field, value); }

    /// <summary>The chapter's beat sheet; null until it is outlined.</summary>
    public ChapterOutline? Outline { get; set => SetChild(ref field, value); }

    /// <summary>The latest audit report on the chapter; null until it is audited.</summary>
    public ChapterAudit? Audit { get; set => SetChild(ref field, value); }

    /// <summary>Whose point of view the chapter is told from (a character name or "First person"); empty to detect it.</summary>
    public string PointOfView { get; set => SetProperty(ref field, value); } = "";

    /// <summary>When the chapter happens in story time, free text ("Day 3", "Spring 1204", "12 May 2024"). Drives the timeline.</summary>
    public string StoryDate { get; set => SetProperty(ref field, value); } = "";

    /// <summary>Comments, bookmarks and plot-thread markers anchored to ranges of the text.</summary>
    public ObservableCollection<ChapterComment> Comments { get; } = [];

    /// <summary>Revision mode: changes since the revision baseline are shown inline to accept or reject.</summary>
    public bool TrackRevisions { get; set => SetProperty(ref field, value); }

    /// <summary>The chapter text as last synchronised from the editor (or loaded from disk).</summary>
    public string Text { get; set => SetProperty(ref field, value); } = "";

    public override string ToString() {
        return Title;
    }

    private void OnCommentsChanged(object? sender, NotifyCollectionChangedEventArgs e) {
        if (e.NewItems is not null) {
            foreach (ChapterComment comment in e.NewItems) {
                comment.PropertyChanged += OnCommentPropertyChanged;
            }
        }
        if (e.OldItems is not null) {
            foreach (ChapterComment comment in e.OldItems) {
                comment.PropertyChanged -= OnCommentPropertyChanged;
            }
        }
        OnPropertyChanged(nameof(Comments));
    }

    private void OnCommentPropertyChanged(object? sender, PropertyChangedEventArgs e) {
        OnPropertyChanged(nameof(Comments));
    }
}

/// <summary>What an anchored marker in a chapter is.</summary>
public enum MarkerKind {
    /// <summary>A margin comment.</summary>
    Comment,

    /// <summary>A bookmark (Ctrl+K, Ctrl+K).</summary>
    Bookmark,

    /// <summary>A plot-thread marker: a setup, development or payoff of a <see cref="PlotThread"/>.</summary>
    PlotThread
}

/// <summary>The part a passage plays in a plot thread.</summary>
public enum ThreadRole {
    Setup,
    Development,
    Payoff
}

/// <summary>
/// An anchored marker on a range of a chapter: a comment (margin note), a bookmark or a plot-thread marker. The range
/// is tracked live by the editor; on disk it is stored as an offset plus the text it covers, so it can be found again
/// if the chapter was edited elsewhere.
/// </summary>
public sealed class ChapterComment : ObservableObject {
    public Guid Id { get; init; } = Guid.NewGuid();

    public MarkerKind Kind { get; init; } = MarkerKind.Comment;

    /// <summary>For <see cref="MarkerKind.PlotThread"/>: the thread this passage belongs to.</summary>
    public Guid? ThreadId { get; set => SetProperty(ref field, value); }

    public ThreadRole ThreadRole { get; set => SetProperty(ref field, value); }

    /// <summary>Start of the commented text. Updated without change notification (the editor owns the live position).</summary>
    public int Offset { get; set; }

    public int Length { get; set; }

    /// <summary>The commented text when the position was last recorded, used to re-anchor the comment.</summary>
    public string AnchorText { get; set; } = "";

    public string Text { get; set => SetProperty(ref field, value); } = "";

    public string Author { get; set; } = "";

    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;

    public bool IsResolved { get; set => SetProperty(ref field, value); }

    /// <summary>True when the commented text could not be found any more (it was deleted or rewritten).</summary>
    public bool IsOrphaned { get; set => SetProperty(ref field, value); }
}