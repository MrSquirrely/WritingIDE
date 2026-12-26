using WritingIDE.Core.Analysis;
using WritingIDE.Core.Model;
using WritingIDE.Core.Persistence;

namespace WritingIDE.Core.Import;

/// <summary>
/// Brings a Novel Forge folder into a project in two steps: <see cref="Plan"/> works out what would happen and changes
/// nothing; <see cref="Apply"/> does what the writer agreed to. Items are matched by ID first. An item whose ID is new
/// but whose name is not is left for the writer to decide: merge, keep both or skip.
/// </summary>
public static class ForgeImporter {
    public const string SnapshotLabel = "Before Novel Forge import";
    public const string BackupLabel = "before-import";

    // =====================================================================
    // Preview
    // =====================================================================

    public static ForgeImportPlan Plan(NovelProject project, ForgeDocument document, ForgeImportOptions? options = null) {
        ForgeImportPlan plan = new() { Document = document, Options = options ?? new ForgeImportOptions() };
        Book? book = plan.Options.Book;

        if (document.Bible is StoryBible bible && !bible.IsEmpty) {
            plan.Items.Add(Whole(ForgeItemKind.Bible, "Story bible", document.Title, project.Bible.IsEmpty,
                Count(bible.Header.Count + bible.Premise.Count + bible.Setting.Count + bible.PlotStructure.Count, "field") + ", " + Count(bible.Changelog.Count, "changelog line")));
        }
        foreach (StoryEntity entity in document.Entities) {
            StoryEntity? byId = entity.ForgeId.Length > 0 ? project.FindEntityByForgeId(entity.ForgeId) : null;
            StoryEntity? byName = byId is null
                ? project.Entities.FirstOrDefault(existing => SameName(existing.Name, entity.Name) && ((existing.Kind == entity.Kind) || (existing.Kind == EntityKind.Lore)))
                : null;
            string detail = byId is not null ? (SameName(byId.Name, entity.Name) ? "" : $"Renames \"{byId.Name}\"")
                : byName is not null ? $"The project has \"{byName.Name}\" as {Describe(byName)}"
                : "";
            if (entity.State.Count > 0) {
                detail = Join(detail, $"state block with {Count(entity.State.Count, "value")}");
            }
            plan.Items.Add(Item(ForgeItemKind.Entry, entity.KindInfo.DisplayName, entity.ForgeId, entity.Name, entity, byId, byName, detail));
        }
        foreach (PlotArc arc in document.Arcs) {
            object? byId = arc.ForgeId.Length == 0 ? null
                : project.Arcs.FirstOrDefault(existing => SameName(existing.ForgeId, arc.ForgeId)) is PlotArc found ? found
                : (project.BeatSheet is BeatSheet sheet) && SameName(sheet.ForgeId, arc.ForgeId) ? sheet
                : null;
            PlotArc? byName = byId is null ? project.Arcs.FirstOrDefault(existing => SameName(existing.Name, arc.Name)) : null;
            plan.Items.Add(Item(ForgeItemKind.Arc, "Arc", arc.ForgeId, arc.Name, arc, byId, byName,
                Join(byName is not null ? $"The project has an arc of this name as {byName.ForgeId}" : "", Count(arc.Beats.Count, "beat"))));
        }
        foreach (PlotThread thread in document.Threads) {
            PlotThread? byId = thread.ForgeId.Length > 0 ? project.FindThreadByForgeId(thread.ForgeId) : null;
            PlotThread? byName = byId is null
                ? project.PlotThreads.FirstOrDefault(existing => SameName(existing.Name, thread.Name) || (ForgeId.Slug(existing.Name) == ForgeId.Slug(thread.Name)))
                : null;
            plan.Items.Add(Item(ForgeItemKind.Thread, "Thread", thread.ForgeId, byId?.Name ?? thread.Name, thread, byId, byName,
                Join(byName is not null ? $"The project has \"{byName.Name}\" as {byName.ForgeId}" : "", thread.ForgeStatus)));
        }
        if ((document.RelationshipMatrix.Count > 0) || (document.WorldState.Count > 0)) {
            plan.Items.Add(Whole(ForgeItemKind.State, "Dynamic state", "Relationship matrix and world state",
                (project.RelationshipMatrix.Count == 0) && (project.WorldState.Count == 0),
                Count(document.RelationshipMatrix.Count, "relationship") + ", " + Count(document.WorldState.Count, "world state row")));
        }
        foreach (ForgeChapter chapter in document.Chapters) {
            List<Chapter> chapters = InBook(project, book);
            Chapter? byId = chapters.FirstOrDefault(existing => SameName(existing.ForgeId, chapter.Id));
            Chapter? byName = (byId is null) && (chapter.Title.Length > 0) ? chapters.FirstOrDefault(existing => SameName(existing.Title, chapter.Title)) : null;
            List<string> parts = [];
            if (byId is not null && (chapter.Title.Length > 0) && !SameName(byId.Title, chapter.Title)) {
                parts.Add($"Retitles \"{byId.Title}\"");
            }
            if (byName is not null) {
                parts.Add($"The project has a chapter of this title as {byName.ForgeId}");
            }
            if (chapter.Text is not null) {
                Chapter? target = byId ?? byName;
                string current = target is null ? "" : CurrentText(plan.Options, target);
                parts.Add(target is null || (current.Trim().Length == 0) ? $"prose, {Count(TextStatistics.CountWords(WithoutMarkers(chapter.Text)), "word")}"
                    : current == chapter.Text ? "prose unchanged"
                    : $"replaces the prose ({Count(TextStatistics.CountWords(WithoutMarkers(chapter.Text)), "word")}); the current text is saved as a snapshot first");
            }
            if (chapter.Outline is not null) {
                parts.Add($"outline, {Count(chapter.Outline.Scenes.Count, "scene")}");
            }
            if (chapter.Audit is not null) {
                parts.Add($"audit, {Count(chapter.Audit.Findings.Count, "finding")}");
            }
            plan.Items.Add(Item(ForgeItemKind.Chapter, "Chapter", chapter.Id, chapter.Title, chapter, byId, byName, string.Join("; ", parts)));
        }
        if (document.Recap is StoryRecap recap && !recap.IsEmpty) {
            plan.Items.Add(Whole(ForgeItemKind.Recap, "Story recap", "Story recap", project.Recap.IsEmpty,
                $"{Count(recap.Chapters.Count, "chapter")}, {Count(recap.Digests.Count, "digest")}, {Count(recap.Timeline.Count, "timeline row")}, {Count(recap.Flags.Count, "continuity flag")}"));
        }
        if (document.StyleGuide is StyleGuide guide) {
            plan.Items.Add(Whole(ForgeItemKind.StyleGuide, "Style guide", guide.Name.Length > 0 ? guide.Name : "Style guide", project.StyleGuide is null,
                Join($"{Count(guide.Rules.Count(), "rule")} in {Count(guide.Sections.Count, "section")}",
                    document.StyleGuidePath.Length > 0 ? $"lives outside the folder, at {document.StyleGuidePath}" : "")));
        }
        if (document.Settings.Length > 0) {
            plan.Items.Add(Whole(ForgeItemKind.Settings, "Settings", ForgeReader.SettingsFile, project.ForgeSettings.Length == 0, "kept as written; the app never edits it"));
        }
        List<UnsortedText> unsorted = document.Unsorted.Where(text => !HasUnsorted(project, text)).ToList();
        if (unsorted.Count > 0) {
            plan.Items.Add(new ForgePlanItem {
                Kind = ForgeItemKind.Unsorted,
                Type = "Unsorted text",
                Name = Count(unsorted.Count, "piece") + " of text the importer had no place for",
                Status = ForgeItemStatus.New,
                Choice = ForgeChoice.Apply,
                Detail = string.Join("; ", unsorted.Select(static text => text.Source).Distinct().Take(4))
            });
        }
        FindBrokenReferences(project, plan);
        return plan;
    }

    private static ForgePlanItem Item(ForgeItemKind kind, string type, string id, string name, object imported, object? byId, object? byName, string detail) {
        ForgeItemStatus status = byId is not null ? ForgeItemStatus.Update : byName is not null ? ForgeItemStatus.NameMatch : ForgeItemStatus.New;
        return new ForgePlanItem {
            Kind = kind,
            Type = type,
            Id = id,
            Name = name,
            Status = status,
            Detail = detail,
            Imported = imported,
            Existing = byId ?? byName,
            // A name match is the writer's call: nothing is chosen for them.
            Choice = status == ForgeItemStatus.NameMatch ? null : ForgeChoice.Apply
        };
    }

    private static ForgePlanItem Whole(ForgeItemKind kind, string type, string name, bool isNew, string detail) {
        return new ForgePlanItem {
            Kind = kind,
            Type = type,
            Name = name,
            Status = isNew ? ForgeItemStatus.New : ForgeItemStatus.Update,
            Detail = detail,
            Choice = ForgeChoice.Apply
        };
    }

    private static void FindBrokenReferences(NovelProject project, ForgeImportPlan plan) {
        ForgeDocument document = plan.Document;
        HashSet<string> known = new(StringComparer.OrdinalIgnoreCase);
        known.UnionWith(document.Entities.Select(static entity => entity.ForgeId));
        known.UnionWith(document.Threads.Select(static thread => thread.ForgeId));
        known.UnionWith(document.Arcs.Select(static arc => arc.ForgeId));
        known.UnionWith(project.Entities.Select(static entity => entity.ForgeId));
        known.UnionWith(project.PlotThreads.Select(static thread => thread.ForgeId));
        known.UnionWith(project.Arcs.Select(static arc => arc.ForgeId));
        known.Add(project.BeatSheet?.ForgeId ?? "");
        StyleGuide? guide = document.StyleGuide ?? project.StyleGuide;
        HashSet<string> rules = new((document.StyleGuide?.Rules ?? []).Concat(project.StyleGuide?.Rules ?? []).Select(static rule => rule.Id), StringComparer.OrdinalIgnoreCase);
        HashSet<(string, string)> seen = [];
        foreach ((string where, string text) in Texts(document)) {
            foreach (string id in ForgeReferences.Ids(text).Where(id => !known.Contains(id))) {
                if (seen.Add((id.ToLowerInvariant(), where))) {
                    plan.BrokenReferences.Add(new ForgeBrokenReference(id, where));
                }
            }
            // A rule ID can only be checked when there is a style guide to check it against.
            foreach (string id in guide is null ? [] : ForgeReferences.RuleIds(text).Where(id => !rules.Contains(id))) {
                if (seen.Add((id.ToLowerInvariant(), where))) {
                    plan.BrokenReferences.Add(new ForgeBrokenReference(id, where));
                }
            }
        }
    }

    /// <summary>Every piece of imported text that can name an ID, with where it is.</summary>
    private static IEnumerable<(string Where, string Text)> Texts(ForgeDocument document) {
        foreach (StoryEntity entity in document.Entities) {
            foreach (EntityAttribute attribute in entity.Attributes) {
                yield return ($"{Label(entity)}, {attribute.Key}", attribute.Value);
            }
            yield return ($"{Label(entity)}, notes", entity.Notes);
            foreach (StateValue state in entity.State) {
                yield return ($"state of {Label(entity)}, {state.Field}", state.Value);
            }
        }
        foreach (RelationshipState pair in document.RelationshipMatrix) {
            yield return ("relationship matrix", $"{pair.Pair} {pair.Status} {pair.LastShift}");
        }
        foreach (WorldStateValue world in document.WorldState) {
            yield return ("world state", $"{world.Element} {world.State}");
        }
        foreach (PlotThread thread in document.Threads) {
            yield return ($"thread {thread.ForgeId}", $"{thread.Description} {thread.PlannedPayoff}");
        }
        foreach (PlotArc arc in document.Arcs) {
            yield return ($"arc {arc.ForgeId}", string.Join(" ", arc.Beats.Select(static beat => beat.Notes)));
        }
        foreach (FieldList fields in new[] { document.Bible?.Premise, document.Bible?.Setting, document.Bible?.PlotStructure }.OfType<FieldList>()) {
            foreach (EntityAttribute field in fields) {
                yield return ($"story bible, {field.Key}", field.Value);
            }
        }
        foreach (ForgeChapter chapter in document.Chapters) {
            if (chapter.Outline is ChapterOutline outline) {
                foreach (EntityAttribute field in outline.Header) {
                    yield return ($"outline of {chapter.Id}, {field.Key}", field.Value);
                }
                foreach (OutlineScene scene in outline.Scenes) {
                    yield return ($"outline of {chapter.Id}, scene {scene.Number}",
                        string.Join(" ", scene.Fields.Select(static field => field.Value).Concat(scene.Beats.Select(static beat => beat.Text))));
                }
            }
            if (chapter.Audit is ChapterAudit audit) {
                foreach (AuditFinding finding in audit.Findings) {
                    yield return ($"audit of {chapter.Id}, finding {finding.Number}", $"{finding.Issue} {finding.Source} {finding.SuggestedFix}");
                }
            }
        }
        if (document.Recap is StoryRecap recap) {
            foreach (ChapterRecap chapter in recap.Chapters) {
                foreach (EntityAttribute field in chapter.Fields) {
                    yield return ($"recap of {chapter.ChapterId}, {field.Key}", field.Value);
                }
            }
            foreach (TimelineRow row in recap.Timeline) {
                yield return ($"timeline, {row.Chapter}", $"{row.Locations} {row.PointOfView}");
            }
            foreach (ArcDigest digest in recap.Digests) {
                yield return ($"digest {digest.Title}", $"{digest.Events} {digest.Turns} {digest.StillLoadBearing}");
            }
        }
    }

    // =====================================================================
    // Apply
    // =====================================================================

    /// <summary>
    /// Does what the plan says. Before the first thing is changed, the saved project is zipped into Backups/ when the
    /// import updates anything, and a chapter's current text is saved as a snapshot before new prose replaces it. If
    /// the backup cannot be made, nothing is imported.
    /// </summary>
    public static ForgeImportSummary Apply(NovelProject project, ForgeImportPlan plan) {
        if (!plan.IsReady) {
            throw new InvalidOperationException("Every item with a matching name needs a choice before the import can run.");
        }
        ForgeDocument document = plan.Document;
        ForgeImportOptions options = plan.Options;
        bool updates = plan.Items.Any(static item => (item.Choice == ForgeChoice.Apply) && (item.Status != ForgeItemStatus.New));
        string? backup = updates && File.Exists(project.FilePath) ? ProjectMigration.BackUp(project.FilePath, BackupLabel) : null;

        int added = 0;
        int updated = 0;
        int snapshots = 0;
        List<Chapter> touched = [];
        List<StoryEntity> entities = [];
        int unsorted = 0;
        // Chapters keep the IDs the files gave them: nothing is renumbered while they are put in place.
        bool wasLoading = project.IsLoading;
        project.IsLoading = true;
        try {
            foreach (ForgePlanItem item in plan.Items.Where(static item => item.Choice != ForgeChoice.Skip)) {
                bool merge = (item.Choice == ForgeChoice.Apply) && (item.Existing is not null);
                switch (item.Kind) {
                    case ForgeItemKind.Bible:
                        Merge(project.Bible, document.Bible!);
                        if ((project.Genre.Length == 0) && (ForgeTags.Strip(document.Bible!.Header.Get("Genre / Subgenre")).Length > 0)) {
                            project.Genre = ForgeTags.Strip(document.Bible.Header.Get("Genre / Subgenre"));
                        }
                        if ((project.Synopsis.Length == 0) && (ForgeTags.Strip(document.Bible!.Premise.Get("Logline")).Length > 0)) {
                            project.Synopsis = ForgeTags.Strip(document.Bible.Premise.Get("Logline"));
                        }
                        break;
                    case ForgeItemKind.Entry:
                        entities.Add(merge ? Merge(project, (StoryEntity)item.Existing!, (StoryEntity)item.Imported!, item.Status) : Add(project, (StoryEntity)item.Imported!));
                        break;
                    case ForgeItemKind.Arc when merge:
                        Merge(project, item.Existing!, (PlotArc)item.Imported!);
                        break;
                    case ForgeItemKind.Arc:
                        project.Arcs.Add((PlotArc)item.Imported!);
                        break;
                    case ForgeItemKind.Thread when merge:
                        Merge(project, (PlotThread)item.Existing!, (PlotThread)item.Imported!);
                        break;
                    case ForgeItemKind.Thread:
                        project.PlotThreads.Add((PlotThread)item.Imported!);
                        break;
                    case ForgeItemKind.State:
                        MergeState(project, document);
                        break;
                    case ForgeItemKind.Chapter:
                        touched.Add(merge
                            ? Merge(project, options, (Chapter)item.Existing!, (ForgeChapter)item.Imported!, ref snapshots)
                            : Add(project, options.Book, (ForgeChapter)item.Imported!));
                        break;
                    case ForgeItemKind.Recap:
                        Merge(project.Recap, document.Recap!);
                        break;
                    case ForgeItemKind.StyleGuide:
                        MergeStyleGuide(project, document, options);
                        break;
                    case ForgeItemKind.Settings:
                        project.ForgeSettings = document.Settings;
                        break;
                    case ForgeItemKind.Unsorted:
                        foreach (UnsortedText text in document.Unsorted.Where(text => !HasUnsorted(project, text))) {
                            project.Unsorted.Add(new UnsortedText(text.Source, text.Text));
                            unsorted++;
                        }
                        break;
                }
                if (item.Kind != ForgeItemKind.Unsorted) {
                    if (merge || (item.Status == ForgeItemStatus.Update)) {
                        updated++;
                    }
                    else {
                        added++;
                    }
                }
            }
            // A chapter the recap covers has been synced.
            if (plan.Items.Any(static item => (item.Kind == ForgeItemKind.Recap) && (item.Choice == ForgeChoice.Apply))) {
                foreach (Chapter chapter in InBook(project, options.Book).Where(chapter => !chapter.IsSynced && IsCovered(project.Recap, chapter.ForgeId))) {
                    chapter.IsSynced = true;
                }
            }
        }
        finally {
            project.IsLoading = wasLoading;
        }
        int links = entities.Sum(entity => Link(project, entity));
        project.MarkDirty();
        return new ForgeImportSummary(added, updated, plan.Items.Count(static item => item.Choice == ForgeChoice.Skip)) {
            Chapters = project.Chapters.Where(touched.Contains).ToList(),
            Snapshots = snapshots,
            Links = links,
            BrokenReferences = plan.BrokenReferences.Count,
            UnsortedTexts = unsorted,
            BackupPath = backup
        };
    }

    // ----- entries -----

    private static StoryEntity Add(NovelProject project, StoryEntity imported) {
        if ((imported.ForgeId.Length > 0) && project.IsForgeIdTaken(imported.ForgeId) && !project.RetiredForgeIds.Contains(imported.ForgeId, StringComparer.OrdinalIgnoreCase)) {
            // Kept beside an item that already has this ID (a thread or an arc): it takes a new one.
            imported.ForgeId = "";
        }
        project.Entities.Add(imported);
        return imported;
    }

    private static StoryEntity Merge(NovelProject project, StoryEntity existing, StoryEntity imported, ForgeItemStatus status) {
        StoryEntity target = existing;
        if (status == ForgeItemStatus.NameMatch) {
            // The files know this entry by the imported ID, so the entry takes it. Its old ID is retired, never reused.
            if ((target.Kind != imported.Kind) && (imported.Kind != EntityKind.Lore)) {
                target = project.ReclassifyEntity(target, imported.Kind);
            }
            if ((imported.ForgeId.Length > 0) && !SameName(target.ForgeId, imported.ForgeId)) {
                string old = target.ForgeId;
                target.ForgeId = imported.ForgeId;
                project.RetiredForgeIds.RemoveAll(id => SameName(id, imported.ForgeId));
                if ((old.Length > 0) && !project.RetiredForgeIds.Contains(old, StringComparer.OrdinalIgnoreCase)) {
                    project.RetiredForgeIds.Add(old);
                }
            }
        }
        if (imported.Name.Length > 0) {
            target.Name = imported.Name;
        }
        if (imported.Aliases.Length > 0) {
            target.Aliases = string.Join(", ", target.AliasList.Concat(imported.AliasList).Distinct(StringComparer.OrdinalIgnoreCase));
        }
        if (imported.Summary.Length > 0) {
            target.Summary = imported.Summary;
        }
        if (imported.Notes.Length > 0) {
            // The same entry (same ID) takes the file's notes. An entry that only shares a name keeps its own as well.
            target.Notes = (status == ForgeItemStatus.Update) || (target.Notes.Trim().Length == 0) || imported.Notes.Contains(target.Notes.Trim(), StringComparison.Ordinal)
                ? imported.Notes
                : target.Notes.Contains(imported.Notes, StringComparison.Ordinal) ? target.Notes
                : $"{target.Notes.TrimEnd()}\n\n{imported.Notes}";
        }
        foreach (EntityAttribute attribute in imported.Attributes) {
            EntityAttribute? current = target.Attributes.FirstOrDefault(candidate => candidate.Key.Equals(attribute.Key, StringComparison.OrdinalIgnoreCase))
                ?? ForgeFields.Find(target, attribute.Key);
            if (current is null) {
                target.Attributes.Add(new EntityAttribute(attribute.Key, attribute.Value));
            }
            else if ((ForgeTags.Strip(attribute.Value).Length > 0) || (ForgeTags.Strip(current.Value).Length == 0)) {
                // An empty value or a comment placeholder in the file never wipes a value the project has.
                current.Value = attribute.Value;
            }
        }
        foreach (StateValue state in imported.State) {
            target.SetState(state.Field, state.Value, state.AsOf);
        }
        return target;
    }

    /// <summary>
    /// Turns the IDs in an entry's fields into relationships, which is what the relationship graph and the editor's
    /// links are drawn from. "Key relationships" gives each link the words written after the ID; any other field
    /// gives its own name.
    /// </summary>
    private static int Link(NovelProject project, StoryEntity entity) {
        int links = 0;
        foreach (EntityAttribute attribute in entity.Attributes) {
            bool isRelationships = ForgeFields.Matches(attribute.Key, "Key relationships");
            foreach (string part in isRelationships ? attribute.Value.Split([';', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) : [attribute.Value]) {
                foreach (string id in ForgeReferences.Ids(part).Distinct(StringComparer.OrdinalIgnoreCase)) {
                    StoryEntity? target = project.FindEntityByForgeId(id);
                    if ((target is null) || (target.Id == entity.Id)) {
                        continue;
                    }
                    string label = isRelationships ? part.Replace(id, "", StringComparison.OrdinalIgnoreCase).Trim(' ', '\u2014', '\u2013', '-', ':', ',', '.') : attribute.Key;
                    label = label.Length > 0 ? label : attribute.Key;
                    if (!entity.Relationships.Any(existing => (existing.TargetId == target.Id) && existing.Label.Equals(label, StringComparison.OrdinalIgnoreCase))) {
                        entity.Relationships.Add(new EntityRelationship(target.Id, label));
                        links++;
                    }
                }
            }
        }
        return links;
    }

    // ----- threads and arcs -----

    private static void Merge(NovelProject project, PlotThread existing, PlotThread imported) {
        TakeId(project, existing.ForgeId, imported.ForgeId, id => existing.ForgeId = id);
        if (imported.Description.Length > 0) {
            existing.Description = imported.Description;
        }
        if (imported.Planted.Length > 0) {
            existing.Planted = imported.Planted;
        }
        if (imported.PlannedPayoff.Length > 0) {
            existing.PlannedPayoff = imported.PlannedPayoff;
        }
        existing.Status = imported.Status;
        existing.PaidOffIn = imported.PaidOffIn;
    }

    private static void Merge(NovelProject project, object existing, PlotArc imported) {
        System.Collections.ObjectModel.ObservableCollection<Beat> beats;
        if (existing is PlotArc arc) {
            TakeId(project, arc.ForgeId, imported.ForgeId, id => arc.ForgeId = id);
            arc.Name = imported.Name.Length > 0 ? imported.Name : arc.Name;
            beats = arc.Beats;
        }
        else {
            beats = ((BeatSheet)existing).Beats;
        }
        foreach (Beat beat in imported.Beats) {
            Beat? current = beats.FirstOrDefault(candidate => SameName(candidate.Name, beat.Name));
            if (current is null) {
                beats.Add(beat);
            }
            else {
                current.TargetChapter = beat.TargetChapter;
                current.Notes = beat.Notes.Length > 0 ? beat.Notes : current.Notes;
                current.Status = beat.Status;
            }
        }
        project.MarkDirty();
    }

    /// <summary>A merged item takes the imported ID; the one it had is retired.</summary>
    private static void TakeId(NovelProject project, string current, string imported, Action<string> set) {
        if ((imported.Length == 0) || SameName(current, imported)) {
            return;
        }
        set(imported);
        project.RetiredForgeIds.RemoveAll(id => SameName(id, imported));
        if ((current.Length > 0) && !project.RetiredForgeIds.Contains(current, StringComparer.OrdinalIgnoreCase)) {
            project.RetiredForgeIds.Add(current);
        }
    }

    // ----- bible, state, recap, style guide -----

    private static void Merge(StoryBible target, StoryBible imported) {
        Merge(target.Header, imported.Header);
        Merge(target.Premise, imported.Premise);
        Merge(target.Setting, imported.Setting);
        Merge(target.PlotStructure, imported.PlotStructure);
        foreach (ChangelogEntry entry in imported.Changelog.Where(entry => !target.Changelog.Contains(entry))) {
            target.Changelog.Add(entry);
        }
    }

    private static void Merge(FieldList target, FieldList imported) {
        foreach (EntityAttribute field in imported) {
            EntityAttribute? current = target.FirstOrDefault(candidate => candidate.Key.Equals(field.Key, StringComparison.OrdinalIgnoreCase));
            if (current is null) {
                target.Add(new EntityAttribute(field.Key, field.Value));
            }
            else if ((ForgeTags.Strip(field.Value).Length > 0) || (ForgeTags.Strip(current.Value).Length == 0)) {
                current.Value = field.Value;
            }
        }
    }

    private static void MergeState(NovelProject project, ForgeDocument document) {
        foreach (RelationshipState pair in document.RelationshipMatrix) {
            RelationshipState? current = project.RelationshipMatrix.FirstOrDefault(existing => SamePair(existing.Pair, pair.Pair));
            if (current is null) {
                project.RelationshipMatrix.Add(pair);
            }
            else {
                (current.Pair, current.Status, current.Trend, current.LastShift, current.AsOf) = (pair.Pair, pair.Status, pair.Trend, pair.LastShift, pair.AsOf);
            }
        }
        foreach (WorldStateValue world in document.WorldState) {
            WorldStateValue? current = project.WorldState.FirstOrDefault(existing => SameName(existing.Element, world.Element));
            if (current is null) {
                project.WorldState.Add(world);
            }
            else {
                (current.State, current.AsOf) = (world.State, world.AsOf);
            }
        }
    }

    private static void Merge(StoryRecap target, StoryRecap imported) {
        Merge(target.Header, imported.Header);
        if (imported.StorySoFar.Length > 0) {
            target.StorySoFar = imported.StorySoFar;
        }
        foreach (ArcDigest digest in imported.Digests) {
            ArcDigest? current = target.Digests.FirstOrDefault(existing => SameName(existing.Title, digest.Title));
            if (current is null) {
                target.Digests.Add(digest);
            }
            else {
                (current.Events, current.Turns, current.StillLoadBearing) = (digest.Events, digest.Turns, digest.StillLoadBearing);
            }
        }
        foreach (ChapterRecap chapter in imported.Chapters) {
            ChapterRecap? current = target.Find(chapter.ChapterId);
            if (current is null) {
                int index = target.Chapters.TakeWhile(existing => Compare(existing.ChapterId, chapter.ChapterId) < 0).Count();
                target.Chapters.Insert(index, chapter);
            }
            else {
                current.Title = chapter.Title.Length > 0 ? chapter.Title : current.Title;
                current.FoldedInto = chapter.FoldedInto;
                Merge(current.Fields, chapter.Fields);
            }
        }
        foreach (TimelineRow row in imported.Timeline) {
            TimelineRow? current = target.Timeline.FirstOrDefault(existing => SameName(existing.Chapter, row.Chapter));
            if (current is null) {
                int index = target.Timeline.TakeWhile(existing => Compare(existing.Chapter, row.Chapter) < 0).Count();
                target.Timeline.Insert(index, row);
            }
            else {
                (current.StoryDate, current.Elapsed, current.Locations, current.PointOfView) = (row.StoryDate, row.Elapsed, row.Locations, row.PointOfView);
            }
        }
        foreach (ContinuityFlag flag in imported.Flags.Where(flag => !target.Flags.Any(existing => SameName(existing.Chapter, flag.Chapter) && (existing.Text == flag.Text)))) {
            target.Flags.Add(flag);
        }
        target.Unsorted = Append(target.Unsorted, imported.Unsorted);
    }

    private static void MergeStyleGuide(NovelProject project, ForgeDocument document, ForgeImportOptions options) {
        StyleGuide imported = document.StyleGuide!;
        string path = !options.LinkStyleGuide ? ""
            : document.StyleGuidePath.Length > 0 ? document.StyleGuidePath
            : document.SourcePath;
        if (project.StyleGuide is not StyleGuide target) {
            imported.ExternalPath = path;
            project.StyleGuide = imported;
            return;
        }
        Merge(target.Header, imported.Header);
        foreach (StyleSection section in imported.Sections) {
            StyleSection? current = target.Sections.FirstOrDefault(existing => existing.Number == section.Number);
            if (current is null) {
                target.Sections.Insert(target.Sections.TakeWhile(existing => existing.Number < section.Number).Count(), section);
                continue;
            }
            current.Title = section.Title.Length > 0 ? section.Title : current.Title;
            current.Body = section.Body.Length > 0 ? section.Body : current.Body;
            foreach (StyleRule rule in section.Rules) {
                StyleRule? existing = current.Rules.FirstOrDefault(candidate => SameName(candidate.Id, rule.Id));
                if (existing is null) {
                    current.Rules.Add(rule);
                }
                else {
                    existing.Text = rule.Text;
                }
            }
        }
        target.Unsorted = Append(target.Unsorted, imported.Unsorted);
        if (options.LinkStyleGuide) {
            target.ExternalPath = path;
        }
    }

    // ----- chapters -----

    private static Chapter Add(NovelProject project, Book? book, ForgeChapter imported) {
        _ = ChapterRef.TryParse(imported.Id, out ChapterRef id);
        string text = imported.Text ?? "";
        Chapter chapter = new(imported.Title.Length > 0 ? imported.Title : DefaultTitle(id)) {
            ForgeId = imported.Id,
            BookId = project.IsSeries ? book?.Id : null,
            Text = text,
            Status = text.Trim().Length > 0 ? ChapterStatus.Draft : ChapterStatus.Outline,
            Outline = imported.Outline,
            Audit = imported.Audit
        };
        // It goes where its ID says: before the first chapter of the book with a later ID.
        List<Chapter> chapters = InBook(project, book);
        Chapter? next = chapters.FirstOrDefault(existing => ChapterRef.TryParse(existing.ForgeId, out ChapterRef other) && (other.CompareTo(id) > 0));
        int index = next is not null ? project.Chapters.IndexOf(next)
            : chapters.Count > 0 ? project.Chapters.IndexOf(chapters[^1]) + 1
            : project.Chapters.Count;
        project.Chapters.Insert(index, chapter);
        return chapter;
    }

    private static Chapter Merge(NovelProject project, ForgeImportOptions options, Chapter existing, ForgeChapter imported, ref int snapshots) {
        existing.ForgeId = imported.Id;
        if (imported.Title.Length > 0) {
            existing.Title = imported.Title;
        }
        if (imported.Outline is not null) {
            existing.Outline = imported.Outline;
        }
        if (imported.Audit is not null) {
            existing.Audit = imported.Audit;
        }
        string current = CurrentText(options, existing);
        if ((imported.Text is not null) && (imported.Text != current)) {
            // The text about to be replaced is kept: it can be brought back from the chapter's snapshots.
            if ((current.Trim().Length > 0) && (project.DirectoryPath.Length > 0) && (SnapshotStore.Take(project.DirectoryPath, existing, current, SnapshotLabel) is not null)) {
                snapshots++;
            }
            if (options.SetChapterText is null) {
                existing.Text = imported.Text;
            }
            else {
                options.SetChapterText(existing, imported.Text);
            }
            if ((existing.Status == ChapterStatus.Outline) && (imported.Text.Trim().Length > 0)) {
                existing.Status = ChapterStatus.Draft;
            }
        }
        return existing;
    }

    private static string CurrentText(ForgeImportOptions options, Chapter chapter) {
        return options.GetChapterText?.Invoke(chapter) ?? chapter.Text;
    }

    private static string DefaultTitle(ChapterRef id) {
        return id.Label.Length > 0 ? ForgeReader.Humanize(id.Label) : $"Chapter {id.Number}";
    }

    private static List<Chapter> InBook(NovelProject project, Book? book) {
        return project.IsSeries && (book is not null) ? project.GetChapters(book).ToList() : project.Chapters.ToList();
    }

    /// <summary>True when the recap has the chapter, or its last synced chapter is this one or a later one.</summary>
    private static bool IsCovered(StoryRecap recap, string chapterId) {
        if (!ChapterRef.TryParse(chapterId, out ChapterRef id)) {
            return false;
        }
        return (recap.Find(id.ToString()) is not null)
            || (ChapterRef.TryParse(recap.LastSyncedChapter, out ChapterRef last) && (id.CompareTo(last) <= 0));
    }

    // ----- small helpers -----

    /// <summary>Chapter text as a word count sees it: scene markers are not prose.</summary>
    public static string WithoutMarkers(string text) {
        return ForgeReader.SceneMarker().Replace(text, "");
    }

    private static bool HasUnsorted(NovelProject project, UnsortedText text) {
        return project.Unsorted.Any(existing => (existing.Source == text.Source) && (existing.Text == text.Text));
    }

    private static string Append(string current, string added) {
        return (added.Length == 0) || current.Contains(added, StringComparison.Ordinal) ? current
            : current.Length == 0 ? added
            : $"{current}\n\n{added}";
    }

    private static int Compare(string left, string right) {
        return ChapterRef.TryParse(left, out ChapterRef first) && ChapterRef.TryParse(right, out ChapterRef second)
            ? first.CompareTo(second)
            : string.Compare(left, right, StringComparison.OrdinalIgnoreCase);
    }

    private static bool SameName(string left, string right) {
        return (left.Trim().Length > 0) && left.Trim().Equals(right.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static bool SamePair(string left, string right) {
        HashSet<string> first = new(ForgeReferences.Ids(left), StringComparer.OrdinalIgnoreCase);
        return first.Count == 2 ? first.SetEquals(ForgeReferences.Ids(right)) : SameName(left, right);
    }

    private static string Label(StoryEntity entity) {
        return entity.ForgeId.Length > 0 ? entity.ForgeId : entity.Name;
    }

    private static string Describe(StoryEntity entity) {
        return entity.ForgeId.Length > 0 ? entity.ForgeId : $"a {entity.KindInfo.DisplayName.ToLowerInvariant()}";
    }

    private static string Count(int count, string noun) {
        return count == 1 ? $"1 {noun}" : $"{count} {(noun.EndsWith('y') ? noun[..^1] + "ies" : noun + "s")}";
    }

    private static string Join(string first, string second) {
        return first.Length == 0 ? second : second.Length == 0 ? first : $"{first}; {second}";
    }
}