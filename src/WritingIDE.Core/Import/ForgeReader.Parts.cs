using System.Globalization;
using System.Text.RegularExpressions;

using WritingIDE.Core.Model;

namespace WritingIDE.Core.Import;

// The recap, the style guide, and the three files a chapter has: outline, prose and audit.
public static partial class ForgeReader {
    // =====================================================================
    // Story recap
    // =====================================================================

    private enum RecapSection {
        None,
        Header,
        StorySoFar,
        Digests,
        Chapters,
        Timeline,
        Flags
    }

    private sealed class RecapParser(ForgeDocument document) {
        public void Parse(string file, string text) {
            StoryRecap recap = document.Recap ??= new StoryRecap();
            string stem = Path.GetFileNameWithoutExtension(file);
            bool chapterFile = stem.StartsWith("ch", StringComparison.OrdinalIgnoreCase) && TryChapterId(stem, out _);
            RecapSection section = chapterFile ? RecapSection.Chapters : stem.ToLowerInvariant() switch {
                "index" => RecapSection.Header,
                "digests" => RecapSection.Digests,
                "timeline" => RecapSection.Timeline,
                "flags" => RecapSection.Flags,
                _ => RecapSection.None
            };
            ArcDigest? digest = null;
            ChapterRecap? chapter = null;
            if (chapterFile && TryChapterId(stem, out ChapterRef fileChapter)) {
                // In folder form each synced chapter has its own file, named for its ID.
                chapter = ChapterOf(recap, fileChapter, "");
            }
            foreach (MarkdownBlock block in ForgeMarkdown.Blocks(ForgeMarkdown.Lines(text))) {
                string plain = ForgeMarkdown.Unnumbered(block.Heading);
                (string id, string name) = ForgeMarkdown.SplitHeading(plain);
                if (block.Level == 0) {
                    // Text before the first heading belongs to the part this file is.
                }
                else if ((block.Level == 1) && plain.StartsWith("Story Recap", StringComparison.OrdinalIgnoreCase)) {
                    section = RecapSection.Header;
                    digest = null;
                    chapter = null;
                }
                else if (TrySection(plain, out RecapSection named)) {
                    section = named;
                    digest = null;
                    chapter = null;
                }
                else if ((section == RecapSection.Chapters) && TryChapterId(id, out ChapterRef chapterId)) {
                    chapter = ChapterOf(recap, chapterId, name);
                }
                else if (section == RecapSection.Digests) {
                    digest = new ArcDigest { Title = block.Heading };
                    recap.Digests.Add(digest);
                }
                else {
                    Unsorted(recap, [$"{new string('#', block.Level)} {block.Heading}", .. block.Lines]);
                    continue;
                }
                Body(recap, section, digest, chapter, block.Lines);
            }
        }

        private static ChapterRecap ChapterOf(StoryRecap recap, ChapterRef id, string title) {
            ChapterRecap? chapter = recap.Find(id.ToString());
            if (chapter is null) {
                chapter = new ChapterRecap { ChapterId = id.ToString() };
                recap.Chapters.Add(chapter);
            }
            if (title.Length > 0) {
                chapter.Title = title;
            }
            return chapter;
        }

        private static void Body(StoryRecap recap, RecapSection section, ArcDigest? digest, ChapterRecap? chapter, List<string> lines) {
            if (section == RecapSection.StorySoFar) {
                string text = ForgeMarkdown.Join(lines);
                recap.StorySoFar = recap.StorySoFar.Length == 0 ? text : $"{recap.StorySoFar}\n\n{text}".Trim();
                return;
            }
            List<MarkdownTable> tables = ForgeMarkdown.Tables(lines, out List<string> withoutTables);
            List<string> unsorted = [];
            foreach (MarkdownTable table in tables) {
                int ch = table.Column("Ch", "Chapter");
                if (ch < 0) {
                    unsorted.AddRange([Row(table.Header), Row(table.Header.Select(static _ => "---")), .. table.Rows.Select(Row)]);
                    continue;
                }
                int date = table.Column("Story date / time", "Story date", "Date", "When");
                int elapsed = table.Column("Elapsed since prev", "Elapsed");
                int locations = table.Column("Location(s)", "Where");
                int pov = table.Column("POV");
                foreach (IReadOnlyList<string> row in table.Rows) {
                    recap.Timeline.Add(new TimelineRow {
                        Chapter = ForgeMarkdown.Unwrap(MarkdownTable.Cell(row, ch)),
                        StoryDate = MarkdownTable.Cell(row, date),
                        Elapsed = MarkdownTable.Cell(row, elapsed),
                        Locations = MarkdownTable.Cell(row, locations),
                        PointOfView = MarkdownTable.Cell(row, pov)
                    });
                }
            }
            List<KeyValuePair<string, string>> fields = ForgeMarkdown.Fields(withoutTables, out List<string> rest);
            foreach (KeyValuePair<string, string> field in fields) {
                string label = ForgeFields.Normalize(field.Key);
                if (chapter is not null) {
                    if (label == "folded into") {
                        chapter.FoldedInto = field.Value;
                    }
                    else {
                        chapter.Fields.Add(new EntityAttribute(field.Key, field.Value));
                    }
                }
                else if ((digest is not null) && (label == "events")) {
                    digest.Events = field.Value;
                }
                else if ((digest is not null) && (label == "turns")) {
                    digest.Turns = field.Value;
                }
                else if ((digest is not null) && label.StartsWith("still load", StringComparison.Ordinal)) {
                    digest.StillLoadBearing = field.Value;
                }
                else if (section == RecapSection.Header) {
                    recap.Header.Set(field.Key, ForgeFields.Matches(field.Key, "Last synced chapter") ? ForgeMarkdown.Unwrap(field.Value) : field.Value);
                }
                else {
                    unsorted.Add($"- **{field.Key}:** {field.Value}");
                }
            }
            foreach (string line in rest) {
                Match flag = section == RecapSection.Flags ? ListItem().Match(line) : Match.Empty;
                if (flag.Success) {
                    string[] parts = flag.Groups["text"].Value.Split('\u00B7', 2, StringSplitOptions.TrimEntries);
                    recap.Flags.Add(parts.Length == 2 ? new ContinuityFlag(ForgeMarkdown.Unwrap(parts[0]), parts[1]) : new ContinuityFlag("", parts[0]));
                }
                else {
                    unsorted.Add(line);
                }
            }
            Unsorted(recap, unsorted);
        }

        private static void Unsorted(StoryRecap recap, IEnumerable<string> lines) {
            string text = ForgeMarkdown.Join(lines);
            if (text.Length > 0) {
                recap.Unsorted = recap.Unsorted.Length == 0 ? text : $"{recap.Unsorted}\n\n{text}";
            }
        }

        private static bool TrySection(string heading, out RecapSection section) {
            section = ForgeFields.Normalize(heading) switch {
                "story so far" => RecapSection.StorySoFar,
                "arc digests" or "digests" => RecapSection.Digests,
                "recent chapters" or "chapters" => RecapSection.Chapters,
                "timeline" => RecapSection.Timeline,
                "continuity flags" or "flags" => RecapSection.Flags,
                _ => RecapSection.None
            };
            return section != RecapSection.None;
        }
    }

    // =====================================================================
    // Style guide
    // =====================================================================

    private sealed class StyleParser(ForgeDocument document) {
        public void Parse(string file, string text) {
            StyleGuide guide = document.StyleGuide ??= new StyleGuide();
            string stem = Path.GetFileNameWithoutExtension(file);
            bool isIndex = stem.Equals("index", StringComparison.OrdinalIgnoreCase);
            Match numbered = FileNumber().Match(stem);
            StyleSection? section = numbered.Success ? SectionOf(guide, int.Parse(numbered.Groups["number"].Value, CultureInfo.InvariantCulture), "") : null;
            int sectionLevel = 0;
            foreach (MarkdownBlock block in ForgeMarkdown.Blocks(ForgeMarkdown.Lines(text))) {
                string plain = ForgeMarkdown.Unnumbered(block.Heading);
                int number = ForgeMarkdown.Number(block.Heading);
                StyleSectionInfo? info = StyleGuide.StandardSections.FirstOrDefault(standard => (standard.Number == number) || Same(standard.Title, plain));
                if (block.Level == 0) {
                    // Text before the first heading: the header in a single file, a section's text in a section file.
                }
                else if ((block.Level == 1) && plain.StartsWith("Style Guide", StringComparison.OrdinalIgnoreCase)) {
                    section = null;
                    string name = ForgeMarkdown.SplitHeading(plain).Name;
                    if ((name.Length > 0) && (guide.Header.Find("Guide name") is null)) {
                        guide.Header.Set("Guide name", name);
                    }
                }
                else if ((info is not null) || (number > 0)) {
                    section = SectionOf(guide, info?.Number ?? number, plain);
                    sectionLevel = block.Level;
                }
                else if ((block.Level == 1) && (section is not null) && numbered.Success) {
                    // A section file's own title ("# Dialogue").
                    section.Title = section.Title.Length > 0 ? section.Title : plain;
                    sectionLevel = 1;
                }
                else if ((section is not null) && (block.Level > sectionLevel)) {
                    AppendBody(section, [$"{new string('#', block.Level)} {block.Heading}", .. block.Lines]);
                    continue;
                }
                else if (isIndex && IsFileList(block.Lines)) {
                    // The folder form's list of its own files (Core and Reference). It is written again on export.
                    section = null;
                    continue;
                }
                else {
                    section = null;
                    Unsorted(guide, [$"{new string('#', block.Level)} {block.Heading}", .. block.Lines]);
                    continue;
                }
                Body(guide, section, block.Lines);
            }
        }

        private static void Body(StyleGuide guide, StyleSection? section, List<string> lines) {
            if (section is null) {
                List<KeyValuePair<string, string>> fields = ForgeMarkdown.Fields(lines, out List<string> rest);
                foreach (KeyValuePair<string, string> field in fields) {
                    guide.Header.Set(field.Key, field.Value);
                }
                Unsorted(guide, rest);
                return;
            }
            List<string> body = [];
            StyleRule? rule = null;
            foreach (string line in lines) {
                Match match = RuleLine().Match(line);
                if (match.Success) {
                    rule = new StyleRule(match.Groups["id"].Value.ToUpperInvariant(), match.Groups["text"].Value.Trim());
                    section.Rules.Add(rule);
                }
                else if ((rule is not null) && (line.Length > 0) && char.IsWhiteSpace(line[0]) && (line.Trim().Length > 0)) {
                    rule.Text = $"{rule.Text}\n{line.Trim()}";
                }
                else {
                    rule = null;
                    body.Add(line);
                }
            }
            AppendBody(section, body);
        }

        private static StyleSection SectionOf(StyleGuide guide, int number, string title) {
            StyleSection? section = guide.Sections.FirstOrDefault(candidate => candidate.Number == number);
            if (section is null) {
                section = new StyleSection { Number = number };
                int index = guide.Sections.TakeWhile(candidate => candidate.Number < number).Count();
                guide.Sections.Insert(index, section);
            }
            if (title.Length > 0) {
                section.Title = title;
            }
            else if (section.Title.Length == 0) {
                section.Title = section.Info?.Title ?? "";
            }
            return section;
        }

        private static void AppendBody(StyleSection section, IEnumerable<string> lines) {
            string text = ForgeMarkdown.Join(lines);
            if (text.Length > 0) {
                section.Body = section.Body.Length == 0 ? text : $"{section.Body}\n\n{text}";
            }
        }

        private static void Unsorted(StyleGuide guide, IEnumerable<string> lines) {
            string text = ForgeMarkdown.Join(lines);
            if (text.Length > 0) {
                guide.Unsorted = guide.Unsorted.Length == 0 ? text : $"{guide.Unsorted}\n\n{text}";
            }
        }

        /// <summary>True when every line of a block is a list item that names a .md file.</summary>
        private static bool IsFileList(List<string> lines) {
            List<string> content = lines.Where(static line => line.Trim().Length > 0).ToList();
            return (content.Count > 0) && content.All(static line => ListItem().IsMatch(line) && line.Contains(".md", StringComparison.OrdinalIgnoreCase));
        }

        private static bool Same(string left, string right) {
            return ForgeFields.Normalize(left) == ForgeFields.Normalize(right);
        }
    }

    // =====================================================================
    // Outline
    // =====================================================================

    /// <summary>Reads one outline written the Novel Forge way (an AI reply, or pasted text) for a chapter. Null when it has no scenes and no fields.</summary>
    public static ChapterOutline? ParseOutline(string text, string chapterId) {
        ForgeDocument document = new() { SourcePath = "" };
        ReadOutline(document, $"{chapterId}.md", text);
        ChapterOutline? outline = document.Chapters.FirstOrDefault()?.Outline;
        return (outline is null) || ((outline.Scenes.Count == 0) && (outline.Header.Count == 0)) ? null : outline;
    }

    /// <summary>Reads one audit report written the Novel Forge way for a chapter. Null when nothing in it could be read.</summary>
    public static ChapterAudit? ParseAudit(string text, string chapterId) {
        ForgeDocument document = new() { SourcePath = "" };
        ReadAudit(document, $"{chapterId}.md", text);
        return document.Chapters.FirstOrDefault()?.Audit;
    }

    private static void ReadOutline(ForgeDocument document, string file, string text) {
        List<MarkdownBlock> blocks = ForgeMarkdown.Blocks(ForgeMarkdown.Lines(text));
        string heading = blocks.FirstOrDefault(static block => block.Level == 1)?.Heading ?? "";
        (string id, string title) = ForgeMarkdown.SplitHeading(heading.Split('\u00B7')[0].Trim());
        if (!TryChapterId(id, out ChapterRef chapterId) && !TryChapterId(Path.GetFileNameWithoutExtension(file), out chapterId)) {
            Unreadable(document, file, text, "an outline");
            return;
        }
        ForgeChapter chapter = document.Chapter(chapterId);
        if (chapter.Outline is not null) {
            document.Problems.Add(new ForgeProblem(file, $"There is more than one outline for {chapterId}. This one was kept as unsorted text."));
            document.AddUnsorted(file, ForgeMarkdown.Lines(text));
            return;
        }
        ChapterOutline outline = new();
        chapter.Outline = outline;
        if ((chapter.Title.Length == 0) && TryChapterId(id, out _)) {
            chapter.Title = title;
        }
        List<string> unsorted = [];
        foreach (MarkdownBlock block in blocks) {
            Match sceneHeading = SceneHeading().Match(block.Heading);
            string plain = ForgeFields.Normalize(block.Heading);
            if (block.Level <= 1) {
                List<KeyValuePair<string, string>> fields = ForgeMarkdown.Fields(block.Lines, out List<string> rest);
                foreach (KeyValuePair<string, string> field in fields) {
                    if (ForgeFields.Normalize(field.Key) == "status") {
                        outline.Status = ChapterOutline.ParseStatus(field.Value);
                    }
                    else {
                        outline.Header.Add(new EntityAttribute(field.Key, field.Value));
                    }
                }
                unsorted.AddRange(rest);
            }
            else if (sceneHeading.Success) {
                OutlineScene scene = new() {
                    Number = int.Parse(sceneHeading.Groups["number"].Value, CultureInfo.InvariantCulture),
                    Title = sceneHeading.Groups["title"].Value.Trim()
                };
                List<KeyValuePair<string, string>> fields = ForgeMarkdown.Fields(block.Lines, out List<string> rest);
                foreach (KeyValuePair<string, string> field in fields) {
                    if (ForgeFields.Normalize(field.Key) == "beats") {
                        foreach (string beat in field.Value.Split('\n', StringSplitOptions.RemoveEmptyEntries)) {
                            scene.Beats.Add(new OutlineBeat(ListNumber().Replace(beat, "").Trim()));
                        }
                    }
                    else {
                        scene.Fields.Add(new EntityAttribute(field.Key, field.Value));
                    }
                }
                outline.Scenes.Add(scene);
                if (!ForgeMarkdown.IsBlank(rest)) {
                    // Loose text under a scene stays with the scene, as a field of its own.
                    scene.Fields.Add(new EntityAttribute("Notes", ForgeMarkdown.Join(rest)));
                }
            }
            else if (plain == "chapter turn") {
                List<KeyValuePair<string, string>> fields = ForgeMarkdown.Fields(block.Lines, out List<string> rest);
                foreach (KeyValuePair<string, string> field in fields) {
                    string label = ForgeFields.Normalize(field.Key);
                    if (label == "ends on") {
                        outline.EndsOn = field.Value;
                    }
                    else if (label.StartsWith("open question", StringComparison.Ordinal)) {
                        outline.OpenQuestion = field.Value;
                    }
                    else {
                        unsorted.Add($"- **{field.Key}:** {field.Value}");
                    }
                }
                unsorted.AddRange(rest);
            }
            else if (plain.StartsWith("notes for drafting", StringComparison.Ordinal) || (plain == "drafting notes")) {
                outline.DraftingNotes = ForgeMarkdown.Join(block.Lines);
            }
            else {
                unsorted.AddRange([$"{new string('#', block.Level)} {block.Heading}", .. block.Lines]);
            }
        }
        outline.Unsorted = ForgeMarkdown.Join(unsorted);
    }

    // =====================================================================
    // Chapter prose
    // =====================================================================

    private static void ReadChapter(ForgeDocument document, string file, string text) {
        List<string> lines = ForgeMarkdown.Lines(text).ToList();
        int first = lines.FindIndex(static line => line.Trim().Length > 0);
        string title = "";
        ChapterRef chapterId = default;
        bool hasId = false;
        if ((first >= 0) && lines[first].StartsWith("# ", StringComparison.Ordinal)) {
            // The title line is the file's, not the prose's: it is written again on export.
            (string id, string name) = ForgeMarkdown.SplitHeading(lines[first][2..].Trim());
            hasId = TryChapterId(id, out chapterId) && id.TrimStart('`').StartsWith("ch", StringComparison.OrdinalIgnoreCase);
            title = hasId ? name : lines[first][2..].Trim();
            lines.RemoveRange(0, first + 1);
        }
        if (!hasId && !TryChapterId(Path.GetFileNameWithoutExtension(file), out chapterId)) {
            Unreadable(document, file, text, "a chapter");
            return;
        }
        ForgeChapter chapter = document.Chapter(chapterId);
        if (chapter.Text is not null) {
            document.Problems.Add(new ForgeProblem(file, $"There is more than one chapter file for {chapterId}. This one was kept as unsorted text."));
            document.AddUnsorted(file, ForgeMarkdown.Lines(text));
            return;
        }
        // Every line of prose and every scene marker is kept as written; only blank lines at the two ends go.
        chapter.Text = string.Join("\n", lines).Trim('\n', ' ', '\t');
        if (title.Length > 0) {
            chapter.Title = title;
        }
    }

    // =====================================================================
    // Audit
    // =====================================================================

    private static void ReadAudit(ForgeDocument document, string file, string text) {
        List<MarkdownBlock> blocks = ForgeMarkdown.Blocks(ForgeMarkdown.Lines(text));
        string heading = blocks.FirstOrDefault(static block => block.Level == 1)?.Heading ?? "";
        (string id, string title) = ForgeMarkdown.SplitHeading(StripAudit(heading));
        if (!TryChapterId(id, out ChapterRef chapterId) && !TryChapterId(Path.GetFileNameWithoutExtension(file), out chapterId)) {
            Unreadable(document, file, text, "an audit");
            return;
        }
        ForgeChapter chapter = document.Chapter(chapterId);
        if (chapter.Audit is not null) {
            document.Problems.Add(new ForgeProblem(file, $"There is more than one audit for {chapterId}. This one was kept as unsorted text."));
            document.AddUnsorted(file, ForgeMarkdown.Lines(text));
            return;
        }
        ChapterAudit audit = new();
        chapter.Audit = audit;
        if ((chapter.Title.Length == 0) && TryChapterId(id, out _)) {
            chapter.Title = title;
        }
        List<string> unsorted = [];
        foreach (MarkdownBlock block in blocks) {
            string plain = ForgeFields.Normalize(block.Heading);
            if (block.Level <= 1) {
                List<KeyValuePair<string, string>> fields = ForgeMarkdown.Fields(block.Lines, out List<string> rest);
                foreach (KeyValuePair<string, string> field in fields) {
                    if (ForgeFields.Normalize(field.Key) == "verdict") {
                        audit.Verdict = field.Value;
                    }
                    else {
                        audit.Header.Add(new EntityAttribute(field.Key, field.Value));
                    }
                }
                unsorted.AddRange(rest);
            }
            else if (plain == "verdict") {
                audit.Verdict = ForgeMarkdown.Join(block.Lines);
            }
            else if (plain.StartsWith("severity", StringComparison.Ordinal)) {
                // The counts are worked out from the findings. Anything else under the heading is kept.
                List<KeyValuePair<string, string>> fields = ForgeMarkdown.Fields(block.Lines, out List<string> rest);
                foreach (KeyValuePair<string, string> field in fields) {
                    if (!Enum.TryParse<AuditSeverity>(field.Key.Trim(), ignoreCase: true, out _)) {
                        unsorted.Add($"- **{field.Key}:** {field.Value}");
                    }
                }
                List<MarkdownTable> counts = ForgeMarkdown.Tables(rest, out List<string> other);
                if ((counts.Count == 0) || !ForgeMarkdown.IsBlank(other)) {
                    unsorted.AddRange(other);
                }
            }
            else if (plain == "findings") {
                List<MarkdownTable> tables = ForgeMarkdown.Tables(block.Lines, out List<string> outside);
                foreach (MarkdownTable table in tables) {
                    Findings(audit, table);
                }
                unsorted.AddRange(outside);
            }
            else if (plain == "outline adherence") {
                audit.OutlineAdherence = ForgeMarkdown.Join(block.Lines);
            }
            else if (plain == "voice profile") {
                audit.VoiceProfile = ForgeMarkdown.Join(block.Lines);
            }
            else if (plain == "style metrics") {
                audit.StyleMetrics = ForgeMarkdown.Join(block.Lines);
            }
            else if (plain.Contains("revise", StringComparison.Ordinal)) {
                audit.SuggestedRevisions = ForgeMarkdown.Join(block.Lines);
            }
            else {
                unsorted.AddRange([$"{new string('#', block.Level)} {block.Heading}", .. block.Lines]);
            }
        }
        audit.Unsorted = ForgeMarkdown.Join(unsorted);
    }

    private static void Findings(ChapterAudit audit, MarkdownTable table) {
        int number = table.Header.ToList().FindIndex(static header => header.Trim() is "#" or "No" or "No.");
        int severity = table.Column("Sev", "Severity");
        int category = table.Column("Category");
        int location = table.Column("Location");
        int issue = table.Column("Issue");
        int source = table.Column("Rule / Source", "Source", "Rule");
        int fix = table.Column("Suggested fix", "Fix");
        foreach (IReadOnlyList<string> row in table.Rows) {
            string severityText = MarkdownTable.Cell(row, severity);
            audit.Findings.Add(new AuditFinding {
                Number = int.TryParse(MarkdownTable.Cell(row, number), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : audit.Findings.Count + 1,
                Severity = severityText.StartsWith("crit", StringComparison.OrdinalIgnoreCase) ? AuditSeverity.Critical
                    : severityText.StartsWith("maj", StringComparison.OrdinalIgnoreCase) ? AuditSeverity.Major
                    : AuditSeverity.Minor,
                Category = MarkdownTable.Cell(row, category),
                Location = MarkdownTable.Cell(row, location),
                Issue = MarkdownTable.Cell(row, issue),
                Source = MarkdownTable.Cell(row, source),
                SuggestedFix = MarkdownTable.Cell(row, fix)
            });
        }
    }

    /// <summary>A file in a chapter folder whose chapter cannot be told: reported, and kept whole as unsorted text.</summary>
    private static void Unreadable(ForgeDocument document, string file, string text, string kind) {
        document.Problems.Add(new ForgeProblem(file, $"Could not tell which chapter this is {kind} for (no chapter ID in its name or title). Its text was kept as unsorted.", IsUnreadable: true));
        document.AddUnsorted(file, ForgeMarkdown.Lines(text));
    }

    [GeneratedRegex(@"^\s*[-*+]\s+(?<text>.+?)\s*$")]
    private static partial Regex ListItem();

    [GeneratedRegex(@"^\s*[-*+]\s+\*\*(?<id>S-[A-Za-z]+-\d+)\*\*:?\s*(?<text>.*)$")]
    private static partial Regex RuleLine();

    [GeneratedRegex(@"^(?<number>\d{1,2})-")]
    private static partial Regex FileNumber();

    [GeneratedRegex(@"^Scene\s+(?<number>\d+)\s*(?:[\u2014\u2013:-]\s*(?<title>.*))?$", RegexOptions.IgnoreCase)]
    private static partial Regex SceneHeading();

    [GeneratedRegex(@"^\s*(?:\d+[.)]|[-*+])\s+")]
    private static partial Regex ListNumber();
}