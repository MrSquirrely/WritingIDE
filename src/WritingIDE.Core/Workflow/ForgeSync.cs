using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

using WritingIDE.Core.Analysis;
using WritingIDE.Core.Model;

namespace WritingIDE.Core.Workflow;

/// <summary>A change of an entry's current state that a chapter caused: who, which state, and what it is now.</summary>
public sealed class StateChange : ObservableObject {
    /// <summary>The entry's ID or its name.</summary>
    public string Entry { get; set => SetProperty(ref field, value); } = "";

    public string Field { get; set => SetProperty(ref field, value); } = "";

    public string Value { get; set => SetProperty(ref field, value); } = "";
}

/// <summary>What a chapter did to a thread. <see cref="Thread"/> is its ID or name; for a new thread it is the setup.</summary>
public sealed class ThreadChange : ObservableObject {
    public static IReadOnlyList<string> Statuses { get; } = ["open", "advanced", "paid off", "abandoned"];

    public string Thread { get; set => SetProperty(ref field, value); } = "";

    public string Status { get; set => SetProperty(ref field, value); } = "open";
}

/// <summary>An arc beat the chapter reached, and its status now ("done", "started").</summary>
public sealed class BeatChange : ObservableObject {
    public string Beat { get; set => SetProperty(ref field, value); } = "";

    public string Status { get; set => SetProperty(ref field, value); } = "done";
}

/// <summary>A name the chapter introduced that the bible has no entry for. It becomes a stub entry to fill in later.</summary>
public sealed class NewName : ObservableObject {
    public string Name { get; set => SetProperty(ref field, value); } = "";

    /// <summary>The kind's display name: Character, Place, Item...</summary>
    public string Kind { get; set => SetProperty(ref field, value); } = "Character";

    public string Hook { get; set => SetProperty(ref field, value); } = "";
}

/// <summary>
/// What happened in one finished chapter, as the writer (or an AI reading the prose) records it. Nothing here touches
/// the project; <see cref="ForgeSync.Propose"/> turns it into changes to approve.
/// </summary>
public sealed class SyncDraft {
    /// <summary>The chapter's recap: POV, when and where, summary, threads, what it ends on.</summary>
    public FieldList Recap { get; } = [];

    public TimelineRow Timeline { get; } = new();

    public ObservableCollection<StateChange> States { get; } = [];

    public ObservableCollection<RelationshipState> Relationships { get; } = [];

    public ObservableCollection<WorldStateValue> World { get; } = [];

    public ObservableCollection<ThreadChange> Threads { get; } = [];

    public ObservableCollection<BeatChange> Beats { get; } = [];

    public ObservableCollection<NewName> NewNames { get; } = [];

    public ObservableCollection<ContinuityFlag> Flags { get; } = [];

    /// <summary>The running summary of the whole story, including this chapter.</summary>
    public string StorySoFar { get; set; } = "";

    /// <summary>Places where the prose contradicts a fixed fact of the bible. Reported, never applied.</summary>
    public List<string> Conflicts { get; } = [];
}

/// <summary>One change a step proposes. The writer ticks or unticks it before anything is saved.</summary>
public sealed class ForgeChange(string group, string target, string fieldName, string before, string after, Action apply) : ObservableObject {
    /// <summary>Recap, Timeline, State, Relationship, World, Thread, Arc, New entry or Flag.</summary>
    public string Group { get; } = group;

    public string Target { get; } = target;

    public string Field { get; } = fieldName;

    public string Before { get; } = before;

    public string After { get; } = after;

    public bool IsAccepted { get; set => SetProperty(ref field, value); } = true;

    /// <summary>Why the change is not ticked to begin with, or "".</summary>
    public string Note { get; init; } = "";

    internal Action Apply { get; } = apply;
}

/// <summary>What syncing a chapter would change, for approval.</summary>
public sealed class SyncProposal(Chapter chapter) {
    public Chapter Chapter { get; } = chapter;

    public List<ForgeChange> Changes { get; } = [];

    /// <summary>The prose against a fixed fact. Sync never edits a fixed fact; the writer fixes the prose or the entry.</summary>
    public List<string> Conflicts { get; } = [];

    /// <summary>Rows of the record that could not be placed, and out-of-order notes.</summary>
    public List<string> Warnings { get; } = [];
}

/// <summary>
/// The Sync step: records what happened in a finished chapter in the recap, the dynamic state, the open threads and
/// the arc status, and adds stub entries for new names. It never changes a fixed fact, an outline or the prose.
/// </summary>
public static partial class ForgeSync {
    /// <summary>
    /// A record to start from, read from the chapter's prose and what is marked in it: its point of view, its length,
    /// the places it mentions, and the threads that have a marked passage in it. The rest is for the writer to fill in.
    /// </summary>
    public static SyncDraft Prefill(NovelProject project, Chapter chapter, string text) {
        SyncDraft draft = new() { StorySoFar = project.Recap.StorySoFar };
        ChapterRecap? existing = project.Recap.Find(chapter.ForgeId);
        foreach (string label in ForgeFields.RecapChapter) {
            draft.Recap.Add(new EntityAttribute(label, existing?.Fields.Get(label) ?? ""));
        }
        foreach (EntityAttribute extra in existing?.Fields.Where(field => draft.Recap.Find(field.Key) is null) ?? []) {
            draft.Recap.Add(new EntityAttribute(extra.Key, extra.Value));
        }
        string prose = SceneMarker.Mask(text);
        StoryEntity? pointOfView = project.Entities.FirstOrDefault(entity => ForgeContext.IsCalled(entity, chapter.PointOfView));
        string pov = pointOfView?.ForgeId ?? chapter.PointOfView.Trim();
        List<string> places = project.GetEntities(EntityKind.Place).Where(place => ForgeContext.IsNamedIn(prose, place)).Select(static place => place.ForgeId).ToList();
        if (draft.Recap.Get("POV").Length == 0) {
            draft.Recap.Set("POV", pov);
        }
        if ((draft.Recap.Get("When / where").Length == 0) && ((chapter.StoryDate.Length > 0) || (places.Count > 0))) {
            draft.Recap.Set("When / where", string.Join("; ", new[] { chapter.StoryDate.Trim(), string.Join(", ", places) }.Where(static part => part.Length > 0)));
        }
        draft.Recap.Set("Words", TextStatistics.CountWords(text).ToString(CultureInfo.InvariantCulture));

        TimelineRow? row = project.Recap.Timeline.FirstOrDefault(row => row.Chapter.Equals(chapter.ForgeId, StringComparison.OrdinalIgnoreCase));
        draft.Timeline.Chapter = chapter.ForgeId;
        draft.Timeline.StoryDate = row?.StoryDate ?? chapter.StoryDate;
        draft.Timeline.Elapsed = row?.Elapsed ?? "";
        draft.Timeline.Locations = row?.Locations ?? string.Join(", ", places);
        draft.Timeline.PointOfView = row?.PointOfView ?? pov;

        // A passage marked as a thread's setup, development or payoff says what the chapter did to that thread.
        foreach (IGrouping<Guid?, ChapterComment> marked in chapter.Comments.Where(static comment => comment.ThreadId is not null).GroupBy(static comment => comment.ThreadId)) {
            if (project.PlotThreads.FirstOrDefault(thread => thread.Id == marked.Key) is not PlotThread thread) {
                continue;
            }
            string status = marked.Any(static comment => comment.ThreadRole == ThreadRole.Payoff) ? "paid off"
                : marked.Any(static comment => comment.ThreadRole == ThreadRole.Development) ? "advanced" : "open";
            draft.Threads.Add(new ThreadChange { Thread = thread.ForgeId, Status = status });
        }
        if ((draft.Recap.Get("Threads").Length == 0) && (draft.Threads.Count > 0)) {
            draft.Recap.Set("Threads", string.Join(", ", draft.Threads.Select(static change => $"{change.Thread} {change.Status}")));
        }
        foreach (string name in FindNewNames(project, prose)) {
            draft.NewNames.Add(new NewName { Name = name });
        }
        return draft;
    }

    /// <summary>
    /// Names the prose uses that the bible has no entry for: capitalised words in the middle of a sentence, used more
    /// than once, that are not part of any entry's name or alias. A guess for the writer to prune, never saved unasked.
    /// </summary>
    public static IReadOnlyList<string> FindNewNames(NovelProject project, string prose) {
        HashSet<string> known = new(StringComparer.OrdinalIgnoreCase);
        foreach (StoryEntity entity in project.Entities) {
            foreach (string word in entity.AliasList.Append(entity.Name).SelectMany(static name => name.Split([' ', '-', '\'', '\u2019'], StringSplitOptions.RemoveEmptyEntries))) {
                known.Add(word);
            }
        }
        Dictionary<string, int> counts = new(StringComparer.Ordinal);
        foreach (Match match in MidSentenceName().Matches(prose)) {
            string name = match.Groups["name"].Value;
            if (!name.Split(' ').Any(known.Contains) && !NotNames.Contains(name)) {
                counts[name] = counts.GetValueOrDefault(name) + 1;
            }
        }
        return counts.Where(static pair => pair.Value >= 2).OrderByDescending(static pair => pair.Value).Select(static pair => pair.Key).Take(12).ToList();
    }

    private static readonly HashSet<string> NotNames = new(StringComparer.OrdinalIgnoreCase) {
        "I", "God", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday", "January", "February", "March", "April", "May", "June", "July",
        "August", "September", "October", "November", "December", "Mr", "Mrs", "Ms", "Dr", "Sir", "Lady", "Lord", "Captain", "Father", "Mother"
    };

    [GeneratedRegex(@"(?<=[a-z,;]\s)(?<name>[A-Z][a-z]{2,}(?: [A-Z][a-z]{2,})?)\b")]
    private static partial Regex MidSentenceName();

    /// <summary>Compares a record of what happened with the project and lists every change it means. Changes nothing.</summary>
    public static SyncProposal Propose(NovelProject project, Chapter chapter, SyncDraft draft, Func<Chapter, string>? getText = null) {
        SyncProposal proposal = new(chapter);
        string id = chapter.ForgeId;
        proposal.Warnings.AddRange(ForgeOrder.SyncWarnings(project, chapter, getText));
        proposal.Conflicts.AddRange(draft.Conflicts.Where(static conflict => conflict.Trim().Length > 0));

        // ---- Recap ----
        ChapterRecap? recap = project.Recap.Find(id);
        foreach (EntityAttribute field in draft.Recap.Where(static field => (field.Key.Trim().Length > 0) && (field.Value.Trim().Length > 0))) {
            string before = recap?.Fields.Get(field.Key) ?? "";
            if (before.Trim() != field.Value.Trim()) {
                string key = field.Key;
                string value = field.Value.Trim();
                proposal.Changes.Add(new ForgeChange("Recap", id, key, before, value, () => RecapOf(project, chapter).Fields.Set(key, value)));
            }
        }
        if ((draft.StorySoFar.Trim().Length > 0) && (draft.StorySoFar.Trim() != project.Recap.StorySoFar.Trim())) {
            string story = draft.StorySoFar.Trim();
            proposal.Changes.Add(new ForgeChange("Recap", "Story so far", "", project.Recap.StorySoFar, story, () => project.Recap.StorySoFar = story));
        }

        // ---- Timeline ----
        TimelineRow? row = project.Recap.Timeline.FirstOrDefault(row => row.Chapter.Equals(id, StringComparison.OrdinalIgnoreCase));
        TimelineRow wanted = draft.Timeline;
        string timelineAfter = TimelineText(wanted);
        if ((timelineAfter.Length > 0) && (timelineAfter != (row is null ? "" : TimelineText(row)))) {
            proposal.Changes.Add(new ForgeChange("Timeline", id, "", row is null ? "" : TimelineText(row), timelineAfter, () => {
                TimelineRow target = project.Recap.Timeline.FirstOrDefault(other => other.Chapter.Equals(id, StringComparison.OrdinalIgnoreCase)) ?? AddTimelineRow(project, id);
                target.StoryDate = wanted.StoryDate.Trim();
                target.Elapsed = wanted.Elapsed.Trim();
                target.Locations = wanted.Locations.Trim();
                target.PointOfView = wanted.PointOfView.Trim();
            }));
        }

        // ---- Entries' current state ----
        foreach (StateChange change in draft.States.Where(static change => (change.Entry.Trim().Length > 0) && (change.Field.Trim().Length > 0))) {
            StoryEntity? entity = project.Entities.FirstOrDefault(entity => ForgeContext.IsCalled(entity, change.Entry));
            if (entity is null) {
                proposal.Warnings.Add($"State: the project has no entry called \"{change.Entry.Trim()}\". Add it under New names, or correct the name.");
                continue;
            }
            string fieldName = change.Field.Trim();
            string value = change.Value.Trim();
            StateValue? state = entity.FindState(fieldName);
            if ((state is null) && !ForgeFields.State.Any(label => ForgeFields.Matches(fieldName, label)) && (FixedFact(entity, fieldName) is string fixedLabel)) {
                // Never written: a fixed fact is the bible's, and a chapter cannot change it.
                proposal.Conflicts.Add($"{entity.Name} ({entity.ForgeId}): the chapter gives {fieldName} as \"{value}\", but {fixedLabel} is a fixed fact"
                    + $"{(entity.GetField(fixedLabel).Length > 0 ? $" (\"{entity.GetField(fixedLabel)}\")" : "")}. Sync does not change fixed facts: correct the prose, or edit the entry yourself if the bible is wrong.");
                continue;
            }
            if ((state is not null) && (state.Value.Trim() == value)) {
                continue;
            }
            bool newer = (state is not null) && IsLater(state.AsOf, id);
            proposal.Changes.Add(new ForgeChange("State", $"{entity.Name} ({entity.ForgeId})", state?.Field ?? fieldName,
                state is null ? "" : $"{state.Value}{(state.AsOf.Length > 0 ? $" (as of {state.AsOf})" : "")}", $"{value} (as of {id})", () => {
                    StateValue? target = entity.FindState(fieldName);
                    if (target is null) {
                        entity.State.Add(new StateValue(fieldName, value, id));
                    }
                    else {
                        target.Value = value;
                        target.AsOf = id;
                    }
                }) {
                IsAccepted = !newer,
                Note = newer ? $"The value there is from {state!.AsOf}, a later chapter. Not ticked, so the newer value is kept." : ""
            });
        }

        // ---- Relationships ----
        foreach (RelationshipState pair in draft.Relationships.Where(static pair => (pair.Pair.Trim().Length > 0) && (pair.Status.Trim().Length > 0))) {
            RelationshipState? current = project.RelationshipMatrix.FirstOrDefault(other => SamePair(other.Pair, pair.Pair));
            string after = $"{pair.Status.Trim()} {pair.Trend.Trim()}".Trim() + (pair.LastShift.Trim().Length > 0 ? $"; {pair.LastShift.Trim()}" : "");
            string before = current is null ? "" : $"{current.Status} {current.Trend}".Trim() + (current.LastShift.Length > 0 ? $"; {current.LastShift}" : "");
            if (after == before) {
                continue;
            }
            bool newer = (current is not null) && IsLater(current.AsOf, id);
            proposal.Changes.Add(new ForgeChange("Relationship", current?.Pair ?? pair.Pair.Trim(), "", before, $"{after} (as of {id})", () => {
                RelationshipState target = project.RelationshipMatrix.FirstOrDefault(other => SamePair(other.Pair, pair.Pair)) ?? AddTo(project.RelationshipMatrix, new RelationshipState { Pair = pair.Pair.Trim() });
                target.Status = pair.Status.Trim();
                target.Trend = pair.Trend.Trim();
                target.LastShift = pair.LastShift.Trim();
                target.AsOf = id;
            }) {
                IsAccepted = !newer,
                Note = newer ? $"The row there is from {current!.AsOf}, a later chapter. Not ticked, so the newer row is kept." : ""
            });
        }

        // ---- World ----
        foreach (WorldStateValue world in draft.World.Where(static world => (world.Element.Trim().Length > 0) && (world.State.Trim().Length > 0))) {
            WorldStateValue? current = project.WorldState.FirstOrDefault(other => other.Element.Trim().Equals(world.Element.Trim(), StringComparison.OrdinalIgnoreCase));
            if (current?.State.Trim() == world.State.Trim()) {
                continue;
            }
            bool newer = (current is not null) && IsLater(current.AsOf, id);
            proposal.Changes.Add(new ForgeChange("World", world.Element.Trim(), "", current is null ? "" : $"{current.State}{(current.AsOf.Length > 0 ? $" (as of {current.AsOf})" : "")}", $"{world.State.Trim()} (as of {id})", () => {
                WorldStateValue target = project.WorldState.FirstOrDefault(other => other.Element.Trim().Equals(world.Element.Trim(), StringComparison.OrdinalIgnoreCase))
                    ?? AddTo(project.WorldState, new WorldStateValue { Element = world.Element.Trim() });
                target.State = world.State.Trim();
                target.AsOf = id;
            }) {
                IsAccepted = !newer,
                Note = newer ? $"The value there is from {current!.AsOf}, a later chapter. Not ticked, so the newer value is kept." : ""
            });
        }

        // ---- Threads ----
        foreach (ThreadChange change in draft.Threads.Where(static change => change.Thread.Trim().Length > 0)) {
            string name = change.Thread.Trim();
            string status = change.Status.Trim().ToLowerInvariant();
            PlotThread? thread = project.FindThreadByForgeId(name) ?? project.PlotThreads.FirstOrDefault(thread => thread.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (thread is null) {
                proposal.Changes.Add(new ForgeChange("Thread", "New thread", "", "", $"{name} (planted {id}, {(status.Length > 0 ? status : "open")})", () => {
                    PlotThread added = new(ShortName(name)) { Description = name, Planted = id };
                    project.PlotThreads.Add(added);
                    added.SetForgeStatus(status == "paid off" ? $"paid off {id}" : status);
                }));
                continue;
            }
            string after = status == "paid off" ? $"paid off {id}" : status.Length > 0 ? status : "open";
            if ((after == thread.ForgeStatus) || ((status == "open") && (thread.Planted.Length > 0))) {
                continue;
            }
            proposal.Changes.Add(new ForgeChange("Thread", $"{thread.Name} ({thread.ForgeId})", "Status", thread.ForgeStatus, after, () => {
                thread.SetForgeStatus(after);
                if (thread.Planted.Length == 0) {
                    thread.Planted = id;
                }
            }));
        }

        // ---- Arc beats ----
        foreach (BeatChange change in draft.Beats.Where(static change => (change.Beat.Trim().Length > 0) && (change.Status.Trim().Length > 0))) {
            Beat? beat = AllBeats(project).FirstOrDefault(beat => beat.Name.Equals(change.Beat.Trim(), StringComparison.OrdinalIgnoreCase));
            if (beat is null) {
                proposal.Warnings.Add($"Arc: no beat is called \"{change.Beat.Trim()}\".");
                continue;
            }
            string status = change.Status.Trim();
            if (beat.Status.Trim() != status) {
                proposal.Changes.Add(new ForgeChange("Arc", beat.Name, "Status", beat.Status, status, () => beat.Status = status));
            }
        }

        // ---- Stubs for new names ----
        foreach (NewName added in draft.NewNames.Where(static added => added.Name.Trim().Length > 0)) {
            string name = added.Name.Trim();
            if (project.Entities.Any(entity => ForgeContext.IsCalled(entity, name))) {
                proposal.Warnings.Add($"New names: \"{name}\" already has an entry, so no stub is needed.");
                continue;
            }
            EntityKind kind = EntityKindInfo.All.FirstOrDefault(info => info.DisplayName.Equals(added.Kind.Trim(), StringComparison.OrdinalIgnoreCase))?.Kind ?? EntityKind.Character;
            string hook = added.Hook.Trim();
            proposal.Changes.Add(new ForgeChange("New entry", name, EntityKindInfo.Get(kind).DisplayName, "", hook.Length > 0 ? $"stub: {hook}" : "stub", () => {
                if (project.Entities.Any(entity => ForgeContext.IsCalled(entity, name))) {
                    return;
                }
                StoryEntity stub = StoryEntity.CreateWithDefaults(kind, name);
                stub.Summary = hook;
                stub.Notes = $"Stub from {id}: fill in the fixed facts.";
                project.Entities.Add(stub);
            }));
        }

        // ---- Continuity flags ----
        foreach (ContinuityFlag flag in draft.Flags.Where(static flag => flag.Text.Trim().Length > 0)) {
            string text = flag.Text.Trim();
            if (!project.Recap.Flags.Any(other => other.Text.Trim().Equals(text, StringComparison.OrdinalIgnoreCase))) {
                proposal.Changes.Add(new ForgeChange("Flag", id, "", "", text, () => project.Recap.Flags.Add(new ContinuityFlag(id, text))));
            }
        }
        return proposal;
    }

    /// <summary>
    /// Saves the changes that are ticked, marks the chapter synced, and moves "last synced" and "state as of" on. A
    /// conflict is never applied.
    /// </summary>
    /// <returns>How many changes were applied.</returns>
    public static int Apply(NovelProject project, SyncProposal proposal) {
        Chapter chapter = proposal.Chapter;
        string id = chapter.ForgeId;
        List<ForgeChange> accepted = proposal.Changes.Where(static change => change.IsAccepted).ToList();
        foreach (ForgeChange change in accepted) {
            change.Apply();
        }
        ChapterRecap recap = RecapOf(project, chapter);
        recap.Title = chapter.Title;
        chapter.IsSynced = true;
        // "Last synced" and "state as of" only ever move forward: syncing an earlier chapter late does not turn them back.
        if (!IsLater(project.Recap.LastSyncedChapter, id)) {
            project.Recap.LastSyncedChapter = id;
        }
        if (!IsLater(project.Bible.StateAsOf, id)) {
            project.Bible.StateAsOf = id;
        }
        project.Recap.Header.Set("Last updated", DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        project.Bible.Log("sync", $"{id}: {accepted.Count} change{(accepted.Count == 1 ? "" : "s")} to the recap, state and threads");
        return accepted.Count;
    }

    /// <summary>
    /// Reads a record of what happened from an AI's JSON reply. Anything missing or malformed is left empty, and the
    /// writer sees and edits the record before it becomes a proposal.
    /// </summary>
    public static bool TryRead(string reply, SyncDraft draft) {
        int start = reply.IndexOf('{');
        int end = reply.LastIndexOf('}');
        if ((start < 0) || (end <= start)) {
            return false;
        }
        JsonObject? root;
        try {
            root = JsonNode.Parse(reply[start..(end + 1)]) as JsonObject;
        }
        catch (JsonException) {
            return false;
        }
        if (root is null) {
            return false;
        }
        if (root["recap"] is JsonObject recap) {
            foreach (KeyValuePair<string, JsonNode?> field in recap) {
                string value = Text(field.Value);
                if (value.Length > 0) {
                    draft.Recap.Set(draft.Recap.Find(field.Key)?.Key ?? field.Key, value);
                }
            }
        }
        if (root["timeline"] is JsonObject timeline) {
            draft.Timeline.StoryDate = Pick(Text(timeline["story_date"]), draft.Timeline.StoryDate);
            draft.Timeline.Elapsed = Pick(Text(timeline["elapsed"]), draft.Timeline.Elapsed);
            draft.Timeline.Locations = Pick(Text(timeline["locations"]), draft.Timeline.Locations);
            draft.Timeline.PointOfView = Pick(Text(timeline["pov"]), draft.Timeline.PointOfView);
        }
        foreach (JsonObject item in Items(root["state"])) {
            draft.States.Add(new StateChange { Entry = Text(item["entry"]), Field = Text(item["field"]), Value = Text(item["value"]) });
        }
        foreach (JsonObject item in Items(root["relationships"])) {
            draft.Relationships.Add(new RelationshipState { Pair = Text(item["pair"]), Status = Text(item["status"]), Trend = Text(item["trend"]), LastShift = Text(item["last_shift"]) });
        }
        foreach (JsonObject item in Items(root["world"])) {
            draft.World.Add(new WorldStateValue { Element = Text(item["element"]), State = Text(item["state"]) });
        }
        foreach (JsonObject item in Items(root["threads"])) {
            string thread = Text(item["thread"]);
            ThreadChange change = draft.Threads.FirstOrDefault(other => other.Thread.Equals(thread, StringComparison.OrdinalIgnoreCase)) ?? AddTo(draft.Threads, new ThreadChange { Thread = thread });
            change.Status = Pick(Text(item["status"]), change.Status);
        }
        foreach (JsonObject item in Items(root["beats"])) {
            draft.Beats.Add(new BeatChange { Beat = Text(item["beat"]), Status = Pick(Text(item["status"]), "done") });
        }
        foreach (JsonObject item in Items(root["new_names"])) {
            draft.NewNames.Add(new NewName { Name = Text(item["name"]), Kind = Pick(Text(item["kind"]), "Character"), Hook = Text(item["hook"]) });
        }
        foreach (JsonNode? flag in root["flags"] as JsonArray ?? []) {
            if (Text(flag).Length > 0) {
                draft.Flags.Add(new ContinuityFlag("", Text(flag)));
            }
        }
        foreach (JsonNode? conflict in root["conflicts"] as JsonArray ?? []) {
            if (Text(conflict).Length > 0) {
                draft.Conflicts.Add(Text(conflict));
            }
        }
        draft.StorySoFar = Pick(Text(root["story_so_far"]), draft.StorySoFar);
        return true;
    }

    // =====================================================================
    // Helpers
    // =====================================================================

    /// <summary>The fixed-fact field a label means for an entry, or null when it is not one.</summary>
    private static string? FixedFact(StoryEntity entity, string field) {
        return ForgeFields.Find(entity, field)?.Key ?? ForgeFields.Canonical(entity.Kind, field);
    }

    /// <summary>True when <paramref name="stamp"/> names a chapter after <paramref name="chapterId"/>.</summary>
    private static bool IsLater(string stamp, string chapterId) {
        return ChapterRef.TryParse(stamp, out ChapterRef stamped) && ChapterRef.TryParse(chapterId, out ChapterRef current) && (stamped.CompareTo(current) > 0);
    }

    /// <summary>The chapter's recap, made in chapter order when it is not there yet.</summary>
    private static ChapterRecap RecapOf(NovelProject project, Chapter chapter) {
        if (project.Recap.Find(chapter.ForgeId) is ChapterRecap existing) {
            return existing;
        }
        ChapterRecap recap = new() { ChapterId = chapter.ForgeId, Title = chapter.Title };
        int index = project.Recap.Chapters.Count;
        if (ChapterRef.TryParse(chapter.ForgeId, out ChapterRef id)) {
            index = project.Recap.Chapters.TakeWhile(other => !ChapterRef.TryParse(other.ChapterId, out ChapterRef otherId) || (otherId.CompareTo(id) < 0)).Count();
        }
        project.Recap.Chapters.Insert(index, recap);
        return recap;
    }

    private static TimelineRow AddTimelineRow(NovelProject project, string chapterId) {
        TimelineRow row = new() { Chapter = chapterId };
        int index = project.Recap.Timeline.Count;
        if (ChapterRef.TryParse(chapterId, out ChapterRef id)) {
            index = project.Recap.Timeline.TakeWhile(other => !ChapterRef.TryParse(other.Chapter, out ChapterRef otherId) || (otherId.CompareTo(id) < 0)).Count();
        }
        project.Recap.Timeline.Insert(index, row);
        return row;
    }

    private static string TimelineText(TimelineRow row) {
        return string.Join(" \u00B7 ", new[] { row.StoryDate, row.Elapsed, row.Locations, row.PointOfView }.Select(static part => part.Trim()).Where(static part => part.Length > 0));
    }

    /// <summary>Two pairs are the same when they name the same two entries, in either order and with any separator.</summary>
    private static bool SamePair(string left, string right) {
        IReadOnlyList<string> leftIds = ForgeLinks.Ids(left);
        IReadOnlyList<string> rightIds = ForgeLinks.Ids(right);
        return (leftIds.Count >= 2) && (rightIds.Count >= 2)
            ? leftIds.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(rightIds)
            : left.Trim().Equals(right.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<Beat> AllBeats(NovelProject project) {
        return (project.BeatSheet?.Beats ?? []).Concat(project.Arcs.SelectMany(static arc => arc.Beats));
    }

    /// <summary>A thread's name from its setup: the first few words, without the question mark.</summary>
    private static string ShortName(string setup) {
        string[] words = setup.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', words.Take(6)).TrimEnd('?', '.', ',', ';', ':') + (words.Length > 6 ? "\u2026" : "");
    }

    private static T AddTo<T>(ObservableCollection<T> list, T item) {
        list.Add(item);
        return item;
    }

    private static string Text(JsonNode? node) {
        return node switch {
            JsonValue value when value.TryGetValue(out string? text) => text.Trim(),
            JsonValue value => value.ToString().Trim(),
            JsonArray array => string.Join(", ", array.Select(Text).Where(static item => item.Length > 0)),
            _ => ""
        };
    }

    private static IEnumerable<JsonObject> Items(JsonNode? node) {
        return (node as JsonArray)?.OfType<JsonObject>() ?? [];
    }

    private static string Pick(string value, string fallback) {
        return value.Length > 0 ? value : fallback;
    }
}