using WritingIDE.Core.Model;

namespace WritingIDE.Core.Import;

/// <summary>Something the reader could not use as it stands. The import goes on without it.</summary>
/// <param name="File">The file it is about, relative to the folder being imported.</param>
/// <param name="IsUnreadable">True when a file or a part of one could not be read at all; false for a note.</param>
public sealed record ForgeProblem(string File, string Message, bool IsUnreadable = false) {
    public override string ToString() {
        return File.Length > 0 ? $"{File}: {Message}" : Message;
    }
}

/// <summary>A chapter as Novel Forge keeps it: prose, outline and audit are three files with one ID.</summary>
public sealed class ForgeChapter(string id) {
    public string Id { get; } = id;

    public string Title { get; set; } = "";

    /// <summary>The prose with its scene markers, or null when the folder has no chapter file for this ID.</summary>
    public string? Text { get; set; }

    public ChapterOutline? Outline { get; set; }

    public ChapterAudit? Audit { get; set; }
}

/// <summary>
/// Everything read from a Novel Forge folder or file, before any of it touches a project. Entries, threads and arcs
/// carry the IDs the files gave them.
/// </summary>
public sealed class ForgeDocument {
    /// <summary>The folder or file that was read.</summary>
    public string SourcePath { get; init; } = "";

    /// <summary>False when nothing in the source looked like Novel Forge; the ordinary importer should be used.</summary>
    public bool IsNovelForge { get; set; }

    /// <summary>The book's title from the bible's first heading, or "".</summary>
    public string Title { get; set; } = "";

    public StoryBible? Bible { get; set; }

    public List<StoryEntity> Entities { get; } = [];

    public List<PlotArc> Arcs { get; } = [];

    public List<PlotThread> Threads { get; } = [];

    public List<RelationshipState> RelationshipMatrix { get; } = [];

    public List<WorldStateValue> WorldState { get; } = [];

    public StoryRecap? Recap { get; set; }

    public StyleGuide? StyleGuide { get; set; }

    /// <summary>Where the style guide was read from, when that is outside the imported folder.</summary>
    public string StyleGuidePath { get; set; } = "";

    public List<ForgeChapter> Chapters { get; } = [];

    /// <summary>The text of <c>novel-forge.md</c>, kept as it is.</summary>
    public string Settings { get; set; } = "";

    public List<UnsortedText> Unsorted { get; } = [];

    public List<ForgeProblem> Problems { get; } = [];

    /// <summary>The files that were read, relative to the source folder.</summary>
    public List<string> Files { get; } = [];

    public bool IsEmpty => (Bible is null) && (Entities.Count == 0) && (Arcs.Count == 0) && (Threads.Count == 0) && (Recap is null)
        && (StyleGuide is null) && (Chapters.Count == 0) && (Settings.Length == 0) && (Unsorted.Count == 0)
        && (RelationshipMatrix.Count == 0) && (WorldState.Count == 0);

    public StoryEntity? FindEntity(string forgeId) {
        return Entities.FirstOrDefault(entity => entity.ForgeId.Equals(forgeId, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The chapter with an ID, added in ID order when it is not there yet.</summary>
    public ForgeChapter Chapter(ChapterRef id) {
        string text = id.ToString();
        ForgeChapter? chapter = Chapters.FirstOrDefault(candidate => candidate.Id.Equals(text, StringComparison.OrdinalIgnoreCase));
        if (chapter is null) {
            chapter = new ForgeChapter(text);
            int index = Chapters.FindIndex(candidate => ChapterRef.TryParse(candidate.Id, out ChapterRef other) && (other.CompareTo(id) > 0));
            Chapters.Insert(index < 0 ? Chapters.Count : index, chapter);
        }
        return chapter;
    }

    public void AddUnsorted(string source, IEnumerable<string> lines) {
        string text = ForgeMarkdown.Join(lines);
        if (text.Length > 0) {
            Unsorted.Add(new UnsortedText(source, text));
        }
    }
}