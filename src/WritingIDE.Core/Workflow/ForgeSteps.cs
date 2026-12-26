using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

using WritingIDE.Core.Analysis;
using WritingIDE.Core.Export;
using WritingIDE.Core.Model;
using WritingIDE.Core.Persistence;

namespace WritingIDE.Core.Workflow;

// =========================================================================
// Bible: guided setup
// =========================================================================

/// <summary>One thing the bible does not say yet, as a question with a box for the answer.</summary>
public sealed class BibleGap(string section, string target, string fieldName, Action<string> save) : ObservableObject {
    /// <summary>Header, Premise, Setting, Plot structure, or the kind of an entry.</summary>
    public string Section { get; } = section;

    /// <summary>What the answer belongs to: "Story bible", or an entry's name and ID.</summary>
    public string Target { get; } = target;

    public string Field { get; } = fieldName;

    public string Answer { get; set => SetProperty(ref field, value); } = "";

    internal Action<string> Save { get; } = save;
}

/// <summary>The Bible step: finds what the bible does not say yet, and saves only the answers the writer gives.</summary>
public static class BibleStep {
    /// <summary>The fields of each kind of entry that the setup asks about when they are empty. The rest are filled in on the entry's own page.</summary>
    private static IReadOnlyList<string> KeyFields(EntityKind kind) {
        return kind == EntityKind.Character ? ["Role", "Want (external)", "Need (internal)", "Voice"] : ForgeFields.For(kind).Take(2).ToList();
    }

    /// <summary>Every gap: an empty field of the bible's own sections, and an empty hook or key field of an entry. Nothing that is filled in is asked again.</summary>
    public static IReadOnlyList<BibleGap> FindGaps(NovelProject project) {
        List<BibleGap> gaps = [];
        void Section(string name, FieldList fields, IReadOnlyList<string> expected) {
            foreach (string label in expected.Where(label => IsEmpty(fields.Get(label)) && (label != "State as of") && (label != "Last updated"))) {
                gaps.Add(new BibleGap(name, "Story bible", label, answer => fields.Set(fields.Find(label)?.Key ?? label, answer)));
            }
        }

        Section("Header", project.Bible.Header, ForgeFields.BibleHeader);
        Section("Premise", project.Bible.Premise, ForgeFields.Premise);
        Section("Setting", project.Bible.Setting, ForgeFields.Setting);
        Section("Plot structure", project.Bible.PlotStructure, ForgeFields.PlotStructure);
        foreach (StoryEntity entity in project.Entities) {
            string target = $"{entity.Name} ({entity.ForgeId})";
            string kind = entity.KindInfo.DisplayName;
            if (IsEmpty(entity.Summary)) {
                gaps.Add(new BibleGap(kind, target, "One-line hook", answer => entity.Summary = answer));
            }
            foreach (string label in KeyFields(entity.Kind).Where(label => IsEmpty(entity.GetField(label)))) {
                gaps.Add(new BibleGap(kind, target, label, answer => entity.SetField(label, answer)));
            }
        }
        return gaps;
    }

    /// <summary>What the bible has none of at all, as plain suggestions: no characters, no places, no rules, no style guide.</summary>
    public static IReadOnlyList<string> MissingParts(NovelProject project) {
        List<string> missing = [];
        foreach ((EntityKind kind, string hint) in new[] {
            (EntityKind.Character, "Add the people the story follows with the Lore step."),
            (EntityKind.Place, "Add where it happens with the Lore step."),
            (EntityKind.Rule, "If the world has rules of its own (magic, technology, law), add them with the Lore step.")
        }) {
            if (!project.GetEntities(kind).Any()) {
                missing.Add($"No {EntityKindInfo.Get(kind).PluralName.ToLowerInvariant()} yet. {hint}");
            }
        }
        if ((project.BeatSheet is null) && (project.Arcs.Count == 0)) {
            missing.Add("No plot structure yet. Pick one on Analyze > Beat Sheet, or add an arc on the Story Bible's Plot structure tab.");
        }
        if (project.StyleGuide is null) {
            missing.Add("No style guide yet. Create or import one with the Style step.");
        }
        return missing;
    }

    /// <summary>Puts an AI's suggested answers (a JSON array of n and answer) into the gaps that are still blank. The writer edits them before saving.</summary>
    /// <returns>How many gaps got a suggestion.</returns>
    public static int ReadAnswers(string reply, IReadOnlyList<BibleGap> gaps) {
        int start = reply.IndexOf('[');
        int end = reply.LastIndexOf(']');
        if ((start < 0) || (end <= start)) {
            return 0;
        }
        int filled = 0;
        try {
            foreach (JsonObject item in (JsonNode.Parse(reply[start..(end + 1)]) as JsonArray)?.OfType<JsonObject>() ?? []) {
                string answer = item["answer"]?.ToString().Trim() ?? "";
                if (int.TryParse(item["n"]?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) && (number >= 1) && (number <= gaps.Count)
                    && (answer.Length > 0) && (gaps[number - 1].Answer.Trim().Length == 0)) {
                    gaps[number - 1].Answer = answer;
                    filled++;
                }
            }
        }
        catch (JsonException) {
            return filled;
        }
        return filled;
    }

    /// <summary>Saves the answers that were given. A gap left blank stays a gap.</summary>
    /// <returns>How many answers were saved.</returns>
    public static int Apply(NovelProject project, IEnumerable<BibleGap> gaps) {
        List<BibleGap> answered = gaps.Where(static gap => gap.Answer.Trim().Length > 0).ToList();
        foreach (BibleGap gap in answered) {
            gap.Save(gap.Answer.Trim());
        }
        if (answered.Count > 0) {
            project.Bible.Header.Set("Last updated", DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            project.Bible.Log("bible", $"filled in {answered.Count} gap{(answered.Count == 1 ? "" : "s")}");
        }
        return answered.Count;
    }

    private static bool IsEmpty(string value) {
        return (value.Trim().Length == 0) || ForgeTags.IsPlaceholder(value);
    }
}

// =========================================================================
// Lore: one entry
// =========================================================================

/// <summary>The Lore step: adds one entry, or updates one, and nothing else.</summary>
public static class LoreStep {
    /// <summary>The entry with this name or ID, or a new one of the given kind with the standard fields. A new one is not added to the project yet.</summary>
    public static (StoryEntity Entity, bool IsNew) FindOrCreate(NovelProject project, EntityKind kind, string name) {
        StoryEntity? existing = project.Entities.FirstOrDefault(entity => ForgeContext.IsCalled(entity, name));
        return existing is not null ? (existing, false) : (StoryEntity.CreateWithDefaults(kind, name.Trim()), true);
    }

    /// <summary>
    /// Reads fields written the Novel Forge way (<c>- **Role:** value</c>) from an AI reply, and lists what they would
    /// change in the entry. A field the entry already has a different value for is not ticked: the writer decides.
    /// </summary>
    public static IReadOnlyList<ForgeChange> Propose(StoryEntity entity, string reply) {
        List<ForgeChange> changes = [];
        List<KeyValuePair<string, string>> fields = Import.ForgeMarkdown.Fields(Import.ForgeMarkdown.Lines(reply), out _);
        foreach ((string key, string value) in fields.Where(static field => field.Value.Trim().Length > 0)) {
            string label = key.Trim().TrimEnd(':');
            string after = value.Trim();
            bool isHook = ForgeFields.Matches(label, "One-line hook") || ForgeFields.Matches(label, "Hook") || ForgeFields.Matches(label, "Summary");
            string before = isHook ? entity.Summary : entity.GetField(label);
            if (before.Trim() == after) {
                continue;
            }
            bool hasValue = (before.Trim().Length > 0) && !ForgeTags.IsPlaceholder(before);
            changes.Add(new ForgeChange("Entry", entity.Name, isHook ? "One-line hook" : label, before, after, () => {
                if (isHook) {
                    entity.Summary = after;
                }
                else {
                    entity.SetField(label, after);
                }
            }) {
                IsAccepted = !hasValue,
                Note = hasValue ? "The entry already says something else here. Not ticked, so what you wrote is kept." : ""
            });
        }
        return changes;
    }

    /// <summary>Saves the ticked changes, adds the entry if it is new, and notes it in the changelog.</summary>
    public static int Apply(NovelProject project, StoryEntity entity, bool isNew, IEnumerable<ForgeChange> changes) {
        List<ForgeChange> accepted = changes.Where(static change => change.IsAccepted).ToList();
        foreach (ForgeChange change in accepted) {
            change.Apply();
        }
        if (isNew && !project.Entities.Contains(entity)) {
            project.Entities.Add(entity);
        }
        project.Bible.Log("lore", isNew ? $"added {entity.ForgeId}" : $"updated {entity.ForgeId} ({accepted.Count} field{(accepted.Count == 1 ? "" : "s")})");
        return accepted.Count;
    }
}

// =========================================================================
// Outline
// =========================================================================

/// <summary>The Outline step: starts a chapter's beat sheet from where the story stands. It changes the outline only.</summary>
public static class OutlineStep {
    /// <summary>
    /// Makes the outline if the chapter has none, and fills the header fields that are still empty from the previous
    /// chapter's "Ends on", the open threads, the arc beats aimed at this chapter and the chapter's own settings.
    /// A field that already has a value is left alone.
    /// </summary>
    /// <returns>The labels of the fields that were filled.</returns>
    public static IReadOnlyList<string> Start(NovelProject project, Chapter chapter) {
        ChapterOutline outline = chapter.Outline ?? new ChapterOutline();
        foreach (string label in ForgeFields.OutlineHeader.Where(label => outline.Header.Find(label) is null)) {
            outline.Header.Add(new EntityAttribute(label, ""));
        }
        List<string> filled = [];
        void Fill(string label, string value) {
            if ((value.Trim().Length > 0) && ((outline.Header.Get(label).Trim().Length == 0) || ForgeTags.IsPlaceholder(outline.Header.Get(label)))) {
                outline.Header.Set(outline.Header.Find(label)?.Key ?? label, value.Trim());
                filled.Add(label);
            }
        }

        StoryEntity? pointOfView = project.Entities.FirstOrDefault(entity => ForgeContext.IsCalled(entity, chapter.PointOfView));
        Fill("Chapter POV(s)", pointOfView?.ForgeId ?? chapter.PointOfView);
        Fill("Story date / time", chapter.StoryDate);
        Fill("Picks up from", ForgeContext.PreviousEnding(project, chapter));
        Fill("Threads", string.Join(", ", project.PlotThreads.Where(static thread => thread.Status is PlotThreadStatus.Open or PlotThreadStatus.Advanced).Select(static thread => thread.ForgeId)));
        Fill("Arc beats served", string.Join("; ", ForgeContext.ArcBeats(project, chapter).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(static line => line.TrimStart('-', ' '))));
        Fill("Last updated", DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        if (outline.Scenes.Count == 0) {
            OutlineScene scene = new() { Number = 1 };
            foreach (string label in ForgeFields.OutlineScene) {
                scene.Fields.Add(new EntityAttribute(label, ""));
            }
            scene.Fields.Set("POV", pointOfView?.ForgeId ?? chapter.PointOfView.Trim());
            outline.Scenes.Add(scene);
        }
        chapter.Outline ??= outline;
        return filled;
    }
}

// =========================================================================
// Draft
// =========================================================================

/// <summary>The Draft step: prose scene by scene, each between its scene markers. It changes the chapter and the outline's status.</summary>
public static partial class DraftStep {
    /// <summary>An empty chapter laid out for drafting: a pair of markers for each outlined scene, with a scene break between scenes.</summary>
    public static string Skeleton(string chapterId, ChapterOutline outline) {
        StringBuilder text = new();
        foreach (OutlineScene scene in outline.Scenes) {
            if (text.Length > 0) {
                text.Append($"\r\n\r\n{SceneParser.BreakLine}\r\n\r\n");
            }
            text.Append($"<!-- scene:{chapterId}.s{scene.Number} -->\r\n\r\n<!-- /scene:{chapterId}.s{scene.Number} -->");
        }
        return text.ToString();
    }

    /// <summary>Where a scene's prose is in a chapter: between its opening and closing markers. Null when the chapter has no markers for it.</summary>
    public static (int Start, int Length)? SceneRange(string text, string chapterId, int scene) {
        string wanted = $"{chapterId}.s{scene}";
        (int Offset, int Length, string Scene, bool IsClosing)? open = null;
        foreach ((int Offset, int Length, string Scene, bool IsClosing) marker in SceneMarker.Find(text).Where(marker => marker.Scene.Equals(wanted, StringComparison.OrdinalIgnoreCase))) {
            if (!marker.IsClosing) {
                open = marker;
            }
            else if (open is not null) {
                int start = open.Value.Offset + open.Value.Length;
                return (start, marker.Offset - start);
            }
        }
        return null;
    }

    /// <summary>The scene's prose, without the line breaks around it. "" when it is empty or has no markers.</summary>
    public static string SceneText(string text, string chapterId, int scene) {
        return SceneRange(text, chapterId, scene) is (int start, int length) ? text.Substring(start, length).Trim('\r', '\n', ' ', '\t') : "";
    }

    /// <summary>
    /// The chapter with a scene's prose put between its markers. Markers are added at the end (after a scene break)
    /// when the chapter has none for that scene. Everything outside the scene is left exactly as it is.
    /// </summary>
    public static string WithScene(string text, string chapterId, int scene, string prose) {
        string body = $"\r\n{Lines().Replace(prose.Trim('\r', '\n', ' ', '\t'), "\r\n")}\r\n";
        if (SceneRange(text, chapterId, scene) is (int start, int length)) {
            return text[..start] + body + text[(start + length)..];
        }
        string trimmed = text.TrimEnd('\r', '\n', ' ', '\t');
        string lead = trimmed.Length == 0 ? "" : $"{trimmed}\r\n\r\n{SceneParser.BreakLine}\r\n\r\n";
        return $"{lead}<!-- scene:{chapterId}.s{scene} -->{body}<!-- /scene:{chapterId}.s{scene} -->";
    }

    [GeneratedRegex(@"\r\n|\r|\n")]
    private static partial Regex Lines();
}

// =========================================================================
// Audit
// =========================================================================

/// <summary>
/// The Audit step's own checks, which need no AI: the prose against its outline, its scene markers, and the IDs the
/// outline names. It writes an audit report and nothing else.
/// </summary>
public static partial class AuditStep {
    /// <summary>Builds an audit report for a chapter. The chapter, its outline and the bible are read and not changed.</summary>
    public static ChapterAudit Run(NovelProject project, Chapter chapter, string text) {
        ChapterAudit audit = new();
        audit.Header.Set("Audited", DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        audit.Header.Set("Bible state as of", project.Bible.StateAsOf.Length > 0 ? project.Bible.StateAsOf : "not synced yet");
        audit.Header.Set("Style guide", project.StyleGuide is StyleGuide guide ? $"{guide.Name} {guide.Header.Get("Version")}".Trim() : "none");
        string id = chapter.ForgeId;
        string prose = SceneMarker.Mask(text);
        int words = TextStatistics.CountWords(text);
        audit.Header.Set("Words", words.ToString(CultureInfo.InvariantCulture));

        void Add(AuditSeverity severity, string category, string location, string issue, string source, string fix) {
            audit.Findings.Add(new AuditFinding { Number = audit.Findings.Count + 1, Severity = severity, Category = category, Location = location, Issue = issue, Source = source, SuggestedFix = fix });
        }

        // ---- Scene markers ----
        IReadOnlyList<(int Offset, int Length, string Scene, bool IsClosing)> markers = SceneMarker.Find(text);
        HashSet<string> open = new(StringComparer.OrdinalIgnoreCase);
        foreach ((_, _, string scene, bool closing) in markers) {
            if (!scene.StartsWith(id + ".s", StringComparison.OrdinalIgnoreCase)) {
                Add(AuditSeverity.Major, "Formatting", scene, $"A scene marker names {scene}, which is not a scene of {id}.", "Scene markers", $"Rename the marker to a scene of {id}, or run Draft again for that scene.");
            }
            if (!closing && !open.Add(scene)) {
                Add(AuditSeverity.Major, "Formatting", scene, "This scene is opened twice without being closed.", "Scene markers", "Remove the extra opening marker.");
            }
            else if (closing && !open.Remove(scene)) {
                Add(AuditSeverity.Major, "Formatting", scene, "This scene has a closing marker with no opening marker before it.", "Scene markers", "Add the opening marker, or remove the closing one.");
            }
        }
        foreach (string scene in open) {
            Add(AuditSeverity.Major, "Formatting", scene, "This scene is opened and never closed.", "Scene markers", $"Add <!-- /scene:{scene} --> after the scene's last line.");
        }

        // ---- Against the outline ----
        StringBuilder adherence = new();
        if (chapter.Outline is ChapterOutline outline) {
            foreach (OutlineScene scene in outline.Scenes) {
                string location = $"{id}.s{scene.Number}";
                string body = SceneMarker.Mask(DraftStep.SceneText(text, id, scene.Number));
                if (body.Trim().Length == 0) {
                    bool hasMarkers = markers.Count > 0;
                    adherence.Append($"- Scene {scene.Number}{(scene.Title.Length > 0 ? $" ({scene.Title})" : "")}: {(hasMarkers ? "not written" : "cannot be checked: the chapter has no scene markers")}\n");
                    if (hasMarkers && (prose.Trim().Length > 0)) {
                        Add(AuditSeverity.Major, "Outline", location, $"The outline plans scene {scene.Number}{(scene.Title.Length > 0 ? $" ({scene.Title})" : "")}, but the chapter has no prose for it.", "Outline", "Draft the scene, or remove it from the outline.");
                    }
                    continue;
                }
                List<string> missing = [];
                // The viewpoint character is often only "she" or "I" in a scene, so only the others who are meant to be present are looked for.
                HashSet<object?> viewpoint = ForgeLinks.In(project, [scene.Fields.Get("POV")]).Select(static link => link.Target).ToHashSet();
                foreach (StoryEntity entity in ForgeLinks.In(project, [scene.Fields.Get("Present")]).Select(static link => link.Target).OfType<StoryEntity>().Where(entity => !viewpoint.Contains(entity))) {
                    if (!ForgeContext.IsNamedIn(body, entity)) {
                        missing.Add(entity.Name);
                        Add(AuditSeverity.Minor, "Outline", location, $"The outline has {entity.Name} ({entity.ForgeId}) in this scene, but the scene never names them.", "Outline", "Name them in the scene, or take them out of the outline's Present field.");
                    }
                }
                adherence.Append($"- Scene {scene.Number}{(scene.Title.Length > 0 ? $" ({scene.Title})" : "")}: written, {TextStatistics.CountWords(body)} words"
                    + $"{(missing.Count > 0 ? $"; not named: {string.Join(", ", missing)}" : "")}\n");
            }
            foreach (string extra in markers.Where(static marker => !marker.IsClosing).Select(static marker => marker.Scene).Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(scene => SceneRef.TryParse(scene, out SceneRef parsed) && !outline.Scenes.Any(planned => planned.Number == parsed.Scene))) {
                Add(AuditSeverity.Minor, "Outline", extra, "The chapter has this scene, but the outline does not plan it.", "Outline", "Add the scene to the outline, or fold it into a planned one.");
            }
            Match target = Number().Match(outline.Header.Get("Target length").Replace(",", ""));
            if (target.Success && int.TryParse(target.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int wanted) && (wanted > 0) && (words > 0)
                && (Math.Abs(words - wanted) > (wanted * 0.25))) {
                Add(AuditSeverity.Minor, "Pacing", id, $"The chapter is {words} words; the outline's target is {wanted}.", "Outline: Target length", words > wanted ? "Tighten, or raise the target." : "Check whether a beat is missing, or lower the target.");
            }
            foreach (ForgeLink broken in ForgeLinks.In(project, outline.Header.Select(static field => field.Value)
                .Concat(outline.Scenes.SelectMany(static scene => scene.Fields.Select(static field => field.Value)))).Where(static link => link.IsBroken)) {
                Add(AuditSeverity.Minor, "Bible", id, $"The outline names {broken.Id}, and nothing in the project has that ID.", "Outline", "Add the entry with the Lore step, or correct the ID in the outline.");
            }
        }
        else {
            adherence.Append("This chapter has no outline to compare with.\n");
        }
        audit.OutlineAdherence = adherence.ToString().TrimEnd('\n');

        // ---- Order ----
        foreach (string warning in ForgeOrder.StartWarnings(project, chapter)) {
            Add(AuditSeverity.Minor, "Continuity", id, warning, "Sync order", "Sync the earlier chapter, then audit this one again.");
        }
        audit.Verdict = Verdict(audit);
        return audit;
    }

    /// <summary>One line that says how the chapter did: the worst findings first.</summary>
    public static string Verdict(ChapterAudit audit) {
        int critical = audit.Count(AuditSeverity.Critical);
        int major = audit.Count(AuditSeverity.Major);
        int minor = audit.Count(AuditSeverity.Minor);
        return critical > 0 ? $"Needs revision: {critical} critical, {major} major and {minor} minor finding(s)."
            : major > 0 ? $"Revise before syncing: {major} major and {minor} minor finding(s)."
            : minor > 0 ? $"Sound, with {minor} minor finding(s) to look at."
            : "No problems found by the checks that were run.";
    }

    /// <summary>Adds an AI's findings to a report that has the built-in ones, renumbering as it goes. Findings the report already has are skipped.</summary>
    public static int Merge(ChapterAudit audit, ChapterAudit? fromAi) {
        if (fromAi is null) {
            return 0;
        }
        int added = 0;
        foreach (AuditFinding finding in fromAi.Findings.Where(finding => !audit.Findings.Any(existing => existing.Issue.Trim().Equals(finding.Issue.Trim(), StringComparison.OrdinalIgnoreCase)))) {
            finding.Number = audit.Findings.Count + 1;
            audit.Findings.Add(finding);
            added++;
        }
        audit.VoiceProfile = fromAi.VoiceProfile.Length > 0 ? fromAi.VoiceProfile : audit.VoiceProfile;
        audit.StyleMetrics = fromAi.StyleMetrics.Length > 0 ? fromAi.StyleMetrics : audit.StyleMetrics;
        audit.SuggestedRevisions = fromAi.SuggestedRevisions.Length > 0 ? fromAi.SuggestedRevisions : audit.SuggestedRevisions;
        if (fromAi.OutlineAdherence.Length > 0) {
            audit.OutlineAdherence = $"{audit.OutlineAdherence}\n\n{fromAi.OutlineAdherence}".Trim();
        }
        audit.Verdict = Verdict(audit) + (fromAi.Verdict.Trim().Length > 0 ? $" {fromAi.Verdict.Trim()}" : "");
        return added;
    }

    [GeneratedRegex(@"\d+")]
    private static partial Regex Number();
}

// =========================================================================
// Keeping what a step replaces
// =========================================================================

/// <summary>Keeps a copy of an outline, an audit or a style guide before a step replaces it, in the project's Backups folder.</summary>
public static class ForgeArchive {
    /// <summary>Writes the text to <c>Backups/&lt;name&gt;-&lt;date-time&gt;.md</c> beside the project file.</summary>
    /// <returns>The file's path, or null when there is nothing to keep (empty text).</returns>
    /// <exception cref="IOException">The project has not been saved yet, or the file could not be written. The caller must not replace anything then.</exception>
    public static string? Save(NovelProject project, string name, string text) {
        if (text.Trim().Length == 0) {
            return null;
        }
        if (string.IsNullOrEmpty(project.FilePath)) {
            throw new IOException("The project has not been saved yet, so there is nowhere to keep a copy of what would be replaced. Save the project first.");
        }
        string folder = Path.Combine(project.DirectoryPath, ProjectMigration.BackupFolder);
        Directory.CreateDirectory(folder);
        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        string path = Path.Combine(folder, $"{name}-{stamp}.md");
        int counter = 2;
        while (File.Exists(path)) {
            path = Path.Combine(folder, $"{name}-{stamp}-{counter++}.md");
        }
        File.WriteAllText(path, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return path;
    }

    /// <summary>The style guide as one Markdown file, for keeping before it is replaced. "" when the project has none.</summary>
    public static string StyleGuideText(NovelProject project) {
        return ForgeExporter.Build(project, new ForgeExportOptions { WriteSharedStyleGuide = true }).FirstOrDefault(static file => file.Path == Import.ForgeReader.StyleFile)?.Content ?? "";
    }
}

// =========================================================================
// Style
// =========================================================================

/// <summary>The Style step: makes, reads or links a style guide. It changes the style guide only.</summary>
public static class StyleStep {
    /// <summary>An empty guide with the standard header fields and sections.</summary>
    public static StyleGuide CreateEmpty(string name) {
        StyleGuide guide = new();
        foreach (string label in ForgeFields.StyleHeader) {
            guide.Header.Add(new EntityAttribute(label, ""));
        }
        guide.Header.Set("Guide name", name.Trim());
        guide.Header.Set("Version", "1.0");
        guide.Header.Set("Last updated", DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        foreach (StyleSectionInfo info in StyleGuide.StandardSections) {
            guide.Sections.Add(new StyleSection { Number = info.Number, Title = info.Title });
        }
        return guide;
    }

    /// <summary>Reads a style guide from a style-guide.md file or a style-guide folder. Null when there is none there.</summary>
    /// <param name="shared">True to keep the guide where it is and point the project at it; false to copy it into the project.</param>
    public static StyleGuide? Read(string path, bool shared) {
        StyleGuide? guide = Import.ForgeReader.Read(path).StyleGuide;
        if (guide is not null) {
            guide.ExternalPath = shared ? Path.GetFullPath(path) : "";
        }
        return guide;
    }

    /// <summary>Reads a style guide from Markdown text (an AI reply, or pasted text). Null when no rule or section could be read.</summary>
    public static StyleGuide? Parse(string text) {
        StyleGuide? guide = Import.ForgeReader.ReadText(text, Import.ForgeReader.StyleFile).StyleGuide;
        return (guide is null) || (guide.Sections.Count == 0) ? null : guide;
    }

    /// <summary>Prose to describe a style from: the start of up to three chapters that have text, about a thousand words each, without scene markers.</summary>
    public static string Sample(NovelProject project, Func<Chapter, string> getText) {
        StringBuilder sample = new();
        foreach (string text in project.Chapters.Select(getText).Where(static text => !string.IsNullOrWhiteSpace(text)).Take(3)) {
            string[] words = SceneMarker.Mask(text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            sample.Append(string.Join(' ', words.Take(1000)).Trim()).Append("\n\n");
        }
        return sample.ToString().Trim();
    }
}