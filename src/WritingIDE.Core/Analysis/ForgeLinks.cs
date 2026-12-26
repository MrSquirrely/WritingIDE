using System.Text.RegularExpressions;

using WritingIDE.Core.Model;

namespace WritingIDE.Core.Analysis;

/// <summary>What an ID in the bible, an outline or the recap points at.</summary>
public enum ForgeLinkKind {
    Entry,
    Thread,
    Arc,
    Chapter,
    StyleRule,
    Broken
}

/// <summary>An ID found in a text, and what it names. <see cref="Target"/> is the entry, thread, arc, chapter or rule; null when nothing has the ID.</summary>
public sealed record ForgeLink(string Id, ForgeLinkKind Kind, string Name, object? Target) {
    public bool IsBroken => Kind == ForgeLinkKind.Broken;

    public bool CanOpen => !IsBroken;

    public string Label => IsBroken ? $"{Id} (nothing has this ID)" : Name.Length > 0 ? $"{Id} \u2014 {Name}" : Id;
}

/// <summary>Where a place that mentions an ID lives, so the app can open it.</summary>
public enum ForgePlace {
    Entry,
    Thread,
    Arc,
    Bible,
    State,
    Outline,
    Recap,
    Audit,
    Unsorted
}

/// <summary>One place that mentions an ID: "Wren Ashby (Character)", in which fields, and the object to open.</summary>
public sealed record ForgeMention(ForgePlace Place, string Where, string Fields, object? Target) {
    public string Label => Fields.Length > 0 ? $"{Where}: {Fields}" : Where;
}

/// <summary>
/// The links between the parts of a Novel Forge project: which IDs a text names, what each one points at, and every
/// place that mentions a given ID.
/// </summary>
public static partial class ForgeLinks {
    /// <summary>One piece of text in the project that can hold IDs, and how to change it.</summary>
    private sealed record Slot(ForgePlace Place, string Where, object? Target, string Field, Func<string> Get, Action<string> Set);

    /// <summary>What an ID points at in the project.</summary>
    public static ForgeLink Resolve(NovelProject project, string id) {
        if (project.FindEntityByForgeId(id) is StoryEntity entity) {
            return new ForgeLink(id, ForgeLinkKind.Entry, entity.Name, entity);
        }
        if (project.FindThreadByForgeId(id) is PlotThread thread) {
            return new ForgeLink(id, ForgeLinkKind.Thread, thread.Name, thread);
        }
        if (project.Arcs.FirstOrDefault(arc => arc.ForgeId.Equals(id, StringComparison.OrdinalIgnoreCase)) is PlotArc arc) {
            return new ForgeLink(id, ForgeLinkKind.Arc, arc.Name, arc);
        }
        if (project.BeatSheet is BeatSheet sheet && sheet.ForgeId.Equals(id, StringComparison.OrdinalIgnoreCase)) {
            return new ForgeLink(id, ForgeLinkKind.Arc, sheet.Template, sheet);
        }
        if (project.StyleGuide?.FindRule(id) is StyleRule rule) {
            return new ForgeLink(id, ForgeLinkKind.StyleRule, rule.Text, rule);
        }
        string chapterId = id.Contains(".s", StringComparison.OrdinalIgnoreCase) ? id[..id.IndexOf(".s", StringComparison.OrdinalIgnoreCase)] : id;
        if (ChapterRef.TryParse(chapterId, out _) && project.FindChapter(chapterId) is Chapter chapter) {
            return new ForgeLink(id, ForgeLinkKind.Chapter, chapter.Title, chapter);
        }
        return new ForgeLink(id, ForgeLinkKind.Broken, "", null);
    }

    /// <summary>Every ID in a text, in the order it first appears: entries, threads, arcs, style rules, chapters and scenes.</summary>
    public static IReadOnlyList<string> Ids(string text) {
        List<(int Index, string Id)> found = [];
        foreach (Match match in TokenPattern().Matches(text)) {
            found.Add((match.Index, match.Value));
        }
        return found.OrderBy(static item => item.Index).Select(static item => item.Id).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>The links in some texts, each ID once.</summary>
    public static IReadOnlyList<ForgeLink> In(NovelProject project, IEnumerable<string> texts) {
        return texts.SelectMany(Ids).Distinct(StringComparer.OrdinalIgnoreCase).Select(id => Resolve(project, id)).ToList();
    }

    /// <summary>The links an entry makes: every ID in its fields, its state and its notes, except its own.</summary>
    public static IReadOnlyList<ForgeLink> From(NovelProject project, StoryEntity entity) {
        IEnumerable<string> texts = entity.Attributes.Select(static attribute => attribute.Value)
            .Concat(entity.State.SelectMany(static state => new[] { state.Value, state.AsOf }))
            .Append(entity.Summary)
            .Append(entity.Notes);
        return In(project, texts).Where(link => !link.Id.Equals(entity.ForgeId, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    /// <summary>Every place in the bible, the outlines, the recap and the audits that names an ID.</summary>
    /// <param name="except">A place to leave out: the entry or thread the ID belongs to.</param>
    public static IReadOnlyList<ForgeMention> MentionedIn(NovelProject project, string id, object? except = null) {
        if (id.Length == 0) {
            return [];
        }
        List<ForgeMention> mentions = [];
        foreach (IGrouping<(ForgePlace Place, string Where, object? Target), Slot> group in Slots(project)
            .Where(slot => !ReferenceEquals(slot.Target, except) || (except is null))
            .Where(slot => Ids(slot.Get()).Contains(id, StringComparer.OrdinalIgnoreCase))
            .GroupBy(static slot => (slot.Place, slot.Where, slot.Target))) {
            mentions.Add(new ForgeMention(group.Key.Place, group.Key.Where, string.Join(", ", group.Select(static slot => slot.Field).Where(static field => field.Length > 0).Distinct()), group.Key.Target));
        }
        return mentions;
    }

    /// <summary>Rewrites an ID everywhere it is named, after an entry's ID changed. Returns how many texts changed.</summary>
    public static int ReplaceId(NovelProject project, string oldId, string newId) {
        if ((oldId.Length == 0) || (newId.Length == 0) || oldId.Equals(newId, StringComparison.OrdinalIgnoreCase)) {
            return 0;
        }
        Regex pattern = new($@"(?<![A-Za-z0-9-]){Regex.Escape(oldId)}(?![A-Za-z0-9]|-[A-Za-z0-9])", RegexOptions.IgnoreCase);
        int changed = 0;
        foreach (Slot slot in Slots(project).ToList()) {
            string text = slot.Get();
            string replaced = pattern.Replace(text, newId);
            if (replaced != text) {
                slot.Set(replaced);
                changed++;
            }
        }
        return changed;
    }

    /// <summary>
    /// Gives a legacy Lore entry its real kind and rewrites its old ID wherever the bible, an outline or the recap
    /// names it. Chapter prose is not touched.
    /// </summary>
    /// <returns>The entry under its new kind.</returns>
    public static StoryEntity Reclassify(NovelProject project, StoryEntity entity, EntityKind kind) {
        string oldId = entity.ForgeId;
        StoryEntity moved = project.ReclassifyEntity(entity, kind);
        ReplaceId(project, oldId, moved.ForgeId);
        return moved;
    }

    /// <summary>A guess at what a legacy Lore entry really is, from its category and its name. A term when nothing says otherwise.</summary>
    public static EntityKind SuggestKind(StoryEntity entity) {
        string text = $"{entity.GetField("Category")} {entity.Name}".ToLowerInvariant();
        bool Has(params string[] words) {
            return words.Any(word => text.Contains(word, StringComparison.Ordinal));
        }

        if (Has("magic", "rule", "law", "system", "physics", "limit", "cost")) {
            return EntityKind.Rule;
        }
        if (Has("culture", "custom", "religion", "tradition", "ritual", "festival", "language", "belief", "faith")) {
            return EntityKind.Culture;
        }
        if (Has("history", "war", "battle", "era", "age of", "founding", "treaty")) {
            return EntityKind.Event;
        }
        if (Has("item", "artifact", "artefact", "relic", "weapon", "object")) {
            return EntityKind.Item;
        }
        return EntityKind.Term;
    }

    private static IEnumerable<Slot> Slots(NovelProject project) {
        foreach (StoryEntity entity in project.Entities) {
            string where = $"{entity.Name} ({entity.KindInfo.DisplayName})";
            foreach (EntityAttribute attribute in entity.Attributes) {
                yield return new Slot(ForgePlace.Entry, where, entity, attribute.Key, () => attribute.Value, value => attribute.Value = value);
            }
            foreach (StateValue state in entity.State) {
                yield return new Slot(ForgePlace.Entry, where, entity, $"state: {state.Field}", () => state.Value, value => state.Value = value);
            }
            yield return new Slot(ForgePlace.Entry, where, entity, "Summary", () => entity.Summary, value => entity.Summary = value);
            yield return new Slot(ForgePlace.Entry, where, entity, "Notes", () => entity.Notes, value => entity.Notes = value);
        }
        foreach (PlotThread thread in project.PlotThreads) {
            string where = $"{thread.Name} (thread)";
            yield return new Slot(ForgePlace.Thread, where, thread, "Setup", () => thread.Description, value => thread.Description = value);
            yield return new Slot(ForgePlace.Thread, where, thread, "Planted", () => thread.Planted, value => thread.Planted = value);
            yield return new Slot(ForgePlace.Thread, where, thread, "Planned payoff", () => thread.PlannedPayoff, value => thread.PlannedPayoff = value);
            yield return new Slot(ForgePlace.Thread, where, thread, "Paid off in", () => thread.PaidOffIn, value => thread.PaidOffIn = value);
        }
        IEnumerable<(string Name, object Target, IEnumerable<Beat> Beats)> arcs = project.Arcs.Select(static arc => (arc.Name, (object)arc, (IEnumerable<Beat>)arc.Beats));
        if (project.BeatSheet is BeatSheet sheet) {
            arcs = arcs.Prepend((sheet.Template, sheet, sheet.Beats));
        }
        foreach ((string name, object target, IEnumerable<Beat> beats) in arcs) {
            foreach (Beat beat in beats) {
                yield return new Slot(ForgePlace.Arc, $"{name} (arc)", target, beat.Name, () => $"{beat.Notes} {beat.TargetChapter}", static _ => { });
                yield return new Slot(ForgePlace.Arc, $"{name} (arc)", target, "", () => beat.Notes, value => beat.Notes = value);
                yield return new Slot(ForgePlace.Arc, $"{name} (arc)", target, "", () => beat.Description, value => beat.Description = value);
            }
        }
        foreach ((string section, FieldList fields) in new[] { ("header", project.Bible.Header), ("Premise", project.Bible.Premise), ("Setting", project.Bible.Setting), ("Plot Structure", project.Bible.PlotStructure) }) {
            foreach (EntityAttribute field in fields) {
                yield return new Slot(ForgePlace.Bible, $"Story bible, {section}", project.Bible, field.Key, () => field.Value, value => field.Value = value);
            }
        }
        foreach (RelationshipState pair in project.RelationshipMatrix) {
            yield return new Slot(ForgePlace.State, "Relationship matrix", project.RelationshipMatrix, "", () => pair.Pair, value => pair.Pair = value);
            yield return new Slot(ForgePlace.State, "Relationship matrix", project.RelationshipMatrix, "", () => pair.Status, value => pair.Status = value);
            yield return new Slot(ForgePlace.State, "Relationship matrix", project.RelationshipMatrix, "", () => pair.LastShift, value => pair.LastShift = value);
        }
        foreach (WorldStateValue world in project.WorldState) {
            yield return new Slot(ForgePlace.State, "World state", project.WorldState, world.Element, () => $"{world.Element} {world.State}", static _ => { });
            yield return new Slot(ForgePlace.State, "World state", project.WorldState, "", () => world.Element, value => world.Element = value);
            yield return new Slot(ForgePlace.State, "World state", project.WorldState, "", () => world.State, value => world.State = value);
        }
        foreach (Chapter chapter in project.Chapters) {
            if (chapter.Outline is ChapterOutline outline) {
                string where = $"Outline of {chapter.ForgeId} {chapter.Title}".Trim();
                foreach (EntityAttribute field in outline.Header) {
                    yield return new Slot(ForgePlace.Outline, where, chapter, field.Key, () => field.Value, value => field.Value = value);
                }
                foreach (OutlineScene scene in outline.Scenes) {
                    foreach (EntityAttribute field in scene.Fields) {
                        yield return new Slot(ForgePlace.Outline, where, chapter, $"scene {scene.Number}", () => field.Value, value => field.Value = value);
                    }
                    foreach (OutlineBeat beat in scene.Beats) {
                        yield return new Slot(ForgePlace.Outline, where, chapter, $"scene {scene.Number}", () => beat.Text, value => beat.Text = value);
                    }
                }
                yield return new Slot(ForgePlace.Outline, where, chapter, "Ends on", () => outline.EndsOn, value => outline.EndsOn = value);
                yield return new Slot(ForgePlace.Outline, where, chapter, "Notes for drafting", () => outline.DraftingNotes, value => outline.DraftingNotes = value);
            }
            if (chapter.Audit is ChapterAudit audit) {
                string where = $"Audit of {chapter.ForgeId} {chapter.Title}".Trim();
                foreach (AuditFinding finding in audit.Findings) {
                    yield return new Slot(ForgePlace.Audit, where, chapter, $"finding {finding.Number}", () => $"{finding.Location} {finding.Issue} {finding.Source} {finding.SuggestedFix}", static _ => { });
                }
            }
        }
        StoryRecap recap = project.Recap;
        yield return new Slot(ForgePlace.Recap, "Story recap", recap, "Story so far", () => recap.StorySoFar, value => recap.StorySoFar = value);
        foreach (ArcDigest digest in recap.Digests) {
            yield return new Slot(ForgePlace.Recap, "Story recap", recap, digest.Title, () => digest.Events, value => digest.Events = value);
            yield return new Slot(ForgePlace.Recap, "Story recap", recap, digest.Title, () => digest.Turns, value => digest.Turns = value);
            yield return new Slot(ForgePlace.Recap, "Story recap", recap, digest.Title, () => digest.StillLoadBearing, value => digest.StillLoadBearing = value);
        }
        foreach (ChapterRecap chapter in recap.Chapters) {
            foreach (EntityAttribute field in chapter.Fields) {
                yield return new Slot(ForgePlace.Recap, "Story recap", recap, chapter.ChapterId, () => field.Value, value => field.Value = value);
            }
        }
        foreach (TimelineRow row in recap.Timeline) {
            yield return new Slot(ForgePlace.Recap, "Story recap", recap, "timeline", () => row.Locations, value => row.Locations = value);
            yield return new Slot(ForgePlace.Recap, "Story recap", recap, "timeline", () => row.PointOfView, value => row.PointOfView = value);
        }
        foreach (ContinuityFlag flag in recap.Flags) {
            yield return new Slot(ForgePlace.Recap, "Story recap", recap, "continuity flags", () => flag.Text, value => flag.Text = value);
        }
        foreach (UnsortedText unsorted in project.Unsorted) {
            yield return new Slot(ForgePlace.Unsorted, $"Unsorted ({unsorted.Source})", unsorted, "", () => unsorted.Text, value => unsorted.Text = value);
        }
    }

    [GeneratedRegex(@"(?<![A-Za-z0-9-])(?:(?:RUL|LOC|CHR|FAC|HIS|CUL|ITM|TRM|ARC|THR)-[a-z0-9]+(?:-[a-z0-9]+)*|S-[A-Z]{2,4}-\d+\b|ch-\d{2}[a-z]?(?:-[a-z]+)?(?:\.s\d{1,3})?)")]
    private static partial Regex TokenPattern();
}