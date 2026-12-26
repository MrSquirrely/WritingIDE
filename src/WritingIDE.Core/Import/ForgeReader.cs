using System.Text.RegularExpressions;

using WritingIDE.Core.Model;

namespace WritingIDE.Core.Import;

/// <summary>
/// Reads a Novel Forge project: a whole folder, one of its store folders (<c>bible/</c>, <c>recap/</c>,
/// <c>style-guide/</c>, <c>outlines/</c>, <c>chapters/</c>, <c>audits/</c>) or a single file. Nothing is changed on disk
/// and nothing is dropped: text the reader does not recognise ends up in <see cref="ForgeDocument.Unsorted"/>, and a
/// file it cannot read is listed in <see cref="ForgeDocument.Problems"/> while the rest is still read.
/// </summary>
public static partial class ForgeReader {
    public const string BibleFile = "story-bible.md";
    public const string BibleFolder = "bible";
    public const string RecapFile = "story-recap.md";
    public const string RecapFolder = "recap";
    public const string StyleFile = "style-guide.md";
    public const string StyleFolder = "style-guide";
    public const string OutlinesFolder = "outlines";
    public const string ChaptersFolder = "chapters";
    public const string AuditsFolder = "audits";
    public const string SettingsFile = "novel-forge.md";
    public const string IndexFile = "index.md";

    /// <summary>The separator in "story-bible.md › 4. Characters", which says where unsorted text came from.</summary>
    public const string SourceSeparator = " \u203A ";

    public const string FileFilter = "Novel Forge files (*.md)|*.md;*.markdown|All files (*.*)|*.*";

    private enum Store {
        None,
        Bible,
        Recap,
        Style,
        Outline,
        Chapter,
        Audit,
        Settings
    }

    /// <summary>Reads a folder or a file. Never throws for a file it cannot read: see <see cref="ForgeDocument.Problems"/>.</summary>
    public static ForgeDocument Read(string path) {
        string full = Path.GetFullPath(path);
        ForgeDocument document = new() { SourcePath = full };
        Parsers parsers = new(document);
        if (Directory.Exists(full)) {
            ReadFolder(document, full, parsers);
        }
        else if (File.Exists(full)) {
            ReadSingleFile(document, full, parsers);
        }
        else {
            document.Problems.Add(new ForgeProblem(Path.GetFileName(full), "The file or folder does not exist.", IsUnreadable: true));
        }
        Finish(document, parsers);
        return document;
    }

    /// <summary>Reads Novel Forge text that is not in a file, such as text pasted into the import window.</summary>
    public static ForgeDocument ReadText(string text, string name) {
        ForgeDocument document = new() { SourcePath = name };
        Parsers parsers = new(document);
        Store store = Classify(name, "", text);
        if (store != Store.None) {
            ReadPart(document, store, name, text, parsers);
        }
        Finish(document, parsers);
        return document;
    }

    private static void ReadFolder(ForgeDocument document, string root, Parsers parsers) {
        Store own = StoreOfFolder(Path.GetFileName(root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));
        bool isProject = File.Exists(Path.Combine(root, BibleFile)) || File.Exists(Path.Combine(root, RecapFile)) || File.Exists(Path.Combine(root, StyleFile))
            || File.Exists(Path.Combine(root, SettingsFile))
            || new[] { BibleFolder, RecapFolder, StyleFolder, OutlinesFolder, ChaptersFolder, AuditsFolder }.Any(folder => Directory.Exists(Path.Combine(root, folder)));
        if (!isProject && (own != Store.None)) {
            // One store folder on its own: "bible/", "outlines/" and so on.
            ReadStoreFolder(document, root, root, own, parsers);
            return;
        }

        Dictionary<string, string> settings = new(StringComparer.OrdinalIgnoreCase);
        string settingsPath = Path.Combine(root, SettingsFile);
        if (File.Exists(settingsPath) && TryReadFile(document, root, settingsPath, out string settingsText)) {
            document.Settings = settingsText;
            document.IsNovelForge = true;
            settings = ParseSettings(settingsText);
        }

        ReadStore(document, root, Store.Bible, Path.Combine(root, BibleFile), Path.Combine(root, BibleFolder), parsers);
        string recap = Resolve(root, settings.GetValueOrDefault("recap_path"), RecapFile);
        ReadStore(document, root, Store.Recap, recap, Directory.Exists(recap) ? recap : Path.Combine(root, RecapFolder), parsers);
        string style = Resolve(root, settings.GetValueOrDefault("style_guide_path"), StyleFile);
        string styleFolder = Directory.Exists(style) ? style : Path.Combine(root, StyleFolder);
        ReadStore(document, root, Store.Style, style, styleFolder, parsers);
        if (document.StyleGuide is not null) {
            string used = Directory.Exists(styleFolder) ? styleFolder : style;
            if (Path.GetRelativePath(root, used).StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(Path.GetRelativePath(root, used))) {
                document.StyleGuidePath = used;
            }
        }
        ReadStoreFolder(document, root, Path.Combine(root, OutlinesFolder), Store.Outline, parsers);
        ReadStoreFolder(document, root, Resolve(root, settings.GetValueOrDefault("chapters_dir"), ChaptersFolder), Store.Chapter, parsers);
        ReadStoreFolder(document, root, Path.Combine(root, AuditsFolder), Store.Audit, parsers);
    }

    /// <summary>Reads a store that can be one file or a folder. The folder wins, and the single file is then reported as stale.</summary>
    private static void ReadStore(ForgeDocument document, string root, Store store, string file, string folder, Parsers parsers) {
        bool hasFolder = Directory.Exists(folder) && Directory.EnumerateFiles(folder, "*.md").Any();
        bool hasFile = File.Exists(file);
        if (hasFolder) {
            ReadStoreFolder(document, root, folder, store, parsers);
            if (hasFile) {
                document.Problems.Add(new ForgeProblem(Relative(root, file),
                    $"Both this file and the {Relative(root, folder)}/ folder exist. The folder was read; this file is stale and was ignored."));
            }
        }
        else if (hasFile && TryReadFile(document, root, file, out string text)) {
            ReadPart(document, store, Relative(root, file), text, parsers);
        }
    }

    /// <summary>Reads the .md files of a folder: <c>index.md</c> first, then the rest in name order.</summary>
    private static void ReadStoreFolder(ForgeDocument document, string root, string folder, Store store, Parsers parsers) {
        if (!Directory.Exists(folder)) {
            return;
        }
        List<string> files = Directory.EnumerateFiles(folder, "*.md")
            .OrderBy(static file => Path.GetFileName(file).Equals(IndexFile, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(static file => Path.GetFileName(file), StringComparer.OrdinalIgnoreCase)
            .ToList();
        foreach (string file in files) {
            if (TryReadFile(document, root, file, out string text)) {
                ReadPart(document, store, Relative(root, file), text, parsers);
            }
        }
    }

    private static void ReadSingleFile(ForgeDocument document, string path, Parsers parsers) {
        string root = Path.GetDirectoryName(path) ?? "";
        if (!TryReadFile(document, root, path, out string text)) {
            return;
        }
        Store store = Classify(Path.GetFileName(path), Path.GetFileName(root), text);
        if (store == Store.None) {
            // Not a Novel Forge file: the caller offers the ordinary importer instead.
            document.Files.Clear();
            return;
        }
        if (store == Store.Settings) {
            document.Settings = text;
            document.IsNovelForge = true;
            return;
        }
        ReadPart(document, store, Path.GetFileName(path), text, parsers);
    }

    private static void ReadPart(ForgeDocument document, Store store, string file, string text, Parsers parsers) {
        document.IsNovelForge = true;
        if (text.Trim().Length == 0) {
            document.Problems.Add(new ForgeProblem(file, "The file is empty."));
            if (store != Store.Chapter) {
                return;
            }
        }
        switch (store) {
            case Store.Bible:
                parsers.Bible.Parse(file, text);
                break;
            case Store.Recap:
                parsers.Recap.Parse(file, text);
                break;
            case Store.Style:
                parsers.Style.Parse(file, text);
                break;
            case Store.Outline:
                ReadOutline(document, file, text);
                break;
            case Store.Chapter:
                ReadChapter(document, file, text);
                break;
            case Store.Audit:
                ReadAudit(document, file, text);
                break;
            case Store.Settings:
                document.Settings = text;
                break;
        }
    }

    private static void Finish(ForgeDocument document, Parsers parsers) {
        parsers.Bible.Complete();
        // A chapter with no heading of its own takes the title its outline, audit or recap gave it.
        foreach (ForgeChapter chapter in document.Chapters.Where(static chapter => chapter.Title.Length == 0)) {
            chapter.Title = document.Recap?.Find(chapter.Id)?.Title ?? "";
        }
    }

    /// <summary>Works out what a single file is from its name, the folder it is in and its first heading.</summary>
    private static Store Classify(string fileName, string folderName, string text) {
        string name = fileName.ToLowerInvariant();
        if (name == SettingsFile) {
            return Store.Settings;
        }
        if (name == BibleFile) {
            return Store.Bible;
        }
        if (name == RecapFile) {
            return Store.Recap;
        }
        if (name == StyleFile) {
            return Store.Style;
        }
        Store folder = StoreOfFolder(folderName);
        if (folder != Store.None) {
            return folder;
        }
        string heading = ForgeMarkdown.Blocks(ForgeMarkdown.Lines(text)).FirstOrDefault(static block => block.Level == 1)?.Heading ?? "";
        if (heading.StartsWith("Story Bible", StringComparison.OrdinalIgnoreCase)) {
            return Store.Bible;
        }
        if (heading.StartsWith("Story Recap", StringComparison.OrdinalIgnoreCase)) {
            return Store.Recap;
        }
        if (heading.StartsWith("Style Guide", StringComparison.OrdinalIgnoreCase)) {
            return Store.Style;
        }
        if (heading.EndsWith("Beat Sheet", StringComparison.OrdinalIgnoreCase)) {
            return Store.Outline;
        }
        if (heading.StartsWith("Audit", StringComparison.OrdinalIgnoreCase) && TryChapterId(ForgeMarkdown.SplitHeading(StripAudit(heading)).Id, out _)) {
            return Store.Audit;
        }
        // A chapter file is named for its ID, or starts with it, or carries scene markers.
        bool named = name.StartsWith("ch", StringComparison.Ordinal) && TryChapterId(Path.GetFileNameWithoutExtension(fileName), out _);
        return named || TryChapterId(ForgeMarkdown.SplitHeading(heading).Id, out _) || SceneMarker().IsMatch(text) ? Store.Chapter : Store.None;
    }

    private static Store StoreOfFolder(string folderName) {
        return folderName.ToLowerInvariant() switch {
            BibleFolder => Store.Bible,
            RecapFolder => Store.Recap,
            StyleFolder => Store.Style,
            OutlinesFolder => Store.Outline,
            ChaptersFolder => Store.Chapter,
            AuditsFolder => Store.Audit,
            _ => Store.None
        };
    }

    /// <summary>Reads <c>key: value</c> lines, with or without list marks, bold and code ticks.</summary>
    internal static Dictionary<string, string> ParseSettings(string text) {
        Dictionary<string, string> settings = new(StringComparer.OrdinalIgnoreCase);
        foreach (string line in ForgeMarkdown.Lines(text)) {
            Match match = SettingPattern().Match(line);
            if (match.Success) {
                settings[match.Groups["key"].Value] = match.Groups["value"].Value.Trim().Trim('`', '"', '\'').Trim();
            }
        }
        return settings;
    }

    private static string Resolve(string root, string? configured, string fallback) {
        string relative = string.IsNullOrWhiteSpace(configured) ? fallback : configured;
        try {
            return Path.GetFullPath(Path.Combine(root, relative));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException) {
            return Path.Combine(root, fallback);
        }
    }

    private static bool TryReadFile(ForgeDocument document, string root, string path, out string text) {
        string relative = Relative(root, path);
        try {
            text = File.ReadAllText(path);
            document.Files.Add(relative);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) {
            document.Problems.Add(new ForgeProblem(relative, $"Could not be read: {exception.Message}", IsUnreadable: true));
            text = "";
            return false;
        }
    }

    private static string Relative(string root, string path) {
        return Path.GetRelativePath(root, path).Replace('\\', '/');
    }

    /// <summary>True for "ch-07", "CH-07a-interlude", "chapter 7" and "7"; false for a title that merely has a number in it.</summary>
    internal static bool TryChapterId(string text, out ChapterRef chapter) {
        return ChapterRef.TryParse(ForgeMarkdown.Unwrap(text), out chapter);
    }

    private static string StripAudit(string heading) {
        return AuditPrefix().Replace(heading, "");
    }

    internal static string Source(string file, string heading) {
        return heading.Length > 0 ? $"{file}{SourceSeparator}{heading}" : file;
    }

    internal static string Row(IEnumerable<string> cells) {
        return $"| {string.Join(" | ", cells)} |";
    }

    [GeneratedRegex(@"^\s*(?:[-*+]\s+)?(?:\*\*)?`?(?<key>[a-z][a-z0-9_]*)`?(?:\s*[:=]\s*(?:\*\*)?|\*\*\s*[:=]?)\s*(?<value>.+?)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex SettingPattern();

    [GeneratedRegex(@"<!--\s*/?scene:[^>]*-->", RegexOptions.IgnoreCase)]
    internal static partial Regex SceneMarker();

    [GeneratedRegex(@"^Audit(?:\s+report)?\s*(?:[\u2014\u2013:-]\s*|\s+of\s+|\s+)", RegexOptions.IgnoreCase)]
    private static partial Regex AuditPrefix();

    /// <summary>The parsers that gather one store from several files.</summary>
    private sealed class Parsers(ForgeDocument document) {
        public BibleParser Bible { get; } = new(document);

        public RecapParser Recap { get; } = new(document);

        public StyleParser Style { get; } = new(document);
    }

    // =====================================================================
    // Story bible
    // =====================================================================

    private enum BibleSection {
        None,
        Header,
        Index,
        Premise,
        Rules,
        Setting,
        Characters,
        Factions,
        Lore,
        Plot,
        State,
        Threads,
        Changelog
    }

    private sealed class BibleParser(ForgeDocument document) {
        private readonly Dictionary<string, (string Name, string Hook)> _index = new(StringComparer.OrdinalIgnoreCase);
        private BibleSection _section;
        private StoryEntity? _entity;
        private int _entityLevel;
        private PlotArc? _arc;
        private string _stateId = "";
        private string _file = "";
        private string _heading = "";

        public void Parse(string file, string text) {
            StoryBible bible = document.Bible ??= new StoryBible();
            _file = file;
            _section = SectionOfFile(Path.GetFileNameWithoutExtension(file));
            Leave();
            foreach (MarkdownBlock block in ForgeMarkdown.Blocks(ForgeMarkdown.Lines(text))) {
                string plain = ForgeMarkdown.Unnumbered(block.Heading);
                (string id, string name) = ForgeMarkdown.SplitHeading(plain);
                id = ForgeMarkdown.Unwrap(id);
                _heading = block.Heading;
                if (block.Level == 0) {
                    // Text before the first heading belongs to the part this file is.
                }
                else if ((block.Level == 1) && plain.StartsWith("Story Bible", StringComparison.OrdinalIgnoreCase)) {
                    document.Title = name.Length > 0 ? name : document.Title;
                    _section = BibleSection.Header;
                    Leave();
                }
                else if (plain.StartsWith("STATE:", StringComparison.OrdinalIgnoreCase)) {
                    Leave();
                    _section = BibleSection.State;
                    _stateId = ForgeMarkdown.Unwrap(plain["STATE:".Length..]);
                }
                else if (ForgeId.TryParse(id, out string prefix, out string slug) && (prefix == ForgeId.Arc)) {
                    Leave();
                    _section = BibleSection.Plot;
                    _arc = new PlotArc(name.Length > 0 ? name : Humanize(slug)) { ForgeId = id };
                    document.Arcs.Add(_arc);
                }
                else if (ForgeId.TryParse(id, out prefix, out slug) && ForgeId.TryGetKind(prefix, out EntityKind kind)) {
                    Leave();
                    BeginEntity(kind, id, name.Length > 0 ? name : Humanize(slug), block.Level);
                }
                else if (TrySection(plain, out BibleSection section) && ((_entity is null) || (block.Level <= _entityLevel))) {
                    Leave();
                    _section = section;
                }
                else if ((_entity is not null) && (block.Level > _entityLevel)) {
                    // A sub-heading inside an entry stays with the entry, in its notes.
                    AppendNotes(_entity, [$"{new string('#', block.Level)} {block.Heading}", .. block.Lines]);
                    continue;
                }
                else if ((block.Level >= 3) && TryKind(_section, out EntityKind sectionKind)) {
                    // An entry heading with no ID: it gets one when it is imported.
                    Leave();
                    BeginEntity(sectionKind, "", plain, block.Level);
                }
                else {
                    Leave();
                    _section = BibleSection.None;
                    document.AddUnsorted(Source(file, block.Heading), block.Lines);
                    continue;
                }
                Body(bible, block.Lines);
            }
        }

        private void Leave() {
            _entity = null;
            _arc = null;
            _stateId = "";
        }

        private void BeginEntity(EntityKind kind, string id, string name, int level) {
            StoryEntity? existing = id.Length > 0 ? document.FindEntity(id) : null;
            if (existing is not null) {
                document.Problems.Add(new ForgeProblem(_file, $"{id} has two entries. Their fields were put together."));
            }
            _entity = existing ?? new StoryEntity(kind, name) { ForgeId = id };
            _entityLevel = level;
            if (existing is null) {
                document.Entities.Add(_entity);
            }
        }

        private void Body(StoryBible bible, List<string> lines) {
            string source = Source(_file, _heading);
            List<MarkdownTable> tables = ForgeMarkdown.Tables(lines, out List<string> withoutTables);
            foreach (MarkdownTable table in tables) {
                Table(table, source);
            }
            List<KeyValuePair<string, string>> fields = ForgeMarkdown.Fields(withoutTables, out List<string> rest);
            List<string> unsorted = [];
            foreach (KeyValuePair<string, string> field in fields) {
                if (_entity is not null) {
                    if (ForgeFields.Normalize(field.Key) == "aliases") {
                        _entity.Aliases = field.Value;
                    }
                    else {
                        _entity.Attributes.Add(new EntityAttribute(field.Key, field.Value));
                    }
                }
                else if (_section == BibleSection.Header) {
                    bible.Header.Set(field.Key, ForgeFields.Matches(field.Key, "State as of") ? ForgeMarkdown.Unwrap(field.Value) : field.Value);
                }
                else if (_section == BibleSection.Premise) {
                    bible.Premise.Set(field.Key, field.Value);
                }
                else if (_section == BibleSection.Setting) {
                    bible.Setting.Set(field.Key, field.Value);
                }
                else if ((_section == BibleSection.Plot) && (_arc is null)) {
                    bible.PlotStructure.Set(field.Key, field.Value);
                }
                else {
                    unsorted.Add($"- **{field.Key}:** {field.Value}");
                }
            }
            if (_entity is not null) {
                AppendNotes(_entity, rest);
                rest = [];
            }
            else if (_section == BibleSection.Changelog) {
                rest = Changelog(bible, rest);
            }
            document.AddUnsorted(source, [.. unsorted, .. rest]);
        }

        private void Table(MarkdownTable table, string source) {
            if (table.HasColumns("ID", "Name")) {
                int id = table.Column("ID");
                int name = table.Column("Name");
                int hook = table.Column("One-line hook", "Hook", "Summary");
                foreach (IReadOnlyList<string> row in table.Rows) {
                    _index[ForgeMarkdown.Unwrap(MarkdownTable.Cell(row, id))] = (MarkdownTable.Cell(row, name), MarkdownTable.Cell(row, hook));
                }
                KeepExtra(table, source, id, name, hook, table.Column("Type"));
            }
            else if (table.HasColumns("ID", "Setup")) {
                int id = table.Column("ID");
                int setup = table.Column("Setup");
                int planted = table.Column("Planted");
                int payoff = table.Column("Planned payoff", "Payoff");
                int status = table.Column("Status");
                foreach (IReadOnlyList<string> row in table.Rows) {
                    string threadId = ForgeMarkdown.Unwrap(MarkdownTable.Cell(row, id));
                    string description = MarkdownTable.Cell(row, setup);
                    bool valid = ForgeId.TryParse(threadId, out _, out string slug);
                    PlotThread thread = new(valid ? Humanize(slug) : Shorten(description.Length > 0 ? description : threadId)) {
                        ForgeId = valid ? threadId : "",
                        Description = description,
                        Planted = ForgeMarkdown.Unwrap(MarkdownTable.Cell(row, planted)),
                        PlannedPayoff = MarkdownTable.Cell(row, payoff)
                    };
                    string statusText = MarkdownTable.Cell(row, status);
                    thread.SetForgeStatus(statusText);
                    if (!IsKnownThreadStatus(statusText)) {
                        document.Problems.Add(new ForgeProblem(_file, $"Thread {threadId} has the status \"{statusText}\", which is not one Novel Forge uses. It was imported as open."));
                        document.AddUnsorted(source, [Row(row)]);
                    }
                    document.Threads.Add(thread);
                }
                KeepExtra(table, source, id, setup, planted, payoff, status);
            }
            else if (table.HasColumns("Field", "Value") && (_stateId.Length > 0)) {
                int field = table.Column("Field");
                int value = table.Column("Value");
                int asOf = table.Column("As of");
                StoryEntity? entity = document.FindEntity(_stateId);
                if (entity is null) {
                    // The character may be defined in a file that is read later (bible/state.md before a late characters file): hold it.
                    entity = new StoryEntity(EntityKind.Character, "") { ForgeId = _stateId };
                    _orphanStates.Add(entity);
                }
                foreach (IReadOnlyList<string> row in table.Rows) {
                    entity.State.Add(new StateValue(MarkdownTable.Cell(row, field), MarkdownTable.Cell(row, value), ForgeMarkdown.Unwrap(MarkdownTable.Cell(row, asOf))));
                }
                KeepExtra(table, source, field, value, asOf);
            }
            else if (table.HasColumns("Pair", "Status")) {
                int pair = table.Column("Pair");
                int status = table.Column("Status");
                int trend = table.Column("Trend");
                int shift = table.Column("Last shift");
                int asOf = table.Column("As of");
                foreach (IReadOnlyList<string> row in table.Rows) {
                    document.RelationshipMatrix.Add(new RelationshipState {
                        Pair = MarkdownTable.Cell(row, pair),
                        Status = MarkdownTable.Cell(row, status),
                        Trend = MarkdownTable.Cell(row, trend),
                        LastShift = MarkdownTable.Cell(row, shift),
                        AsOf = ForgeMarkdown.Unwrap(MarkdownTable.Cell(row, asOf))
                    });
                }
                KeepExtra(table, source, pair, status, trend, shift, asOf);
            }
            else if (table.HasColumns("Element", "State")) {
                int element = table.Column("Element");
                int state = table.Column("State");
                int asOf = table.Column("As of");
                foreach (IReadOnlyList<string> row in table.Rows) {
                    document.WorldState.Add(new WorldStateValue {
                        Element = MarkdownTable.Cell(row, element),
                        State = MarkdownTable.Cell(row, state),
                        AsOf = ForgeMarkdown.Unwrap(MarkdownTable.Cell(row, asOf))
                    });
                }
                KeepExtra(table, source, element, state, asOf);
            }
            else if (table.HasColumns("Beat")) {
                if (_arc is null) {
                    // A beat table with no arc heading above it.
                    _arc = new PlotArc("Main");
                    document.Arcs.Add(_arc);
                }
                int beat = table.Column("Beat");
                int target = table.Column("Target ch", "Target chapter", "Target", "Chapter");
                int summary = table.Column("Summary");
                int status = table.Column("Status");
                foreach (IReadOnlyList<string> row in table.Rows) {
                    _arc.Beats.Add(new Beat {
                        Name = MarkdownTable.Cell(row, beat),
                        TargetChapter = ForgeMarkdown.Unwrap(MarkdownTable.Cell(row, target)),
                        Notes = MarkdownTable.Cell(row, summary),
                        Status = MarkdownTable.Cell(row, status)
                    });
                }
                KeepExtra(table, source, beat, target, summary, status);
            }
            else {
                document.AddUnsorted(source, [Row(table.Header), Row(table.Header.Select(static _ => "---")), .. table.Rows.Select(Row)]);
            }
        }

        private readonly List<StoryEntity> _orphanStates = [];

        /// <summary>Keeps the cells of columns the reader has no place for, so a table with an added column loses nothing.</summary>
        private void KeepExtra(MarkdownTable table, string source, params int[] known) {
            List<int> extra = Enumerable.Range(0, table.Header.Count).Where(column => !known.Contains(column)).ToList();
            if (extra.Count == 0) {
                return;
            }
            List<string> kept = table.Rows.Where(row => extra.Any(column => MarkdownTable.Cell(row, column).Length > 0)).Select(Row).ToList();
            if (kept.Count > 0) {
                document.Problems.Add(new ForgeProblem(_file, $"A table has columns that are not Novel Forge's ({string.Join(", ", extra.Select(column => table.Header[column]))}). Its rows were also kept as unsorted text."));
                document.AddUnsorted(source, [Row(table.Header), Row(table.Header.Select(static _ => "---")), .. kept]);
            }
        }

        private List<string> Changelog(StoryBible bible, List<string> lines) {
            List<string> rest = [];
            foreach (string line in lines) {
                string text = line.Trim();
                string[] parts = text.StartsWith('-') || text.StartsWith('*') ? text[1..].Split('\u00B7', 3, StringSplitOptions.TrimEntries) : [];
                if (parts.Length == 3) {
                    bible.Changelog.Add(new ChangelogEntry(parts[0], parts[1], parts[2]));
                }
                else {
                    rest.Add(line);
                }
            }
            return rest;
        }

        /// <summary>
        /// Joins what the files said in different places, once every bible file is read: state blocks, index hooks, and
        /// index rows with no entry.
        /// </summary>
        public void Complete() {
            foreach (StoryEntity orphan in _orphanStates.ToList()) {
                StoryEntity? entity = document.FindEntity(orphan.ForgeId);
                if (entity is not null) {
                    foreach (StateValue state in orphan.State) {
                        entity.State.Add(state);
                    }
                    _orphanStates.Remove(orphan);
                }
            }
            foreach ((string id, (string name, string hook)) in _index) {
                StoryEntity? entity = document.FindEntity(id);
                if ((entity is null) && ForgeId.TryParse(id, out string prefix, out string slug) && ForgeId.TryGetKind(prefix, out EntityKind kind)) {
                    entity = new StoryEntity(kind, name.Length > 0 ? name : Humanize(slug)) { ForgeId = id };
                    document.Entities.Add(entity);
                    document.Problems.Add(new ForgeProblem(_file, $"{id} is in the index but has no entry. It was imported with its name and hook only."));
                }
                if ((entity is not null) && (entity.Summary.Length == 0) && !ForgeTags.IsPlaceholder(hook)) {
                    entity.Summary = hook;
                }
            }
            _index.Clear();
            foreach (StoryEntity orphan in _orphanStates) {
                document.Problems.Add(new ForgeProblem(_file, $"There is a state block for {orphan.ForgeId}, but no entry with that ID. Its rows were kept as unsorted text."));
                document.AddUnsorted(Source(_file, $"STATE: {orphan.ForgeId}"),
                    ["| Field | Value | As of |", "|---|---|---|", .. orphan.State.Select(static state => Row([state.Field, state.Value, state.AsOf]))]);
            }
            _orphanStates.Clear();
        }

        private static void AppendNotes(StoryEntity entity, IEnumerable<string> lines) {
            string text = ForgeMarkdown.Join(lines);
            if (text.Length > 0) {
                entity.Notes = entity.Notes.Length == 0 ? text : $"{entity.Notes}\n\n{text}";
            }
        }

        private static bool IsKnownThreadStatus(string status) {
            string text = ForgeTags.Strip(status).Trim().ToLowerInvariant();
            return (text.Length == 0) || text is "open" or "advanced" or "abandoned" || text.StartsWith("paid off", StringComparison.Ordinal);
        }

        private static bool TrySection(string heading, out BibleSection section) {
            string text = ForgeFields.Normalize(heading);
            section = text switch {
                "index" => BibleSection.Index,
                "premise" => BibleSection.Premise,
                "world rules" or "rules" or "world" or "world rules magic" or "magic" => BibleSection.Rules,
                "setting" or "places" or "setting places" => BibleSection.Setting,
                "characters" or "cast" => BibleSection.Characters,
                "plot structure" or "plot" or "arcs" => BibleSection.Plot,
                "dynamic state" or "state" or "relationship matrix" or "world state" => BibleSection.State,
                "open threads" or "threads" => BibleSection.Threads,
                "changelog" or "change log" => BibleSection.Changelog,
                _ when text.StartsWith("factions", StringComparison.Ordinal) => BibleSection.Factions,
                _ when text.StartsWith("lore", StringComparison.Ordinal) => BibleSection.Lore,
                _ => BibleSection.None
            };
            return section != BibleSection.None;
        }

        private static BibleSection SectionOfFile(string name) {
            return name.ToLowerInvariant() switch {
                "index" => BibleSection.Header,
                "world" => BibleSection.Rules,
                "characters" => BibleSection.Characters,
                "factions" => BibleSection.Factions,
                "places" => BibleSection.Setting,
                "lore" => BibleSection.Lore,
                "plot" => BibleSection.Plot,
                "state" => BibleSection.State,
                "threads" => BibleSection.Threads,
                _ => BibleSection.None
            };
        }

        private static bool TryKind(BibleSection section, out EntityKind kind) {
            (bool found, kind) = section switch {
                BibleSection.Rules => (true, EntityKind.Rule),
                BibleSection.Setting => (true, EntityKind.Place),
                BibleSection.Characters => (true, EntityKind.Character),
                BibleSection.Factions => (true, EntityKind.Faction),
                BibleSection.Lore => (true, EntityKind.Lore),
                _ => (false, EntityKind.Character)
            };
            return found;
        }
    }

    internal static string Humanize(string slug) {
        string text = slug.Replace('-', ' ').Trim();
        return text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
    }

    private static string Shorten(string text) {
        string line = text.Split('\n')[0].Trim();
        return line.Length <= 60 ? line : line[..57].TrimEnd() + "...";
    }
}