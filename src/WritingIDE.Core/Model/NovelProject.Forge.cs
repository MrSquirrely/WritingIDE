using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Text.RegularExpressions;

namespace WritingIDE.Core.Model;

/// <summary>
/// The Novel Forge side of a project: the bible's story-level sections, arcs, dynamic state, recap and style guide, and
/// the permanent IDs of entries and chapters.
/// </summary>
public sealed partial class NovelProject {
    /// <summary>The bible's header, premise, setting overview, plot structure notes and changelog.</summary>
    public StoryBible Bible { get; } = new();

    /// <summary>Plot arcs beyond the beat sheet, which is the story's main arc.</summary>
    public ObservableCollection<PlotArc> Arcs { get; } = [];

    /// <summary>The bible's Relationship Matrix: where each pair of characters stands as of the last synced chapter.</summary>
    public ObservableCollection<RelationshipState> RelationshipMatrix { get; } = [];

    /// <summary>The bible's World State table.</summary>
    public ObservableCollection<WorldStateValue> WorldState { get; } = [];

    /// <summary>The story recap. Empty until the first chapter is synced.</summary>
    public StoryRecap Recap { get; } = new();

    /// <summary>The style guide the project writes to; null until one is created or imported.</summary>
    public StyleGuide? StyleGuide { get; set => SetChild(ref field, value); }

    /// <summary>Imported text that fitted nowhere, kept to be filed by hand.</summary>
    public ObservableCollection<UnsortedText> Unsorted { get; } = [];

    /// <summary>
    /// The text of an imported <c>novel-forge.md</c> settings file. WritingIDE reads it and writes it back as it was,
    /// and never edits it.
    /// </summary>
    public string ForgeSettings { get; set => SetAndMarkDirty(ref field, value); } = "";

    /// <summary>IDs of entries that were deleted or reclassified. An ID is never given to another entry.</summary>
    public List<string> RetiredForgeIds { get; } = [];

    /// <summary>The format version of the file the project was loaded from; the current version for a new project.</summary>
    public int LoadedFormatVersion { get; internal set; } = Persistence.ProjectSerializer.CurrentFormatVersion;

    /// <summary>
    /// The backup made by the last save, when that save replaced a file in an older format; null otherwise. The shell
    /// reports it and clears it.
    /// </summary>
    public string? MigrationBackupPath { get; set; }

    /// <summary>True while a project file is being read: chapters keep the IDs they were saved with.</summary>
    internal bool IsLoading { get; set; }

    public StoryEntity? FindEntityByForgeId(string forgeId) {
        return Entities.FirstOrDefault(entity => SameId(entity.ForgeId, forgeId));
    }

    public PlotThread? FindThreadByForgeId(string forgeId) {
        return PlotThreads.FirstOrDefault(thread => SameId(thread.ForgeId, forgeId));
    }

    /// <summary>
    /// The chapter with a Novel Forge ID, written any way Novel Forge accepts ("ch-07", "7", "chapter 7"). In a series,
    /// numbering starts again in every book, so name the book.
    /// </summary>
    public Chapter? FindChapter(string chapterId, Book? book = null) {
        string id = ChapterRef.TryParse(chapterId, out ChapterRef parsed) ? parsed.ToString() : chapterId.Trim();
        IEnumerable<Chapter> chapters = IsSeries && (book is not null) ? GetChapters(book) : Chapters;
        return chapters.FirstOrDefault(chapter => SameId(chapter.ForgeId, id))
            ?? (parsed.IsSpecial ? null : chapters.FirstOrDefault(chapter => ChapterRef.TryParse(chapter.ForgeId, out ChapterRef other) && (other.Number == parsed.Number) && !other.IsSpecial));
    }

    /// <summary>True when an ID belongs to an entry, a thread or an arc, or once did.</summary>
    public bool IsForgeIdTaken(string id) {
        return Entities.Any(entity => SameId(entity.ForgeId, id))
            || PlotThreads.Any(thread => SameId(thread.ForgeId, id))
            || Arcs.Any(arc => SameId(arc.ForgeId, id))
            || SameId(BeatSheet?.ForgeId ?? "", id)
            || RetiredForgeIds.Contains(id, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>A new ID from a name ("CHR-wren-ashby"), numbered ("-2") when the plain one is or was in use.</summary>
    public string CreateForgeId(string prefix, string name) {
        return ForgeId.Create(prefix, name, IsForgeIdTaken);
    }

    /// <summary>How far a chapter is through the cycle: outlined, drafted, synced, audited.</summary>
    public static ForgeStage GetStage(Chapter chapter) {
        if (chapter.IsSynced) {
            return chapter.Audit is null ? ForgeStage.Synced : ForgeStage.Audited;
        }
        if (!string.IsNullOrWhiteSpace(chapter.Text)) {
            return ForgeStage.Drafted;
        }
        return chapter.Outline is null ? ForgeStage.None : ForgeStage.Outlined;
    }

    /// <summary>
    /// Changes an element's kind, for a legacy Lore entry that is really a rule, a custom or a term. The element keeps
    /// everything it had. Its ID keeps its slug but takes the new kind's prefix, and the old ID is retired.
    /// </summary>
    /// <returns>The element under its new kind (a new object: the kind of an element is fixed).</returns>
    public StoryEntity ReclassifyEntity(StoryEntity entity, EntityKind kind) {
        int index = Entities.IndexOf(entity);
        if ((index < 0) || (entity.Kind == kind)) {
            return entity;
        }
        StoryEntity moved = new(kind, entity.Name) {
            Id = entity.Id,
            ForgeId = ForgeId.Prefix(kind) == ForgeId.Prefix(entity.Kind) ? entity.ForgeId : "",
            Aliases = entity.Aliases,
            Summary = entity.Summary,
            Notes = entity.Notes,
            MapX = entity.MapX,
            MapY = entity.MapY
        };
        foreach (EntityAttribute attribute in entity.Attributes) {
            moved.Attributes.Add(new EntityAttribute(attribute.Key, attribute.Value));
        }
        foreach (EntityRelationship relationship in entity.Relationships) {
            moved.Relationships.Add(new EntityRelationship(relationship.TargetId, relationship.Label));
        }
        foreach (StateValue state in entity.State) {
            moved.State.Add(new StateValue(state.Field, state.Value, state.AsOf));
        }
        Entities[index] = moved;
        return moved;
    }

    /// <summary>
    /// Gives every chapter its ID from its place in the manuscript (per book in a series): <c>ch-01</c>, <c>ch-02</c>...,
    /// with <c>ch-00-prologue</c>, <c>ch-NNa-interlude</c> and <c>ch-99-epilogue</c> for chapters titled that way. A
    /// synced chapter keeps its ID whatever happens around it, because the recap and the dynamic state name it; an
    /// unsynced chapter put in front of one takes a letter (<c>ch-03a</c>) instead of the synced chapter's number.
    /// </summary>
    /// <returns>A note for each synced chapter that is no longer in the order its ID says.</returns>
    public IReadOnlyList<string> RenumberChapters() {
        List<string> warnings = [];
        foreach (IGrouping<Guid?, Chapter> group in Chapters.GroupBy(chapter => FindBook(chapter.BookId)?.Id).ToList()) {
            Renumber(group.ToList(), warnings);
        }
        return warnings;
    }

    private void Renumber(List<Chapter> chapters, List<string> warnings) {
        HashSet<int> lockedNumbers = [];
        HashSet<string> used = new(StringComparer.OrdinalIgnoreCase);
        foreach (Chapter chapter in chapters) {
            if (chapter.IsSynced && ChapterRef.TryParse(chapter.ForgeId, out ChapterRef locked)) {
                lockedNumbers.Add(locked.Number);
                used.Add(locked.ToString());
            }
        }
        int previous = 0;
        foreach (Chapter chapter in chapters) {
            bool hasId = ChapterRef.TryParse(chapter.ForgeId, out ChapterRef current);
            if (chapter.IsSynced && hasId) {
                if (current.Number < previous) {
                    warnings.Add($"'{chapter.Title}' is synced as {current} but now comes after chapter {previous}. Its ID was kept; sync again if the story order really changed.");
                }
                previous = Math.Max(previous, current.Number);
                continue;
            }
            // A labelled ID (an imported "ch-07a-interlude") stays while it still fits where the chapter is.
            ChapterRef next = hasId && (current.Label.Length > 0) && (current.Number >= previous) && !used.Contains(current.ToString())
                ? current
                : Propose(chapter.Title, previous, lockedNumbers);
            while (used.Contains(next.ToString())) {
                next = next.Suffix.Length == 0 ? next with { Suffix = "a" }
                    : next.Suffix[^1] < 'z' ? next with { Suffix = ((char)(next.Suffix[^1] + 1)).ToString() }
                    : new ChapterRef(next.Number + 1, "", next.Label);
            }
            used.Add(next.ToString());
            if (!string.Equals(chapter.ForgeId, next.ToString(), StringComparison.Ordinal)) {
                chapter.ForgeId = next.ToString();
            }
            previous = Math.Max(previous, next.Number);
        }
    }

    private static ChapterRef Propose(string title, int previous, HashSet<int> lockedNumbers) {
        string special = SpecialChapter().Match(title).Value.ToLowerInvariant();
        if ((special == "prologue") && (previous == 0)) {
            return new ChapterRef(0, "", special);
        }
        if (special == "epilogue") {
            return new ChapterRef(Math.Max(99, previous + 1), "", special);
        }
        if (special == "interlude") {
            return new ChapterRef(previous, "a", special);
        }
        // The next number belongs to a synced chapter further on: this one was put in front of it.
        return lockedNumbers.Contains(previous + 1) ? new ChapterRef(previous, "a") : new ChapterRef(previous + 1);
    }

    private void InitializeForge() {
        Arcs.CollectionChanged += OnCollectionChanged;
        RelationshipMatrix.CollectionChanged += OnCollectionChanged;
        WorldState.CollectionChanged += OnCollectionChanged;
        Unsorted.CollectionChanged += OnCollectionChanged;
        Bible.PropertyChanged += (_, _) => MarkDirty();
        Recap.PropertyChanged += (_, _) => MarkDirty();
        PropertyChanged += (_, e) => {
            if (e.PropertyName == nameof(StyleGuide)) {
                MarkDirty();
            }
        };
    }

    /// <summary>Gives new entries, threads and arcs their IDs, retires the IDs of removed ones and renumbers chapters.</summary>
    private void OnForgeCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) {
        if (ReferenceEquals(sender, Chapters)) {
            if (!IsLoading) {
                RenumberChapters();
            }
            return;
        }
        foreach (object item in e.NewItems ?? Array.Empty<object>()) {
            switch (item) {
                case StoryEntity entity when entity.ForgeId.Length == 0:
                    entity.ForgeId = CreateForgeId(entity.KindInfo.IdPrefix, entity.Name);
                    break;
                case PlotThread thread when thread.ForgeId.Length == 0:
                    thread.ForgeId = CreateForgeId(ForgeId.Thread, thread.Name);
                    break;
                case PlotArc arc when arc.ForgeId.Length == 0:
                    arc.ForgeId = CreateForgeId(ForgeId.Arc, arc.Name);
                    break;
                case StoryEntity or PlotThread or PlotArc:
                    // It came with an ID (loaded, imported or put back): that ID is in use again.
                    RetiredForgeIds.RemoveAll(id => SameId(id, IdOf(item)));
                    break;
            }
        }
        foreach (object item in e.OldItems ?? Array.Empty<object>()) {
            string id = IdOf(item);
            if ((id.Length > 0) && !RetiredForgeIds.Contains(id, StringComparer.OrdinalIgnoreCase) && !IsForgeIdTaken(id)) {
                RetiredForgeIds.Add(id);
            }
        }
    }

    private static string IdOf(object item) {
        return item switch {
            StoryEntity entity => entity.ForgeId,
            PlotThread thread => thread.ForgeId,
            PlotArc arc => arc.ForgeId,
            _ => ""
        };
    }

    private static bool SameId(string left, string right) {
        return (left.Length > 0) && left.Equals(right, StringComparison.OrdinalIgnoreCase);
    }

    [GeneratedRegex(@"\b(?:prologue|epilogue|interlude)\b", RegexOptions.IgnoreCase)]
    private static partial Regex SpecialChapter();
}