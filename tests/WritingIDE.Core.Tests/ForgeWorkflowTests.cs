using WritingIDE.Core.Ai;
using WritingIDE.Core.Export;
using WritingIDE.Core.Import;
using WritingIDE.Core.Model;
using WritingIDE.Core.Workflow;

namespace WritingIDE.Core.Tests;

/// <summary>The workflow steps: each changes only its own part, Sync asks first and leaves fixed facts alone, and an AI is sent only what a chapter needs.</summary>
public sealed class ForgeWorkflowTests {
    private static NovelProject Sample() {
        NovelProject project = new() { Name = "The Salt Road" };
        ForgeImporter.Apply(project, ForgeImporter.Plan(project, ForgeReader.Read(ForgeImportTests.Sample)));
        return project;
    }

    private static Chapter Chapter(NovelProject project, string id) {
        return project.Chapters.First(chapter => chapter.ForgeId == id);
    }

    /// <summary>Everything in the project as text, prose included, to show that a step left it alone.</summary>
    private static string Everything(NovelProject project) {
        return ForgeImportTests.Describe(project) + string.Join("\n", project.Chapters.Select(static chapter => $"{chapter.ForgeId}|{chapter.IsSynced}|{chapter.Text}"));
    }

    /// <summary>The fixed facts of every entry.</summary>
    private static string FixedFacts(NovelProject project) {
        return string.Join("\n", project.Entities.Select(static entity => $"{entity.ForgeId}|{entity.Name}|{entity.Summary}|{string.Join(";", entity.Attributes.Select(static field => $"{field.Key}={field.Value}"))}"));
    }

    private static string Content(IReadOnlyList<AiMessage> messages) {
        return string.Join("\n", messages.Select(static message => message.Content));
    }

    // =====================================================================
    // Order
    // =====================================================================

    [Fact]
    public void SyncingOutOfOrderAndStartingEarlyAreWarnedAbout() {
        NovelProject project = Sample();
        Chapter first = Chapter(project, "ch-01");
        Chapter second = Chapter(project, "ch-02");
        Chapter third = Chapter(project, "ch-03");
        foreach (Chapter chapter in project.Chapters) {
            chapter.IsSynced = chapter.Text.Trim().Length > 0;
        }

        // Everything with prose is synced: nothing to say about starting the next chapter.
        Assert.Empty(ForgeOrder.StartWarnings(project, third));

        // An earlier chapter with prose is not synced.
        first.IsSynced = false;
        Assert.Contains(ForgeOrder.StartWarnings(project, third), warning => warning.Contains("ch-01") && warning.Contains("not synced"));
        Assert.Contains(ForgeOrder.SyncWarnings(project, second), warning => warning.Contains("ch-01") && warning.Contains("out of order"));

        // Syncing a chapter when later ones are synced already, and syncing one again.
        IReadOnlyList<string> late = ForgeOrder.SyncWarnings(project, first);
        Assert.Contains(late, static warning => warning.Contains("ch-02") && warning.Contains("already synced"));
        Assert.Contains(ForgeOrder.SyncWarnings(project, second), static warning => warning.Contains("synced before"));

        // A chapter that is only planned (no prose) is not something to sync first.
        first.IsSynced = true;
        third.IsSynced = false;
        Chapter fourth = new("The Ledger");
        project.Chapters.Add(fourth);
        Assert.Empty(ForgeOrder.StartWarnings(project, fourth));
        // The text an open editor holds counts, not only what was last saved.
        Assert.Single(ForgeOrder.StartWarnings(project, fourth, chapter => chapter == third ? "She went in." : chapter.Text));
    }

    // =====================================================================
    // What a chapter needs
    // =====================================================================

    [Fact]
    public void TheContextHoldsOnlyWhatTheChapterNeeds() {
        NovelProject project = Sample();
        Chapter chapter = Chapter(project, "ch-02");

        IReadOnlyList<string> entries = ForgeContext.EntriesFor(project, chapter, chapter.Text).Select(static entity => entity.ForgeId).ToList();
        Assert.Contains("CHR-wren-ashby", entries);
        Assert.Contains("CHR-kael-ashby", entries);
        // The world's rules bind every chapter; entries the chapter does not name are left out.
        Assert.Contains("RUL-tide-debt", entries);
        Assert.DoesNotContain("FAC-the-reckoners", entries);
        Assert.DoesNotContain("HIS-the-drowned-year", entries);
        Assert.DoesNotContain("CUL-lamp-night", entries);

        string context = ForgeContext.Build(project, chapter, chapter.Text);
        // Fixed facts and current state of the entries it names.
        Assert.Contains("### CHR-wren-ashby", context);
        Assert.Contains("- Age: 34", context);
        Assert.Contains("- Location: LOC-saltgate-harbor (as of ch-02)", context);
        Assert.DoesNotContain("### FAC-the-reckoners", context);
        // The recap up to this chapter, not after it; and how the chapter before it ends.
        Assert.Contains("Wren pulls a body from the harbour", context);
        Assert.DoesNotContain("ch-02a-interlude \u2014", context);
        Assert.Contains("The needle swinging toward the house where Kael sleeps.", context);
        // Open threads, not the one that is paid off.
        Assert.Contains("THR-the-dead-mans-coat", context);
        Assert.DoesNotContain("THR-the-bell:", context);
        // The core of the style guide: rules and the quick sheet, not the reference passages.
        Assert.Contains("S-POV-1", context);
        Assert.Contains("Use the sea as a clock", context);
        Assert.DoesNotContain("the way a creditor leaves a room", context);
        // No other chapter's prose.
        Assert.DoesNotContain("Leave it for the clerks", context);
    }

    [Fact]
    public void ThePromptsSendTheChapterAndItsContextOnly() {
        NovelProject project = Sample();
        Chapter chapter = Chapter(project, "ch-02");

        string sync = Content(ForgePrompts.Sync(project, chapter, chapter.Text));
        Assert.Contains("Kael crossed the kitchen for the kettle", sync);
        Assert.DoesNotContain("<!-- scene:", sync);
        Assert.Contains("### CHR-kael-ashby", sync);
        Assert.DoesNotContain("### FAC-the-reckoners", sync);
        Assert.DoesNotContain("Leave it for the clerks", sync);
        // Sync reads the prose: it is not shown the outline, and has no use for the style guide.
        Assert.DoesNotContain("S-POV-1", sync);
        Assert.Contains("\"conflicts\"", sync);

        string audit = Content(ForgePrompts.Audit(project, Chapter(project, "ch-01"), Chapter(project, "ch-01").Text));
        Assert.Contains("S-POV-1", audit);
        Assert.Contains("## The chapter's outline", audit);
        Assert.Contains("| # | Sev | Category | Location | Issue | Rule / Source | Suggested fix |", audit);
        Assert.DoesNotContain("Kael crossed the kitchen", audit);

        OutlineScene scene = Chapter(project, "ch-01").Outline!.Scenes[1];
        string draft = Content(ForgePrompts.Draft(project, Chapter(project, "ch-01"), Chapter(project, "ch-01").Text, scene));
        Assert.Contains("Scene 2 \u2014 The Compass", draft);
        Assert.Contains("1. She opens the case.", draft);
        Assert.Contains("S-DLG-1", draft);
        // The end of the scene before it, for the join.
        Assert.Contains("somebody ought to carry him the last yard", draft);

        string revise = Content(ForgePrompts.Revise(project, chapter, "Wren closed her hand over the glass.", "Make it colder.", "before [PASSAGE] after"));
        Assert.Contains("Make it colder.", revise);
        Assert.Contains("### CHR-wren-ashby", revise);
        Assert.DoesNotContain("### CHR-kael-ashby", revise);
        Assert.Contains("S-RHY-1", revise);

        Assert.Contains("S-POV-1", Content(ForgePrompts.Style("Salt", "Some prose.")));
    }

    // =====================================================================
    // Sync
    // =====================================================================

    [Fact]
    public void SyncProposesFirstAndSavesOnlyWhatIsApproved() {
        NovelProject project = Sample();
        Chapter chapter = Chapter(project, "ch-02");
        string before = Everything(project);
        string facts = FixedFacts(project);

        SyncDraft draft = ForgeSync.Prefill(project, chapter, chapter.Text);
        draft.Recap.Set("Summary", "Wren hides the compass from Kael and lies to him.");
        draft.States.Add(new StateChange { Entry = "Wren Ashby", Field = "Location", Value = "LOC-the-ledger-house" });
        draft.States.Add(new StateChange { Entry = "CHR-kael-ashby", Field = "Emotional state", Value = "Suspicious" });
        draft.Relationships.Add(new RelationshipState { Pair = "CHR-kael-ashby \u2194 CHR-wren-ashby", Status = "Strained", Trend = "\u2193", LastShift = "She said \"nothing\"" });
        draft.World.Add(new WorldStateValue { Element = "The harbour count", State = "Two hulls short" });
        draft.Threads.Add(new ThreadChange { Thread = "THR-the-dead-mans-coat", Status = "advanced" });
        draft.Threads.Add(new ThreadChange { Thread = "Why does the needle follow Kael?", Status = "open" });
        draft.Beats.Add(new BeatChange { Beat = "Hook", Status = "done" });
        draft.NewNames.Add(new NewName { Name = "Hesper Vane", Kind = "Character", Hook = "Keeps the kettle" });
        draft.NewNames.Add(new NewName { Name = "Kael Ashby", Kind = "Character" });
        draft.Flags.Add(new ContinuityFlag("", "She has now lied to Kael once."));
        draft.StorySoFar = "A pilot finds a compass that points at her brother.";

        SyncProposal proposal = ForgeSync.Propose(project, chapter, draft);

        // Proposing changes nothing.
        Assert.Equal(before, Everything(project));
        Assert.Contains(proposal.Changes, static change => (change.Group == "State") && change.Target.Contains("CHR-wren-ashby") && (change.After == "LOC-the-ledger-house (as of ch-02)"));
        Assert.Contains(proposal.Changes, static change => (change.Group == "Relationship") && change.Before.StartsWith("Close, one-sided honesty"));
        Assert.Contains(proposal.Changes, static change => (change.Group == "Thread") && (change.Target == "New thread"));
        Assert.Contains(proposal.Changes, static change => (change.Group == "New entry") && (change.Target == "Hesper Vane"));
        // A name the bible already has needs no stub.
        Assert.DoesNotContain(proposal.Changes, static change => (change.Group == "New entry") && (change.Target == "Kael Ashby"));
        Assert.Contains(proposal.Warnings, static warning => warning.Contains("Kael Ashby") && warning.Contains("already has an entry"));
        Assert.Empty(proposal.Conflicts);

        // The writer turns one change down.
        proposal.Changes.First(static change => change.Group == "Flag").IsAccepted = false;
        int saved = ForgeSync.Apply(project, proposal);

        Assert.Equal(proposal.Changes.Count - 1, saved);
        StoryEntity wren = project.FindEntityByForgeId("CHR-wren-ashby")!;
        Assert.Equal(("LOC-the-ledger-house", "ch-02"), (wren.FindState("Location")!.Value, wren.FindState("Location")!.AsOf));
        Assert.Equal("Suspicious", project.FindEntityByForgeId("CHR-kael-ashby")!.FindState("Emotional state")!.Value);
        // The pair was written the other way round: the same row is updated, not a second one added.
        Assert.Equal(2, project.RelationshipMatrix.Count);
        Assert.Equal(("Strained", "ch-02"), (project.RelationshipMatrix[0].Status, project.RelationshipMatrix[0].AsOf));
        Assert.Equal("Two hulls short", project.WorldState.Single().State);
        Assert.Equal(PlotThreadStatus.Advanced, project.FindThreadByForgeId("THR-the-dead-mans-coat")!.Status);
        PlotThread planted = project.PlotThreads.Single(static thread => thread.Description == "Why does the needle follow Kael?");
        Assert.Equal(("ch-02", PlotThreadStatus.Open), (planted.Planted, planted.Status));
        Assert.StartsWith("THR-", planted.ForgeId);
        StoryEntity stub = project.FindEntityByForgeId("CHR-hesper-vane")!;
        Assert.Equal(("Hesper Vane", "Keeps the kettle"), (stub.Name, stub.Summary));
        Assert.Contains("ch-02", stub.Notes);
        Assert.Equal("Wren hides the compass from Kael and lies to him.", project.Recap.Find("ch-02")!.Fields.Get("Summary"));
        Assert.Equal("A pilot finds a compass that points at her brother.", project.Recap.StorySoFar);
        Assert.DoesNotContain(project.Recap.Flags, static flag => flag.Text == "She has now lied to Kael once.");
        Assert.True(chapter.IsSynced);
        Assert.Contains(project.Bible.Changelog, static entry => (entry.Command == "sync") && entry.Change.StartsWith("ch-02"));

        // Sync touched no fixed fact of an entry that existed, no outline and no prose.
        Assert.StartsWith(facts, FixedFacts(project));
        Assert.Equal(ForgeExporter.OutlineText(Chapter(Sample(), "ch-01")), ForgeExporter.OutlineText(Chapter(project, "ch-01")));
        Assert.Equal(Chapter(Sample(), "ch-02").Text, chapter.Text);
        // A later chapter was synced already: "last synced" and "state as of" do not go backwards.
        Assert.Equal("ch-02a-interlude", project.Recap.LastSyncedChapter);
    }

    [Fact]
    public void SyncReportsAConflictWithAFixedFactAndNeverEditsIt() {
        NovelProject project = Sample();
        Chapter chapter = Chapter(project, "ch-02");
        string facts = FixedFacts(project);
        StoryEntity wren = project.FindEntityByForgeId("CHR-wren-ashby")!;
        int states = wren.State.Count;

        SyncDraft draft = ForgeSync.Prefill(project, chapter, chapter.Text);
        // The prose gives her a different age, a different want, and (through the AI's reading) a scar on the wrong hand.
        draft.States.Add(new StateChange { Entry = "Wren", Field = "Age", Value = "36" });
        draft.States.Add(new StateChange { Entry = "CHR-wren-ashby", Field = "Want (external)", Value = "To sell the compass" });
        draft.States.Add(new StateChange { Entry = "CHR-wren-ashby", Field = "Favourite knot", Value = "Reef" });
        draft.Conflicts.Add("\"the scar on her right palm\" \u2014 CHR-wren-ashby: the rope scar is on the left palm.");

        SyncProposal proposal = ForgeSync.Propose(project, chapter, draft);

        Assert.Equal(4, proposal.Conflicts.Count);
        Assert.Contains(proposal.Conflicts, static conflict => conflict.Contains("Age") && conflict.Contains("\"36\"") && conflict.Contains("\"34\"") && conflict.Contains("fixed fact"));
        Assert.Contains(proposal.Conflicts, static conflict => conflict.Contains("To sell the compass") && conflict.Contains("To get Kael's name out of the ledger."));
        Assert.Contains(proposal.Conflicts, static conflict => conflict.Contains("Favourite knot"));
        Assert.DoesNotContain(proposal.Changes, static change => change.Group == "State");

        ForgeSync.Apply(project, proposal);

        Assert.Equal(facts, FixedFacts(project));
        Assert.Equal("34", wren.GetField("Age"));
        Assert.Equal(states, wren.State.Count);
    }

    [Fact]
    public void SyncingAnEarlierChapterLateKeepsNewerState() {
        NovelProject project = Sample();
        Chapter first = Chapter(project, "ch-01");

        SyncDraft draft = ForgeSync.Prefill(project, first, first.Text);
        draft.States.Add(new StateChange { Entry = "CHR-wren-ashby", Field = "Location", Value = "The pilot's shed" });
        draft.States.Add(new StateChange { Entry = "CHR-wren-ashby", Field = "Physical condition", Value = "Bruised ribs, wet through" });
        SyncProposal proposal = ForgeSync.Propose(project, first, draft);

        Assert.Contains(proposal.Warnings, static warning => warning.Contains("already synced"));
        ForgeChange location = proposal.Changes.Single(static change => change.Field == "Location");
        // Her location is stamped ch-02: not ticked, with the reason.
        Assert.False(location.IsAccepted);
        Assert.Contains("ch-02", location.Note);
        // Her condition is stamped ch-01, this chapter: ticked.
        Assert.True(proposal.Changes.Single(static change => change.Field == "Physical condition").IsAccepted);

        ForgeSync.Apply(project, proposal);

        StoryEntity wren = project.FindEntityByForgeId("CHR-wren-ashby")!;
        Assert.Equal(("LOC-saltgate-harbor", "ch-02"), (wren.FindState("Location")!.Value, wren.FindState("Location")!.AsOf));
        Assert.Equal("Bruised ribs, wet through", wren.FindState("Physical condition")!.Value);
        Assert.Equal("ch-02a-interlude", project.Recap.LastSyncedChapter);
    }

    [Fact]
    public void SyncingANewChapterAddsItsRecapInOrderAndMovesTheStampsOn() {
        NovelProject project = Sample();
        Chapter third = Chapter(project, "ch-03");
        third.Text = "<!-- scene:ch-03.s1 -->\nWren went to the Ledger House.\n<!-- /scene:ch-03.s1 -->";

        SyncDraft draft = ForgeSync.Prefill(project, third, third.Text);
        // Read from the prose: the length and the place it names.
        Assert.Equal("6", draft.Recap.Get("Words"));
        Assert.Contains("LOC-the-ledger-house", draft.Timeline.Locations);
        draft.Recap.Set("Summary", "Wren reaches the Ledger House.");
        draft.Recap.Set("Ends on", "The door opening.");
        SyncProposal proposal = ForgeSync.Propose(project, third, draft);
        Assert.Empty(proposal.Warnings);
        ForgeSync.Apply(project, proposal);

        Assert.Equal("ch-03", project.Recap.Chapters[^1].ChapterId);
        Assert.Equal("The door opening.", project.Recap.Find("ch-03")!.EndsOn);
        Assert.Equal("ch-03", project.Recap.Timeline[^1].Chapter);
        Assert.Equal(("ch-03", "ch-03"), (project.Recap.LastSyncedChapter, project.Bible.StateAsOf));
        Assert.True(third.IsSynced);
        Assert.Equal(ForgeStage.Synced, NovelProject.GetStage(third));
    }

    [Fact]
    public void ARecordIsReadFromAnAiReplyAndNewNamesAreFoundInTheProse() {
        NovelProject project = Sample();
        Chapter chapter = Chapter(project, "ch-02");
        SyncDraft draft = ForgeSync.Prefill(project, chapter, chapter.Text);

        bool read = ForgeSync.TryRead("""
            Here is the record:
            ```json
            {
              "recap": {"Summary": "Wren lies.", "Ends on": "Marrow at the door."},
              "timeline": {"story_date": "Second long tide", "pov": "CHR-wren-ashby"},
              "state": [{"entry": "CHR-wren-ashby", "field": "Emotional state", "value": "Guilty"}],
              "relationships": [{"pair": "CHR-wren-ashby \u2194 CHR-kael-ashby", "status": "Strained", "trend": "\u2193", "last_shift": "The lie"}],
              "threads": [{"thread": "THR-one-hull-short", "status": "advanced"}],
              "new_names": [{"name": "Hesper Vane", "kind": "Character", "hook": "Keeps the kettle"}],
              "flags": ["She lied once."],
              "conflicts": ["\"right palm\" against CHR-wren-ashby: left palm"],
              "story_so_far": "A pilot hides a compass."
            }
            ```
            """, draft);

        Assert.True(read);
        Assert.Equal("Wren lies.", draft.Recap.Get("Summary"));
        Assert.Equal("Second long tide", draft.Timeline.StoryDate);
        Assert.Equal(("CHR-wren-ashby", "Emotional state", "Guilty"), (draft.States[0].Entry, draft.States[0].Field, draft.States[0].Value));
        Assert.Equal("Strained", draft.Relationships.Single().Status);
        Assert.Contains(draft.Threads, static change => (change.Thread == "THR-one-hull-short") && (change.Status == "advanced"));
        Assert.Contains(draft.NewNames, static name => name.Name == "Hesper Vane");
        Assert.Single(draft.Flags);
        Assert.Single(draft.Conflicts);
        Assert.Equal("A pilot hides a compass.", draft.StorySoFar);
        Assert.False(ForgeSync.TryRead("I could not read the chapter.", new SyncDraft()));
        Assert.False(ForgeSync.TryRead("{ not json }", new SyncDraft()));

        IReadOnlyList<string> names = ForgeSync.FindNewNames(project, "She found Tamsin by the door, and Tamsin laughed. Later she told Wren, and Wren nodded, and Kael said nothing to Tamsin.");
        Assert.Equal(["Tamsin"], names);
    }

    // =====================================================================
    // Bible and Lore
    // =====================================================================

    [Fact]
    public void TheBibleStepAsksOnlyAboutGapsAndSavesOnlyAnswers() {
        NovelProject project = Sample();
        StoryEntity wren = project.FindEntityByForgeId("CHR-wren-ashby")!;

        IReadOnlyList<BibleGap> gaps = BibleStep.FindGaps(project);
        // What is filled in is not asked again, under whatever label it was written ("Want" for "Want (external)").
        Assert.DoesNotContain(gaps, static gap => gap.Target.Contains("CHR-wren-ashby"));
        Assert.DoesNotContain(gaps, static gap => (gap.Section == "Premise") && (gap.Field == "Logline"));

        wren.SetField("Role", "");
        project.Bible.Premise.Set("Logline", "<!-- one sentence -->");
        gaps = BibleStep.FindGaps(project);
        BibleGap role = gaps.Single(static gap => gap.Target.Contains("CHR-wren-ashby"));
        BibleGap logline = gaps.Single(static gap => (gap.Section == "Premise") && (gap.Field == "Logline"));
        Assert.Equal("Role", role.Field);

        string recap = string.Join("|", project.Recap.Chapters.Select(static chapter => chapter.Fields.Get("Summary")));
        int changelog = project.Bible.Changelog.Count;
        role.Answer = "Protagonist";
        Assert.Equal(2, BibleStep.ReadAnswers("[{\"n\": 1, \"answer\": \"Villain\"}, {\"n\": 2, \"answer\": \"A pilot owes the sea a life.\"}, {\"n\": 99, \"answer\": \"x\"}]", [role, logline]) + 1);
        // A suggestion never overwrites what the writer typed.
        Assert.Equal("Protagonist", role.Answer);
        int saved = BibleStep.Apply(project, gaps);

        Assert.Equal(2, saved);
        Assert.Equal("Protagonist", wren.GetField("Role"));
        Assert.Equal("A pilot owes the sea a life.", project.Bible.Premise.Get("Logline"));
        Assert.Equal(changelog + 1, project.Bible.Changelog.Count);
        Assert.Equal(recap, string.Join("|", project.Recap.Chapters.Select(static chapter => chapter.Fields.Get("Summary"))));
        // Nothing answered: nothing saved, nothing logged.
        Assert.Equal(0, BibleStep.Apply(project, BibleStep.FindGaps(project)));
        Assert.Equal(changelog + 1, project.Bible.Changelog.Count);

        Assert.Contains(BibleStep.MissingParts(new NovelProject()), static part => part.Contains("style guide"));
    }

    [Fact]
    public void TheLoreStepChangesOneEntryAndKeepsWhatIsWritten() {
        NovelProject project = Sample();
        (StoryEntity wren, bool isNew) = LoreStep.FindOrCreate(project, EntityKind.Place, "Pilot Ashby");
        Assert.False(isNew);
        Assert.Equal("CHR-wren-ashby", wren.ForgeId);
        string others = FixedFacts(project).Replace(FixedFacts(project).Split('\n').First(static line => line.StartsWith("CHR-wren-ashby")), "");

        IReadOnlyList<ForgeChange> changes = LoreStep.Propose(wren, "Here you go:\n- **Role:** Villain\n- **Hobby:** Knots\n- **Age:** 34\n- **One-line hook:** A pilot in debt to the sea.");
        // Role has a value: proposed, not ticked. Age is the same: not proposed.
        Assert.False(changes.Single(static change => change.Field == "Role").IsAccepted);
        Assert.True(changes.Single(static change => change.Field == "Hobby").IsAccepted);
        Assert.DoesNotContain(changes, static change => change.Field == "Age");
        LoreStep.Apply(project, wren, isNew, changes);

        Assert.Equal("Protagonist", wren.GetField("Role"));
        Assert.Equal("Knots", wren.GetField("Hobby"));
        Assert.Contains(project.Bible.Changelog, static entry => (entry.Command == "lore") && entry.Change.Contains("CHR-wren-ashby"));
        Assert.Equal(others, FixedFacts(project).Replace(FixedFacts(project).Split('\n').First(static line => line.StartsWith("CHR-wren-ashby")), ""));

        int count = project.Entities.Count;
        (StoryEntity vane, bool added) = LoreStep.FindOrCreate(project, EntityKind.Character, "Hesper Vane");
        Assert.True(added);
        // Not in the project until the step is accepted.
        Assert.Equal(count, project.Entities.Count);
        LoreStep.Apply(project, vane, added, LoreStep.Propose(vane, "- **Role:** Ferryman"));
        Assert.Equal(count + 1, project.Entities.Count);
        Assert.Equal(("CHR-hesper-vane", "Ferryman"), (vane.ForgeId, vane.GetField("Role")));
    }

    // =====================================================================
    // Style
    // =====================================================================

    [Fact]
    public void TheStyleStepMakesReadsAndKeepsAGuide() {
        StyleGuide empty = StyleStep.CreateEmpty("Plain");
        Assert.Equal(("Plain", StyleGuide.StandardSections.Count, 0), (empty.Name, empty.Sections.Count, empty.Rules.Count()));

        string file = Path.Combine(ForgeImportTests.Sample, ForgeReader.StyleFile);
        StyleGuide imported = StyleStep.Read(file, shared: false)!;
        StyleGuide shared = StyleStep.Read(file, shared: true)!;
        Assert.Equal(("Salt and Count", false), (imported.Name, imported.IsShared));
        Assert.Equal((true, Path.GetFullPath(file)), (shared.IsShared, shared.ExternalPath));
        Assert.Equal(imported.Rules.Count(), StyleStep.Parse(File.ReadAllText(file))!.Rules.Count());
        Assert.Null(StyleStep.Parse("Sorry, I cannot do that."));
        Assert.Null(StyleStep.Read(Path.Combine(ForgeImportTests.Sample, "audits"), shared: false));

        NovelProject project = Sample();
        string sample = StyleStep.Sample(project, static chapter => chapter.Text);
        Assert.Contains("Wren saw the coat", sample);
        Assert.DoesNotContain("<!--", sample);

        // What is replaced is kept first; with nowhere to keep it, nothing may be replaced.
        string text = ForgeArchive.StyleGuideText(project);
        Assert.Contains("S-POV-1", text);
        Assert.Throws<IOException>(() => ForgeArchive.Save(project, "style-guide", text));
        string folder = Path.Combine(Path.GetTempPath(), "WritingIDE.Tests", Guid.NewGuid().ToString("N"));
        try {
            Directory.CreateDirectory(folder);
            project.FilePath = Path.Combine(folder, "salt.novproj");
            string first = ForgeArchive.Save(project, "style-guide", text)!;
            string second = ForgeArchive.Save(project, "style-guide", text)!;
            Assert.NotEqual(first, second);
            Assert.Equal(text, File.ReadAllText(first));
            Assert.Equal(Path.Combine(folder, "Backups"), Path.GetDirectoryName(first));
            Assert.Null(ForgeArchive.Save(project, "outline-ch-09", ""));
        }
        finally {
            Directory.Delete(folder, recursive: true);
        }
    }

    // =====================================================================
    // Outline and Draft
    // =====================================================================

    [Fact]
    public void TheOutlineStepStartsFromTheStorySoFarAndFillsOnlyEmptyFields() {
        NovelProject project = Sample();
        Chapter chapter = Chapter(project, "ch-02");
        Assert.Null(chapter.Outline);
        string before = Everything(project);

        IReadOnlyList<string> filled = OutlineStep.Start(project, chapter);

        ChapterOutline outline = chapter.Outline!;
        Assert.Contains("Picks up from", filled);
        Assert.Equal("The needle swinging toward the house where Kael sleeps.", outline.Header.Get("Picks up from"));
        Assert.Equal("THR-the-dead-mans-coat, THR-one-hull-short", outline.Header.Get("Threads"));
        Assert.Equal(OutlineStatus.DraftOutline, outline.Status);
        Assert.Single(outline.Scenes);
        // Only the outline changed.
        chapter.Outline = null;
        Assert.Equal(before, Everything(project));
        chapter.Outline = outline;

        outline.Header.Set("Picks up from", "My own note");
        outline.Scenes[0].Title = "The Kitchen";
        Assert.DoesNotContain("Picks up from", OutlineStep.Start(project, chapter));
        Assert.Equal("My own note", outline.Header.Get("Picks up from"));
        Assert.Equal("The Kitchen", chapter.Outline!.Scenes.Single().Title);

        // An outline written the Novel Forge way (by an AI, or pasted) is read; anything else is refused.
        Chapter first = Chapter(project, "ch-01");
        ChapterOutline parsed = ForgeReader.ParseOutline(ForgeExporter.OutlineText(first), "ch-01")!;
        Assert.Equal(ForgeExporter.OutlineText(first), ForgeExporter.OutlineText(new Chapter(first.Title) { ForgeId = "ch-01", Outline = parsed }));
        Assert.Null(ForgeReader.ParseOutline("I'm sorry, I can't plan that.", "ch-01"));
    }

    [Fact]
    public void DraftingASceneChangesOnlyWhatIsBetweenItsMarkers() {
        NovelProject project = Sample();
        Chapter chapter = Chapter(project, "ch-01");
        string text = chapter.Text;

        Assert.Equal("In the pilot's shed she opened the brass case. The needle swung past north, past the harbour mouth, and stopped.\n\nIt was pointing at her own house.",
            DraftStep.SceneText(text, "ch-01", 2).Replace("\r\n", "\n"));
        Assert.Equal("", DraftStep.SceneText(text, "ch-01", 3));

        string replaced = DraftStep.WithScene(text, "ch-01", 2, "She opened the case.\nThe needle moved.");
        (int start, int length) = DraftStep.SceneRange(text, "ch-01", 2)!.Value;
        Assert.Equal("She opened the case.\r\nThe needle moved.", DraftStep.SceneText(replaced, "ch-01", 2));
        // Everything before the scene's opening marker and from its closing marker on is exactly as it was.
        Assert.StartsWith(text[..start], replaced);
        Assert.EndsWith(text[(start + length)..], replaced);
        Assert.Equal(DraftStep.SceneText(text, "ch-01", 1), DraftStep.SceneText(replaced, "ch-01", 1));

        // A scene the chapter has no markers for is added after what is there.
        string added = DraftStep.WithScene(text, "ch-01", 3, "A third scene.");
        Assert.StartsWith(text.TrimEnd(), added);
        Assert.EndsWith("* * *\r\n\r\n<!-- scene:ch-01.s3 -->\r\nA third scene.\r\n<!-- /scene:ch-01.s3 -->", added);

        string skeleton = DraftStep.Skeleton("ch-01", chapter.Outline!);
        Assert.Equal(4, SceneMarker.Find(skeleton).Count);
        Assert.Equal("", DraftStep.SceneText(skeleton, "ch-01", 1));
        Assert.Equal("First.", DraftStep.SceneText(DraftStep.WithScene(skeleton, "ch-01", 1, "First."), "ch-01", 1));
    }

    // =====================================================================
    // Audit
    // =====================================================================

    [Fact]
    public void AnAuditReportsProblemsAndChangesNothing() {
        NovelProject project = Sample();
        Chapter chapter = Chapter(project, "ch-01");
        string before = Everything(project);

        ChapterAudit clean = AuditStep.Run(project, chapter, chapter.Text);

        Assert.Equal(before, Everything(project));
        Assert.Contains("Scene 1 (The Body): written", clean.OutlineAdherence);
        Assert.Contains("Scene 2 (The Compass): written", clean.OutlineAdherence);
        Assert.DoesNotContain(clean.Findings, static finding => finding.Category == "Formatting");
        Assert.Equal("Salt and Count 1.2", clean.Header.Get("Style guide"));

        // A scene that is never closed, one the outline does not plan, a scene with no prose, a name the outline promised.
        chapter.Outline!.Scenes[0].Fields.Set("Present", "CHR-wren-ashby, CHR-kael-ashby, CHR-nobody");
        string broken = DraftStep.WithScene(chapter.Text, "ch-01", 2, "") + "\r\n<!-- scene:ch-01.s9 -->\r\nExtra.\r\n<!-- scene:ch-07.s1 -->x<!-- /scene:ch-07.s1 -->";
        Chapter(project, "ch-00-prologue").IsSynced = false;
        ChapterAudit audit = AuditStep.Run(project, chapter, broken);

        Assert.Contains(audit.Findings, static finding => (finding.Severity == AuditSeverity.Major) && (finding.Location == "ch-01.s9") && finding.Issue.Contains("never closed"));
        Assert.Contains(audit.Findings, static finding => (finding.Location == "ch-01.s9") && finding.Issue.Contains("outline does not plan it"));
        Assert.Contains(audit.Findings, static finding => (finding.Location == "ch-07.s1") && finding.Issue.Contains("not a scene of ch-01"));
        Assert.Contains(audit.Findings, static finding => (finding.Location == "ch-01.s2") && finding.Issue.Contains("no prose for it"));
        Assert.Contains(audit.Findings, static finding => (finding.Location == "ch-01.s1") && finding.Issue.Contains("Kael Ashby"));
        Assert.Contains(audit.Findings, static finding => finding.Issue.Contains("CHR-nobody"));
        Assert.Contains(audit.Findings, static finding => (finding.Category == "Continuity") && finding.Issue.Contains("ch-00-prologue"));
        Assert.Equal(Enumerable.Range(1, audit.Findings.Count), audit.Findings.Select(static finding => finding.Number));
        Assert.StartsWith("Revise before syncing", audit.Verdict);

        // An AI's report, written the Novel Forge way, is read and its findings are added once.
        ChapterAudit fromAi = ForgeReader.ParseAudit(File.ReadAllText(Path.Combine(ForgeImportTests.Sample, "audits", "ch-01.md")), "ch-01")!;
        int count = audit.Findings.Count;
        Assert.Equal(3, AuditStep.Merge(audit, fromAi));
        Assert.Equal(count + 3, audit.Findings.Count);
        Assert.Equal(count + 3, audit.Findings[^1].Number);
        Assert.Contains("Close third", audit.VoiceProfile);
        Assert.Equal(0, AuditStep.Merge(audit, ForgeReader.ParseAudit(File.ReadAllText(Path.Combine(ForgeImportTests.Sample, "audits", "ch-01.md")), "ch-01")));
        Assert.Equal(0, AuditStep.Merge(audit, null));
    }
}