using System.Globalization;
using System.Text;

using WritingIDE.Core.Analysis;
using WritingIDE.Core.Import;
using WritingIDE.Core.Model;

namespace WritingIDE.Core.Export;

/// <summary>Whether the bible, the recap or the style guide is written as one file or as a folder of files.</summary>
public enum ForgeStoreForm {
    SingleFile,
    Folder
}

public sealed record ForgeExportOptions {
    public ForgeStoreForm Bible { get; init; } = ForgeStoreForm.SingleFile;

    public ForgeStoreForm Recap { get; init; } = ForgeStoreForm.SingleFile;

    public ForgeStoreForm StyleGuide { get; init; } = ForgeStoreForm.SingleFile;

    /// <summary>In a series: the book whose chapters, outlines and audits are written. The bible is always written whole.</summary>
    public Book? Book { get; init; }

    /// <summary>The current text of a chapter, which may be newer in an open editor than in the model.</summary>
    public Func<Chapter, string>? GetChapterText { get; init; }

    /// <summary>
    /// Wrap the scenes of a chapter that has no scene markers in <c>&lt;!-- scene:ch-NN.sN --&gt;</c> lines, which Novel
    /// Forge needs to find a scene. Only the exported file gets them; the chapter in the project is not changed.
    /// </summary>
    public bool AddSceneMarkers { get; init; } = true;

    /// <summary>Write a style guide that is linked to a shared guide outside the project into this folder as well.</summary>
    public bool WriteSharedStyleGuide { get; init; }
}

public enum ForgeFileState {
    New,
    Changed,
    Unchanged
}

/// <summary>One file of the export: where it goes, what it holds and what is there now.</summary>
public sealed record ForgeExportFile(string Path, string Content) {
    public ForgeFileState State { get; init; }

    public string StateName => State switch {
        ForgeFileState.Changed => "Replaces (old one archived)",
        ForgeFileState.Unchanged => "Unchanged",
        _ => "New"
    };
}

/// <summary>What an export will write into a folder, worked out before anything is written.</summary>
public sealed class ForgeExportPlan {
    public required string Folder { get; init; }

    public List<ForgeExportFile> Files { get; } = [];

    /// <summary>
    /// Files and folders of the other form (a <c>story-bible.md</c> beside a new <c>bible/</c>, or the reverse). Novel
    /// Forge would read the wrong one, so they are moved into the archive.
    /// </summary>
    public List<string> Stale { get; } = [];

    public List<string> Warnings { get; } = [];
}

public sealed record ForgeExportResult(int Written, int Unchanged, int Archived) {
    /// <summary>The folder under <c>.novel-forge/archive/</c> that holds what was replaced, or null when nothing was.</summary>
    public string? ArchiveFolder { get; init; }

    public override string ToString() {
        string text = $"{Written} written, {Unchanged} unchanged";
        return Archived > 0 ? $"{text}, {Archived} archived first" : text;
    }
}

/// <summary>
/// Writes a project as a Novel Forge folder: the story bible, the style guide, the story recap, and an outline, a
/// chapter and an audit file per chapter. The Index is rebuilt from the entries. A file that is already there and
/// would change is copied into <c>.novel-forge/archive/</c> first; <c>novel-forge.md</c> is never changed.
/// </summary>
public static class ForgeExporter {
    public const string ArchiveFolder = ".novel-forge/archive";

    private const string Dash = "\u2014";

    // =====================================================================
    // Plan and write
    // =====================================================================

    /// <summary>Works out every file of the export and compares it with what the folder holds. Writes nothing.</summary>
    public static ForgeExportPlan Plan(NovelProject project, string folder, ForgeExportOptions? options = null) {
        options ??= new ForgeExportOptions();
        string root = Path.GetFullPath(folder);
        ForgeExportPlan plan = new() { Folder = root };
        string settingsPath = Path.Combine(root, ForgeReader.SettingsFile);
        // The folder's own settings file says where things go; it is read and never edited.
        string settingsText = File.Exists(settingsPath) ? File.ReadAllText(settingsPath) : project.ForgeSettings;
        foreach (ForgeExportFile file in Build(project, options, settingsText, plan.Warnings)) {
            string path = Path.Combine(root, file.Path);
            ForgeFileState state = !File.Exists(path) ? ForgeFileState.New
                : Normalize(File.ReadAllText(path)) == Normalize(file.Content) ? ForgeFileState.Unchanged
                : ForgeFileState.Changed;
            plan.Files.Add(file with { State = state });
        }
        if (!File.Exists(settingsPath) && (project.ForgeSettings.Trim().Length > 0)) {
            plan.Files.Add(new ForgeExportFile(ForgeReader.SettingsFile, project.ForgeSettings) { State = ForgeFileState.New });
        }
        AddStale(plan, root, ForgeReader.BibleFile, ForgeReader.BibleFolder);
        AddStale(plan, root, ForgeReader.RecapFile, ForgeReader.RecapFolder);
        AddStale(plan, root, ForgeReader.StyleFile, ForgeReader.StyleFolder);
        return plan;
    }

    /// <summary>The other form of a store that is being written: Novel Forge reads the folder when both are there.</summary>
    private static void AddStale(ForgeExportPlan plan, string root, string file, string folder) {
        bool writesFile = plan.Files.Any(written => written.Path == file);
        bool writesFolder = plan.Files.Any(written => written.Path.StartsWith(folder + "/", StringComparison.Ordinal));
        if (writesFolder && File.Exists(Path.Combine(root, file))) {
            plan.Stale.Add(file);
        }
        string directory = Path.Combine(root, folder);
        if (writesFile && Directory.Exists(directory) && Directory.EnumerateFiles(directory, "*.md").Any()) {
            plan.Stale.Add(folder + "/");
        }
        if (writesFolder && Directory.Exists(directory)) {
            foreach (string extra in Directory.EnumerateFiles(directory, "*.md").Select(Path.GetFileName).OfType<string>()
                .Where(name => !plan.Files.Any(written => written.Path.Equals($"{folder}/{name}", StringComparison.OrdinalIgnoreCase)))) {
                plan.Warnings.Add($"{folder}/{extra} is in the folder but is not part of this export. It was left as it is, and Novel Forge will still read it.");
            }
        }
    }

    /// <summary>
    /// Writes the plan. A file that would change is copied into the archive before it is replaced, and the other form
    /// of a store is moved there. If the archive cannot be written, the file it protects is not touched.
    /// </summary>
    public static ForgeExportResult Write(ForgeExportPlan plan) {
        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        string archive = Path.Combine(plan.Folder, ArchiveFolder.Replace('/', Path.DirectorySeparatorChar), stamp);
        int counter = 2;
        while (Directory.Exists(archive)) {
            archive = Path.Combine(plan.Folder, ArchiveFolder.Replace('/', Path.DirectorySeparatorChar), $"{stamp}-{counter++}");
        }
        int archived = 0;
        int written = 0;
        Directory.CreateDirectory(plan.Folder);
        foreach (string stale in plan.Stale) {
            string source = Path.Combine(plan.Folder, stale.TrimEnd('/'));
            string target = Path.Combine(archive, stale.TrimEnd('/'));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (stale.EndsWith('/')) {
                Directory.Move(source, target);
            }
            else {
                File.Move(source, target);
            }
            archived++;
        }
        foreach (ForgeExportFile file in plan.Files.Where(static file => file.State != ForgeFileState.Unchanged)) {
            string path = Path.Combine(plan.Folder, file.Path);
            if (File.Exists(path)) {
                if (file.Path == ForgeReader.SettingsFile) {
                    // It appeared since the plan was made: it is the author's, and stays.
                    continue;
                }
                string copy = Path.Combine(archive, file.Path);
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                File.Copy(path, copy, overwrite: false);
                archived++;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, file.Content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            written++;
        }
        return new ForgeExportResult(written, plan.Files.Count(static file => file.State == ForgeFileState.Unchanged), archived) {
            ArchiveFolder = archived > 0 ? archive : null
        };
    }

    /// <summary>Every file of the export, as a path inside the folder (with forward slashes) and its text.</summary>
    public static IReadOnlyList<ForgeExportFile> Build(NovelProject project, ForgeExportOptions? options = null) {
        return Build(project, options ?? new ForgeExportOptions(), project.ForgeSettings, []);
    }

    private static List<ForgeExportFile> Build(NovelProject project, ForgeExportOptions options, string settingsText, List<string> warnings) {
        Dictionary<string, string> settings = ForgeReader.ParseSettings(settingsText);
        List<ForgeExportFile> files = [];
        string chaptersDir = SafeRelative(settings.GetValueOrDefault("chapters_dir"), ForgeReader.ChaptersFolder);
        string title = project.IsSeries && (options.Book is not null) ? options.Book.Title : project.Name;

        // Chapters first: the bible needs to know which unsorted texts became files of their own.
        List<ForgeExportFile> chapterFiles = [];
        List<Chapter> chapters = project.IsSeries && (options.Book is not null) ? project.GetChapters(options.Book).ToList() : project.Chapters.ToList();
        foreach (Chapter chapter in chapters) {
            if (!ChapterRef.TryParse(chapter.ForgeId, out ChapterRef id)) {
                warnings.Add($"\"{chapter.Title}\" has no chapter ID and was left out.");
                continue;
            }
            if (chapter.Outline is ChapterOutline outline) {
                chapterFiles.Add(new ForgeExportFile($"{ForgeReader.OutlinesFolder}/{id}.md", Outline(id, chapter.Title, outline)));
            }
            string text = Normalize(options.GetChapterText?.Invoke(chapter) ?? chapter.Text).Trim('\n', ' ', '\t');
            if (text.Length > 0) {
                if (options.AddSceneMarkers && !ForgeReader.SceneMarker().IsMatch(text)) {
                    text = AddSceneMarkers(id, text);
                }
                chapterFiles.Add(new ForgeExportFile($"{chaptersDir}/{id}.md", $"# {id} {Dash} {chapter.Title}\n\n{text}\n"));
            }
            if (chapter.Audit is ChapterAudit audit) {
                chapterFiles.Add(new ForgeExportFile($"{ForgeReader.AuditsFolder}/{id}.md", Audit(id, chapter.Title, audit)));
            }
        }
        // A file the importer could not place (a stray file in chapters/) goes back where it was.
        List<UnsortedText> loose = [];
        foreach (UnsortedText unsorted in project.Unsorted) {
            bool isFile = !unsorted.Source.Contains(ForgeReader.SourceSeparator, StringComparison.Ordinal)
                && unsorted.Source.EndsWith(".md", StringComparison.OrdinalIgnoreCase)
                && new[] { ForgeReader.OutlinesFolder, chaptersDir, ForgeReader.AuditsFolder }.Any(folder => unsorted.Source.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase))
                && !unsorted.Source.Contains("..", StringComparison.Ordinal)
                && !chapterFiles.Any(file => file.Path.Equals(unsorted.Source, StringComparison.OrdinalIgnoreCase));
            if (isFile) {
                chapterFiles.Add(new ForgeExportFile(unsorted.Source, unsorted.Text + "\n"));
            }
            else {
                loose.Add(unsorted);
            }
        }

        files.AddRange(Bible(project, title, options.Bible, loose));
        if (project.StyleGuide is StyleGuide guide) {
            string configured = settings.GetValueOrDefault("style_guide_path") ?? "";
            if ((guide.IsShared || configured.Contains("..", StringComparison.Ordinal) || Path.IsPathRooted(configured)) && !options.WriteSharedStyleGuide) {
                warnings.Add(guide.IsShared
                    ? $"The style guide is shared and lives at {guide.ExternalPath}. It was not written into this folder."
                    : $"novel-forge.md keeps the style guide outside this folder ({configured}). It was not written.");
            }
            else {
                files.AddRange(Style(guide, options.StyleGuide));
            }
        }
        if (!project.Recap.IsEmpty) {
            string configured = settings.GetValueOrDefault("recap_path") ?? "";
            // A recap_path that names a file inside the folder is honoured for the single-file form.
            string file = (options.Recap == ForgeStoreForm.SingleFile) && configured.EndsWith(".md", StringComparison.OrdinalIgnoreCase)
                ? SafeRelative(configured, ForgeReader.RecapFile)
                : ForgeReader.RecapFile;
            files.AddRange(Recap(project.Recap, title, options.Recap, file));
        }
        files.AddRange(chapterFiles);
        return files;
    }

    // =====================================================================
    // Story bible
    // =====================================================================

    private static IEnumerable<ForgeExportFile> Bible(NovelProject project, string title, ForgeStoreForm form, List<UnsortedText> loose) {
        StoryBible bible = project.Bible;
        StringBuilder header = new();
        header.Append($"# Story Bible {Dash} {title}\n\n");
        foreach (EntityAttribute field in bible.Header) {
            bool isState = ForgeFields.Matches(field.Key, "State as of") && ChapterRef.TryParse(field.Value, out _);
            Field(header, field.Key, isState ? $"`{field.Value}`" : field.Value);
        }

        StringBuilder index = new("| ID | Name | Type | One-line hook |\n|---|---|---|---|\n");
        foreach (StoryEntity entity in InBibleOrder(project)) {
            index.Append(Row(entity.ForgeId, entity.Name, TypeName(entity.Kind), entity.Summary));
        }

        string premise = Fields(bible.Premise);
        string rules = Entries(project, EntityKind.Rule);
        string setting = Fields(bible.Setting);
        string places = Entries(project, EntityKind.Place);
        string characters = Entries(project, EntityKind.Character);
        string factions = Entries(project, EntityKind.Faction);
        string lore = Entries(project, EntityKind.Event, EntityKind.Culture, EntityKind.Item, EntityKind.Term, EntityKind.Lore);

        StringBuilder plot = new(Fields(bible.PlotStructure));
        foreach ((string id, string name, IEnumerable<Beat> beats) in Arcs(project)) {
            Gap(plot);
            plot.Append($"### {id} {Dash} {name}\n\n| Beat | Target ch | Summary | Status |\n|---|---|---|---|\n");
            foreach (Beat beat in beats) {
                string target = beat.TargetChapter.Length > 0 ? beat.TargetChapter : project.Chapters.FirstOrDefault(chapter => chapter.Id == beat.ChapterId)?.ForgeId ?? "";
                plot.Append(Row(beat.Name, target, beat.Notes.Length > 0 ? beat.Notes : beat.Description, beat.Status));
            }
        }

        StringBuilder state = new();
        foreach (StoryEntity entity in InBibleOrder(project).Where(static entity => entity.State.Count > 0)) {
            Gap(state);
            state.Append($"### STATE: {entity.ForgeId}\n\n| Field | Value | As of |\n|---|---|---|\n");
            foreach (StateValue value in entity.State) {
                state.Append(Row(value.Field, value.Value, value.AsOf));
            }
        }
        Gap(state);
        state.Append("### Relationship Matrix\n\n| Pair | Status | Trend | Last shift | As of |\n|---|---|---|---|---|\n");
        foreach (RelationshipState pair in project.RelationshipMatrix) {
            state.Append(Row(pair.Pair, pair.Status, pair.Trend, pair.LastShift, pair.AsOf));
        }
        state.Append("\n### World State\n\n| Element | State | As of |\n|---|---|---|\n");
        foreach (WorldStateValue element in project.WorldState) {
            state.Append(Row(element.Element, element.State, element.AsOf));
        }

        StringBuilder threads = new("| ID | Setup | Planted | Planned payoff | Status |\n|---|---|---|---|---|\n");
        foreach (PlotThread thread in project.PlotThreads) {
            threads.Append(Row(thread.ForgeId, thread.Description.Length > 0 ? thread.Description : thread.Name, thread.Planted, thread.PlannedPayoff, thread.ForgeStatus));
        }

        StringBuilder changelog = new();
        foreach (ChangelogEntry entry in bible.Changelog) {
            changelog.Append($"- {entry.Date} \u00B7 {entry.Command} \u00B7 {entry.Change}\n");
        }

        // What has no Novel Forge section: the project's own bible notes, and text an import could not place.
        StringBuilder extra = new();
        if (project.Notes.Trim().Length > 0) {
            extra.Append($"## Project Notes\n\n{Normalize(project.Notes).Trim()}\n");
        }
        foreach (UnsortedText unsorted in loose.Where(unsorted => Normalize(unsorted.Text).Trim() != Normalize(project.Notes).Trim())) {
            int separator = unsorted.Source.IndexOf(ForgeReader.SourceSeparator, StringComparison.Ordinal);
            string heading = separator >= 0 ? unsorted.Source[(separator + ForgeReader.SourceSeparator.Length)..] : $"Unsorted: {unsorted.Source}";
            Gap(extra);
            extra.Append($"## {heading}\n\n{Normalize(unsorted.Text).Trim()}\n");
        }

        if (form == ForgeStoreForm.SingleFile) {
            StringBuilder text = new(header.ToString());
            Section(text, "## 0. Index", index.ToString());
            Section(text, "## 1. Premise", premise);
            Section(text, "## 2. World Rules", rules);
            Section(text, "## 3. Setting", Join(setting, places));
            Section(text, "## 4. Characters", characters);
            Section(text, "## 5. Factions & Institutions", factions);
            Section(text, "## 6. Lore, History, Culture, Items & Terms", lore);
            Section(text, "## 7. Plot Structure", plot.ToString());
            Section(text, "## 8. Dynamic State", state.ToString());
            Section(text, "## 9. Open Threads", threads.ToString());
            Section(text, "## 10. Changelog", changelog.ToString());
            Append(text, extra.ToString());
            yield return new ForgeExportFile(ForgeReader.BibleFile, text.ToString());
            yield break;
        }
        StringBuilder front = new(header.ToString());
        Section(front, "## 0. Index", index.ToString());
        Section(front, "## 1. Premise", premise);
        Section(front, "## 10. Changelog", changelog.ToString());
        Append(front, extra.ToString());
        StringBuilder world = new("# World\n");
        Section(world, "## 2. World Rules", rules);
        Section(world, "## 3. Setting", setting);
        yield return new ForgeExportFile($"{ForgeReader.BibleFolder}/index.md", front.ToString());
        yield return new ForgeExportFile($"{ForgeReader.BibleFolder}/world.md", world.ToString());
        yield return Part("characters.md", "# Characters", characters);
        yield return Part("factions.md", "# Factions & Institutions", factions);
        yield return Part("places.md", "# Places", places);
        yield return Part("lore.md", "# Lore, History, Culture, Items & Terms", lore);
        yield return Part("plot.md", "# Plot Structure", plot.ToString());
        yield return Part("state.md", "# Dynamic State", state.ToString());
        yield return Part("threads.md", "# Open Threads", threads.ToString());
    }

    private static ForgeExportFile Part(string file, string heading, string body) {
        StringBuilder text = new();
        Section(text, heading, body);
        return new ForgeExportFile($"{ForgeReader.BibleFolder}/{file}", text.ToString());
    }

    /// <summary>The entries in the order the bible's sections list them, which is also the order of the Index.</summary>
    private static IEnumerable<StoryEntity> InBibleOrder(NovelProject project) {
        return project.GetEntities(EntityKind.Rule)
            .Concat(project.GetEntities(EntityKind.Place))
            .Concat(project.GetEntities(EntityKind.Character))
            .Concat(project.GetEntities(EntityKind.Faction))
            .Concat(project.Entities.Where(static entity => entity.Kind is EntityKind.Event or EntityKind.Culture or EntityKind.Item or EntityKind.Term or EntityKind.Lore));
    }

    private static string Entries(NovelProject project, params EntityKind[] kinds) {
        StringBuilder text = new();
        foreach (StoryEntity entity in project.Entities.Where(entity => kinds.Contains(entity.Kind))) {
            Gap(text);
            text.Append($"### {entity.ForgeId} {Dash} {entity.Name}\n\n");
            // A relationship made in the app, which no field mentions, is written where Novel Forge keeps relationships.
            List<string> added = entity.Relationships
                .Select(relationship => (Target: project.FindEntity(relationship.TargetId), relationship.Label))
                .Where(link => (link.Target is not null) && !entity.Attributes.Any(attribute => attribute.Value.Contains(link.Target.ForgeId, StringComparison.OrdinalIgnoreCase)))
                .Select(link => link.Label.Trim().Length > 0 ? $"{link.Target!.ForgeId} {Dash} {link.Label.Trim()}" : link.Target!.ForgeId)
                .ToList();
            string relationField = entity.Kind == EntityKind.Character ? "Key relationships" : "Related to";
            bool placed = added.Count == 0;
            foreach (EntityAttribute attribute in entity.Attributes.Where(static attribute => attribute.Key.Trim().Length > 0)) {
                if (!placed && ForgeFields.Matches(attribute.Key, relationField)) {
                    Field(text, attribute.Key, string.Join("; ", new[] { ForgeTags.IsPlaceholder(attribute.Value) ? "" : attribute.Value }.Concat(added).Where(static part => part.Length > 0)));
                    placed = true;
                }
                else {
                    Field(text, attribute.Key, attribute.Value);
                }
            }
            if (!placed) {
                Field(text, relationField, string.Join("; ", added));
            }
            if (entity.Aliases.Trim().Length > 0) {
                Field(text, "Aliases", entity.Aliases);
            }
            if (entity.Notes.Trim().Length > 0) {
                text.Append($"\n{Normalize(entity.Notes).Trim()}\n");
            }
        }
        return text.ToString();
    }

    private static IEnumerable<(string Id, string Name, IEnumerable<Beat> Beats)> Arcs(NovelProject project) {
        if (project.BeatSheet is BeatSheet sheet) {
            yield return (sheet.ForgeId, sheet.Template, sheet.Beats);
        }
        foreach (PlotArc arc in project.Arcs) {
            yield return (arc.ForgeId, arc.Name, arc.Beats);
        }
    }

    private static string TypeName(EntityKind kind) {
        // A legacy Lore entry has a TRM ID: Novel Forge knows it as a term.
        return kind == EntityKind.Lore ? EntityKindInfo.Get(EntityKind.Term).DisplayName : EntityKindInfo.Get(kind).DisplayName;
    }

    // =====================================================================
    // Story recap
    // =====================================================================

    private static IEnumerable<ForgeExportFile> Recap(StoryRecap recap, string title, ForgeStoreForm form, string singleFile) {
        StringBuilder header = new();
        header.Append($"# Story Recap {Dash} {title}\n\n");
        header.Append(Fields(recap.Header));
        // Text the importer could not place sits under the header, where it reads back as unsorted again.
        Append(header, Normalize(recap.Unsorted).Trim());

        StringBuilder digests = new();
        foreach (ArcDigest digest in recap.Digests) {
            Gap(digests);
            digests.Append($"### {digest.Title}\n\n");
            Field(digests, "Events", digest.Events);
            Field(digests, "Turns", digest.Turns);
            Field(digests, "Still load-bearing", digest.StillLoadBearing);
        }
        StringBuilder timeline = new("| Ch | Story date / time | Elapsed since prev | Location(s) | POV |\n|---|---|---|---|---|\n");
        foreach (TimelineRow row in recap.Timeline) {
            timeline.Append(Row(row.Chapter, row.StoryDate, row.Elapsed, row.Locations, row.PointOfView));
        }
        StringBuilder flags = new();
        foreach (ContinuityFlag flag in recap.Flags) {
            flags.Append(flag.Chapter.Length > 0 ? $"- {flag.Chapter} \u00B7 {flag.Text}\n" : $"- {flag.Text}\n");
        }

        if (form == ForgeStoreForm.SingleFile) {
            StringBuilder chapters = new();
            // One file has no place for a folded chapter of its own, so it stays in section C with its "Folded into" line.
            foreach (ChapterRecap chapter in recap.Chapters) {
                Gap(chapters);
                chapters.Append(RecapChapter("###", chapter));
            }
            StringBuilder text = new(header.ToString());
            Section(text, "## A. Story So Far", Normalize(recap.StorySoFar).Trim());
            Section(text, "## B. Arc Digests", digests.ToString());
            Section(text, "## C. Recent Chapters", chapters.ToString());
            Section(text, "## D. Timeline", timeline.ToString());
            Section(text, "## E. Continuity Flags", flags.ToString());
            yield return new ForgeExportFile(singleFile, text.ToString());
            yield break;
        }
        StringBuilder front = new(header.ToString());
        Section(front, "## A. Story So Far", Normalize(recap.StorySoFar).Trim());
        yield return new ForgeExportFile($"{ForgeReader.RecapFolder}/index.md", front.ToString());
        yield return RecapPart("digests.md", "# Arc Digests", digests.ToString());
        foreach (ChapterRecap chapter in recap.Chapters) {
            yield return new ForgeExportFile($"{ForgeReader.RecapFolder}/{chapter.ChapterId}.md", RecapChapter("#", chapter));
        }
        yield return RecapPart("timeline.md", "# Timeline", timeline.ToString());
        yield return RecapPart("flags.md", "# Continuity Flags", flags.ToString());
    }

    private static ForgeExportFile RecapPart(string file, string heading, string body) {
        StringBuilder text = new();
        Section(text, heading, body);
        return new ForgeExportFile($"{ForgeReader.RecapFolder}/{file}", text.ToString());
    }

    private static string RecapChapter(string marks, ChapterRecap chapter) {
        StringBuilder text = new();
        text.Append(chapter.Title.Length > 0 ? $"{marks} {chapter.ChapterId} {Dash} {chapter.Title}\n\n" : $"{marks} {chapter.ChapterId}\n\n");
        if (chapter.IsFolded) {
            Field(text, "Folded into", chapter.FoldedInto);
        }
        text.Append(Fields(chapter.Fields));
        return text.ToString();
    }

    // =====================================================================
    // Style guide
    // =====================================================================

    private static IEnumerable<ForgeExportFile> Style(StyleGuide guide, ForgeStoreForm form) {
        StringBuilder header = new();
        header.Append(guide.Name.Length > 0 ? $"# Style Guide {Dash} {guide.Name}\n\n" : "# Style Guide\n\n");
        header.Append(Fields(guide.Header));
        Append(header, Normalize(guide.Unsorted).Trim());

        if (form == ForgeStoreForm.SingleFile) {
            StringBuilder text = new(header.ToString());
            foreach (StyleSection section in guide.Sections) {
                Section(text, $"## {section.Number}. {section.Title}", StyleBody(section));
            }
            yield return new ForgeExportFile(ForgeReader.StyleFile, text.ToString());
            yield break;
        }
        // index.md holds the header, the list of files (core rules, then reference material) and the Do / Don't sheet.
        List<(StyleSection Section, string File)> parts = guide.Sections
            .Where(static section => section.Number != 10)
            .Select(static section => (section, section.Info?.FileName ?? $"{section.Number:D2}-{ForgeId.Slug(section.Title)}.md"))
            .ToList();
        StringBuilder front = new(header.ToString());
        string core = string.Join("", parts.Where(static part => part.Section.Info?.HasRules != false).Select(static part => $"- [{part.File}]({part.File}) {Dash} {part.Section.Title}\n"));
        string reference = string.Join("", parts.Where(static part => part.Section.Info?.HasRules == false).Select(static part => $"- [{part.File}]({part.File}) {Dash} {part.Section.Title}\n"));
        if (core.Length > 0) {
            Section(front, "## Core", core);
        }
        if (reference.Length > 0) {
            Section(front, "## Reference", reference);
        }
        foreach (StyleSection sheet in guide.Sections.Where(static section => section.Number == 10)) {
            Section(front, $"## {sheet.Number}. {sheet.Title}", StyleBody(sheet));
        }
        yield return new ForgeExportFile($"{ForgeReader.StyleFolder}/index.md", front.ToString());
        foreach ((StyleSection section, string file) in parts) {
            StringBuilder text = new();
            Section(text, $"# {section.Title}", StyleBody(section));
            yield return new ForgeExportFile($"{ForgeReader.StyleFolder}/{file}", text.ToString());
        }
    }

    private static string StyleBody(StyleSection section) {
        StringBuilder text = new();
        foreach (StyleRule rule in section.Rules) {
            string[] lines = Normalize(rule.Text).Split('\n');
            text.Append($"- **{rule.Id}** {lines[0]}\n");
            foreach (string line in lines.Skip(1)) {
                text.Append($"  {line}\n");
            }
        }
        Append(text, Normalize(section.Body).Trim());
        return text.ToString();
    }

    // =====================================================================
    // Outline, chapter, audit
    // =====================================================================

    /// <summary>A chapter's outline as the Markdown file Novel Forge keeps, or "" when it has none.</summary>
    public static string OutlineText(Chapter chapter) {
        return (chapter.Outline is ChapterOutline outline) && ChapterRef.TryParse(chapter.ForgeId, out ChapterRef id) ? Outline(id, chapter.Title, outline) : "";
    }

    /// <summary>A chapter's audit report as the Markdown file Novel Forge keeps, or "" when it has none.</summary>
    public static string AuditText(Chapter chapter) {
        return (chapter.Audit is ChapterAudit audit) && ChapterRef.TryParse(chapter.ForgeId, out ChapterRef id) ? Audit(id, chapter.Title, audit) : "";
    }

    private static string Outline(ChapterRef id, string title, ChapterOutline outline) {
        StringBuilder text = new();
        text.Append($"# {id} {Dash} {title} \u00B7 Beat Sheet\n\n");
        Field(text, "Status", ChapterOutline.FormatStatus(outline.Status));
        text.Append(Fields(outline.Header));
        Append(text, Normalize(outline.Unsorted).Trim());
        foreach (OutlineScene scene in outline.Scenes) {
            text.Append(scene.Title.Length > 0 ? $"\n## Scene {scene.Number} {Dash} {scene.Title}\n\n" : $"\n## Scene {scene.Number}\n\n");
            // Beats sit after the conflict and before how the scene turns out, where Novel Forge writes them.
            string[] after = ["Turning point", "Outcome", "Exit state", "Continuity anchors", "Must include", "Target words"];
            bool beatsWritten = scene.Beats.Count == 0;
            foreach (EntityAttribute field in scene.Fields) {
                if (!beatsWritten && after.Any(label => ForgeFields.Matches(field.Key, label))) {
                    Beats(text, scene);
                    beatsWritten = true;
                }
                Field(text, field.Key, field.Value);
            }
            if (!beatsWritten) {
                Beats(text, scene);
            }
        }
        text.Append("\n## Chapter Turn\n\n");
        Field(text, "Ends on", outline.EndsOn);
        Field(text, "Open question for reader", outline.OpenQuestion);
        text.Append("\n## Notes for Drafting\n");
        Append(text, Normalize(outline.DraftingNotes).Trim());
        return text.ToString();
    }

    private static void Beats(StringBuilder text, OutlineScene scene) {
        text.Append("- **Beats:**\n");
        for (int index = 0; index < scene.Beats.Count; index++) {
            text.Append($"  {index + 1}. {Normalize(scene.Beats[index].Text).Replace('\n', ' ')}\n");
        }
    }

    private static string Audit(ChapterRef id, string title, ChapterAudit audit) {
        StringBuilder text = new();
        text.Append($"# Audit {Dash} {id} {Dash} {title}\n\n");
        text.Append(Fields(audit.Header));
        Append(text, Normalize(audit.Unsorted).Trim());
        Section(text, "## Verdict", Normalize(audit.Verdict).Trim());
        StringBuilder counts = new();
        foreach (AuditSeverity severity in Enum.GetValues<AuditSeverity>()) {
            Field(counts, severity.ToString(), audit.Count(severity).ToString(CultureInfo.InvariantCulture));
        }
        Section(text, "## Severity Counts", counts.ToString());
        StringBuilder findings = new("| # | Sev | Category | Location | Issue | Rule / Source | Suggested fix |\n|---|---|---|---|---|---|---|\n");
        foreach (AuditFinding finding in audit.Findings) {
            findings.Append(Row(finding.Number.ToString(CultureInfo.InvariantCulture), finding.Severity.ToString(), finding.Category, finding.Location, finding.Issue, finding.Source, finding.SuggestedFix));
        }
        Section(text, "## Findings", findings.ToString());
        Section(text, "## Outline Adherence", Normalize(audit.OutlineAdherence).Trim());
        Section(text, "## Voice Profile", Normalize(audit.VoiceProfile).Trim());
        Section(text, "## Style Metrics", Normalize(audit.StyleMetrics).Trim());
        Section(text, "## Suggested /revise Commands", Normalize(audit.SuggestedRevisions).Trim());
        return text.ToString();
    }

    /// <summary>
    /// Wraps each scene of a chapter in Novel Forge's scene markers. The scene-break line stays between one scene's
    /// closing marker and the next one's opening marker, and the prose is not changed.
    /// </summary>
    public static string AddSceneMarkers(ChapterRef id, string text) {
        StringBuilder result = new();
        int number = 0;
        foreach (Scene scene in SceneParser.Split(text)) {
            if (scene.BreakOffset >= 0) {
                result.Append(result.Length > 0 ? "\n\n" : "").Append(text.Substring(scene.BreakOffset, scene.BreakLength).Trim()).Append("\n\n");
            }
            string body = text[scene.Start..scene.End].Trim('\n', '\r', ' ', '\t');
            if (body.Length == 0) {
                continue;
            }
            SceneRef marker = new(id, ++number);
            result.Append($"<!-- scene:{marker} -->\n{body}\n<!-- /scene:{marker} -->");
        }
        return result.ToString().Trim('\n');
    }

    // =====================================================================
    // Markdown
    // =====================================================================

    private static string Fields(IEnumerable<EntityAttribute> fields) {
        StringBuilder text = new();
        foreach (EntityAttribute field in fields.Where(static field => field.Key.Trim().Length > 0)) {
            Field(text, field.Key, field.Value);
        }
        return text.ToString();
    }

    /// <summary>Writes <c>- **Field:** value</c>. The further lines of a value are indented under it.</summary>
    private static void Field(StringBuilder text, string key, string value) {
        string[] lines = Normalize(value).Split('\n');
        text.Append(lines[0].Length > 0 ? $"- **{key.Trim()}:** {lines[0]}\n" : $"- **{key.Trim()}:**\n");
        foreach (string line in lines.Skip(1).Where(static line => line.Trim().Length > 0)) {
            text.Append($"  {line.Trim()}\n");
        }
    }

    private static string Row(params string[] cells) {
        return $"| {string.Join(" | ", cells.Select(static cell => Normalize(cell).Replace('\n', ' ').Replace("|", "\\|").Trim()))} |\n";
    }

    /// <summary>Adds a heading and what is under it, with one blank line before each.</summary>
    private static void Section(StringBuilder text, string heading, string body) {
        Gap(text);
        text.Append(heading).Append('\n');
        Append(text, body);
    }

    /// <summary>Adds a block of text after a blank line, ending it with one line break.</summary>
    private static void Append(StringBuilder text, string block) {
        string trimmed = block.Trim('\n');
        if (trimmed.Trim().Length == 0) {
            return;
        }
        Gap(text);
        text.Append(trimmed).Append('\n');
    }

    /// <summary>Makes sure the text so far ends with exactly one blank line (or is still empty).</summary>
    private static void Gap(StringBuilder text) {
        while ((text.Length > 0) && (text[^1] == '\n')) {
            text.Length--;
        }
        if (text.Length > 0) {
            text.Append("\n\n");
        }
    }

    private static string Join(string first, string second) {
        StringBuilder text = new(first);
        Append(text, second);
        return text.ToString();
    }

    private static string Normalize(string text) {
        return text.Replace("\r\n", "\n").Replace('\r', '\n');
    }

    /// <summary>A path from the settings, if it stays inside the folder; otherwise the usual one.</summary>
    private static string SafeRelative(string? configured, string fallback) {
        string path = (configured ?? "").Replace('\\', '/').Trim().Trim('/');
        return (path.Length == 0) || path.Contains("..", StringComparison.Ordinal) || Path.IsPathRooted(path) || (path.IndexOfAny(Path.GetInvalidPathChars()) >= 0) ? fallback : path;
    }
}