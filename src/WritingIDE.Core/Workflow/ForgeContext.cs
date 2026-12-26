using System.Text;
using System.Text.RegularExpressions;

using WritingIDE.Core.Analysis;
using WritingIDE.Core.Model;

namespace WritingIDE.Core.Workflow;

/// <summary>Where a chapter stands among its neighbours, and what to warn about before a step runs on it.</summary>
public static class ForgeOrder {
    /// <summary>The chapters of the chapter's own book, in manuscript order.</summary>
    public static IReadOnlyList<Chapter> BookChapters(NovelProject project, Chapter chapter) {
        return project.GetChapters(project.FindBook(chapter.BookId)).ToList();
    }

    /// <summary>The chapter before this one in its book, or null for the first.</summary>
    public static Chapter? Previous(NovelProject project, Chapter chapter) {
        IReadOnlyList<Chapter> chapters = BookChapters(project, chapter);
        int index = chapters.ToList().IndexOf(chapter);
        return index > 0 ? chapters[index - 1] : null;
    }

    /// <summary>What to say before a chapter is synced: earlier chapters not synced yet, later ones already synced, or this one synced before.</summary>
    public static IReadOnlyList<string> SyncWarnings(NovelProject project, Chapter chapter, Func<Chapter, string>? getText = null) {
        List<string> warnings = [];
        List<Chapter> chapters = BookChapters(project, chapter).ToList();
        int index = chapters.IndexOf(chapter);
        foreach (Chapter earlier in chapters.Take(Math.Max(0, index)).Where(earlier => !earlier.IsSynced && HasText(earlier, getText))) {
            warnings.Add($"{Name(earlier)} comes before this chapter, has prose and is not synced. Syncing out of order leaves its events out of the recap and the state.");
        }
        List<Chapter> later = chapters.Skip(index + 1).Where(static other => other.IsSynced).ToList();
        if (later.Count > 0) {
            warnings.Add($"{Name(later[0])}{(later.Count > 1 ? $" and {later.Count - 1} more after it are" : " is")} already synced. A state value stamped with a later chapter is left as it is unless you tick it.");
        }
        if (chapter.IsSynced) {
            warnings.Add($"{Name(chapter)} was synced before. Syncing it again updates its recap and anything you accept below.");
        }
        return warnings;
    }

    /// <summary>What to say before a chapter is outlined or drafted: the chapter before it has prose that the recap and state do not know about.</summary>
    public static IReadOnlyList<string> StartWarnings(NovelProject project, Chapter chapter, Func<Chapter, string>? getText = null) {
        List<Chapter> chapters = BookChapters(project, chapter).ToList();
        int index = chapters.IndexOf(chapter);
        return chapters.Take(Math.Max(0, index))
            .Where(earlier => !earlier.IsSynced && HasText(earlier, getText))
            .Select(static earlier => $"{Name(earlier)} has prose but is not synced, so the recap and the current state do not include it yet. Sync it first, or this chapter is planned from out-of-date facts.")
            .ToList();
    }

    private static bool HasText(Chapter chapter, Func<Chapter, string>? getText) {
        return !string.IsNullOrWhiteSpace(getText?.Invoke(chapter) ?? chapter.Text);
    }

    internal static string Name(Chapter chapter) {
        return chapter.ForgeId.Length > 0 ? $"{chapter.ForgeId} ({chapter.Title})" : chapter.Title;
    }
}

/// <summary>
/// The part of the project one chapter needs: the entries it names, their current state, the recap up to it, the open
/// threads and the core of the style guide. This is what an AI step is sent, in place of the whole bible.
/// </summary>
public static class ForgeContext {
    /// <summary>
    /// The entries a chapter needs: those its prose mentions, those its outline names by ID, its point-of-view
    /// character, and the world's rules (which bind every chapter).
    /// </summary>
    public static IReadOnlyList<StoryEntity> EntriesFor(NovelProject project, Chapter chapter, string text) {
        HashSet<StoryEntity> needed = [];
        string prose = SceneMarker.Mask(text);
        foreach (StoryEntity entity in project.Entities) {
            if ((entity.Kind == EntityKind.Rule) || ((prose.Trim().Length > 0) && IsNamedIn(prose, entity))) {
                needed.Add(entity);
            }
        }
        IEnumerable<string> planned = chapter.Outline is ChapterOutline outline
            ? outline.Header.Select(static field => field.Value)
                .Concat(outline.Scenes.SelectMany(static scene => scene.Fields.Select(static field => field.Value).Concat(scene.Beats.Select(static beat => beat.Text))))
            : [];
        foreach (ForgeLink link in ForgeLinks.In(project, planned.Append(chapter.PointOfView))) {
            if (link.Target is StoryEntity entity) {
                needed.Add(entity);
            }
        }
        if (chapter.PointOfView.Trim().Length > 0) {
            foreach (StoryEntity entity in project.Entities.Where(entity => IsCalled(entity, chapter.PointOfView))) {
                needed.Add(entity);
            }
        }
        return project.Entities.Where(needed.Contains).ToList();
    }

    /// <summary>
    /// True when prose names an entry the way prose does: by its name or an alias in any case and without a leading
    /// "The", or, for a character, by the first name alone.
    /// </summary>
    public static bool IsNamedIn(string prose, StoryEntity entity) {
        foreach (string name in entity.AllNames) {
            string core = name.StartsWith("The ", StringComparison.OrdinalIgnoreCase) ? name[4..] : name;
            if ((core.Length >= 3) && Regex.IsMatch(prose, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(core)}(?![\p{{L}}\p{{N}}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) {
                return true;
            }
        }
        string first = entity.Name.Trim().Split(' ')[0];
        return (entity.Kind == EntityKind.Character) && (first.Length >= 3) && char.IsUpper(first[0])
            && Regex.IsMatch(prose, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(first)}(?![\p{{L}}\p{{N}}])", RegexOptions.CultureInvariant);
    }

    internal static bool IsCalled(StoryEntity entity, string name) {
        string wanted = name.Trim();
        return (wanted.Length > 0) && (entity.Name.Equals(wanted, StringComparison.OrdinalIgnoreCase) || entity.ForgeId.Equals(wanted, StringComparison.OrdinalIgnoreCase)
            || entity.AliasList.Any(alias => alias.Equals(wanted, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>Entries with their fixed facts and current state, and the relationships among them.</summary>
    public static string Entries(NovelProject project, IReadOnlyList<StoryEntity> entries) {
        StringBuilder text = new();
        foreach (StoryEntity entity in entries) {
            text.Append($"### {entity.ForgeId} \u2014 {entity.Name} ({entity.KindInfo.DisplayName})\n");
            if (entity.Summary.Trim().Length > 0) {
                text.Append($"{entity.Summary.Trim()}\n");
            }
            foreach (EntityAttribute attribute in entity.Attributes.Where(static attribute => !ForgeTags.IsPlaceholder(attribute.Value) && (attribute.Value.Trim().Length > 0))) {
                text.Append($"- {attribute.Key}: {attribute.Value.Trim()}\n");
            }
            if (entity.State.Count > 0) {
                text.Append("Current state:\n");
                foreach (StateValue state in entity.State.Where(static state => state.Value.Trim().Length > 0)) {
                    text.Append($"- {state.Field}: {state.Value.Trim()}{(state.AsOf.Length > 0 ? $" (as of {state.AsOf})" : "")}\n");
                }
            }
            text.Append('\n');
        }
        HashSet<string> ids = entries.Select(static entity => entity.ForgeId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        List<RelationshipState> pairs = project.RelationshipMatrix.Where(pair => ForgeLinks.Ids(pair.Pair).Any(ids.Contains)).ToList();
        if (pairs.Count > 0) {
            text.Append("Relationships now:\n");
            foreach (RelationshipState pair in pairs) {
                text.Append($"- {pair.Pair}: {pair.Status} {pair.Trend}{(pair.LastShift.Length > 0 ? $"; last shift: {pair.LastShift}" : "")}{(pair.AsOf.Length > 0 ? $" (as of {pair.AsOf})" : "")}\n");
            }
            text.Append('\n');
        }
        if (project.WorldState.Count > 0) {
            text.Append("World now:\n");
            foreach (WorldStateValue world in project.WorldState) {
                text.Append($"- {world.Element}: {world.State}{(world.AsOf.Length > 0 ? $" (as of {world.AsOf})" : "")}\n");
            }
        }
        return text.ToString().TrimEnd('\n');
    }

    /// <summary>The recap as far as a chapter: the story so far, the digests, the recent chapters before it and the open flags.</summary>
    public static string Recap(NovelProject project, Chapter chapter) {
        StoryRecap recap = project.Recap;
        StringBuilder text = new();
        if (recap.StorySoFar.Trim().Length > 0) {
            text.Append($"Story so far:\n{recap.StorySoFar.Trim()}\n\n");
        }
        foreach (ArcDigest digest in recap.Digests.Where(static digest => digest.StillLoadBearing.Trim().Length > 0)) {
            text.Append($"{digest.Title} (still matters): {digest.StillLoadBearing.Trim()}\n");
        }
        bool hasId = ChapterRef.TryParse(chapter.ForgeId, out ChapterRef current);
        List<ChapterRecap> recent = recap.RecentChapters
            .Where(other => !hasId || !ChapterRef.TryParse(other.ChapterId, out ChapterRef id) || (id.CompareTo(current) < 0))
            .TakeLast(StoryRecap.DefaultRecentChapters)
            .ToList();
        foreach (ChapterRecap other in recent) {
            text.Append($"\n{other.ChapterId}{(other.Title.Length > 0 ? $" \u2014 {other.Title}" : "")}\n");
            foreach (EntityAttribute field in other.Fields.Where(static field => field.Value.Trim().Length > 0)) {
                text.Append($"- {field.Key}: {field.Value.Trim()}\n");
            }
        }
        if (recap.Flags.Count > 0) {
            text.Append("\nContinuity flags:\n");
            foreach (ContinuityFlag flag in recap.Flags) {
                text.Append($"- {(flag.Chapter.Length > 0 ? $"{flag.Chapter}: " : "")}{flag.Text}\n");
            }
        }
        return text.ToString().Trim('\n');
    }

    /// <summary>How the chapter before this one ends: from its recap, or from its outline when it is not synced yet. "" for a first chapter.</summary>
    public static string PreviousEnding(NovelProject project, Chapter chapter) {
        Chapter? previous = ForgeOrder.Previous(project, chapter);
        if (previous is null) {
            return "";
        }
        string fromRecap = project.Recap.Find(previous.ForgeId)?.EndsOn ?? "";
        return fromRecap.Trim().Length > 0 ? fromRecap.Trim() : previous.Outline?.EndsOn.Trim() ?? "";
    }

    /// <summary>The threads that are still open or moving, as lines.</summary>
    public static string Threads(NovelProject project) {
        StringBuilder text = new();
        foreach (PlotThread thread in project.PlotThreads.Where(static thread => thread.Status is PlotThreadStatus.Open or PlotThreadStatus.Advanced)) {
            text.Append($"- {thread.ForgeId}: {(thread.Description.Length > 0 ? thread.Description : thread.Name)}"
                + $"{(thread.Planted.Length > 0 ? $" (planted {thread.Planted})" : "")}{(thread.PlannedPayoff.Length > 0 ? $"; planned payoff: {thread.PlannedPayoff}" : "")}; {thread.ForgeStatus}\n");
        }
        return text.ToString().TrimEnd('\n');
    }

    /// <summary>The arc beats aimed at a chapter, and the next ones that are not done.</summary>
    public static string ArcBeats(NovelProject project, Chapter chapter) {
        StringBuilder text = new();
        IEnumerable<(string Id, IEnumerable<Beat> Beats)> arcs = project.Arcs.Select(static arc => (arc.ForgeId, (IEnumerable<Beat>)arc.Beats));
        if (project.BeatSheet is BeatSheet sheet) {
            arcs = arcs.Prepend((sheet.ForgeId, sheet.Beats));
        }
        foreach ((string id, IEnumerable<Beat> beats) in arcs) {
            foreach (Beat beat in beats.Where(beat => beat.TargetChapter.Equals(chapter.ForgeId, StringComparison.OrdinalIgnoreCase) || (beat.ChapterId == chapter.Id))) {
                text.Append($"- {id}: {beat.Name}{(beat.Notes.Length > 0 ? $" \u2014 {beat.Notes}" : beat.Description.Length > 0 ? $" \u2014 {beat.Description}" : "")}{(beat.Status.Length > 0 ? $" ({beat.Status})" : "")}\n");
            }
        }
        return text.ToString().TrimEnd('\n');
    }

    /// <summary>
    /// The core of the style guide: the sections that hold numbered rules, and the Do / Don't sheet. Reference passages
    /// and other reference material are left out.
    /// </summary>
    public static string CoreStyle(StyleGuide? guide) {
        if (guide is null) {
            return "";
        }
        StringBuilder text = new();
        foreach (StyleSection section in guide.Sections.Where(static section => (section.Rules.Count > 0) || (section.Number == 10) || (section.Info?.HasRules == true))) {
            if ((section.Rules.Count == 0) && (section.Body.Trim().Length == 0)) {
                continue;
            }
            text.Append($"{section.Number}. {section.Title}\n");
            foreach (StyleRule rule in section.Rules) {
                text.Append($"- {rule.Id} {rule.Text.Trim()}\n");
            }
            if (section.Body.Trim().Length > 0) {
                text.Append($"{section.Body.Trim()}\n");
            }
            text.Append('\n');
        }
        return text.ToString().TrimEnd('\n');
    }

    /// <summary>Everything one chapter needs, under plain headings. A part with nothing in it is left out.</summary>
    public static string Build(NovelProject project, Chapter chapter, string text, bool withStyle = true, bool withRecap = true) {
        StringBuilder result = new();
        void Add(string heading, string body) {
            if (body.Trim().Length > 0) {
                result.Append($"## {heading}\n{body.Trim()}\n\n");
            }
        }

        Add("Premise", string.Join("\n", project.Bible.Premise.Where(static field => field.Value.Trim().Length > 0).Select(static field => $"- {field.Key}: {field.Value.Trim()}")));
        Add("Entries this chapter needs", Entries(project, EntriesFor(project, chapter, text)));
        if (withRecap) {
            Add("Recap so far", Recap(project, chapter));
            Add("The previous chapter ends on", PreviousEnding(project, chapter));
        }
        Add("Open threads", Threads(project));
        Add("Arc beats for this chapter", ArcBeats(project, chapter));
        if (withStyle) {
            Add("Style guide (core rules)", CoreStyle(project.StyleGuide));
        }
        return result.ToString().TrimEnd('\n');
    }
}