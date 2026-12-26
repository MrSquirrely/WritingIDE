using System.Text;

using WritingIDE.Core.Import;
using WritingIDE.Core.Model;
using WritingIDE.Core.Persistence;

namespace WritingIDE.Core.Tests;

/// <summary>Importing the invented sample project "The Salt Road" (Samples/SaltRoad), as single files and as folders.</summary>
public sealed class ForgeImportTests : IDisposable {
    internal static readonly string Sample = Path.Combine(AppContext.BaseDirectory, "Samples", "SaltRoad");

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "WritingIDE.Tests", Guid.NewGuid().ToString("N"));

    // =====================================================================
    // Reading
    // =====================================================================

    [Fact]
    public void ReadsEveryPartOfASingleFileProject() {
        ForgeDocument document = ForgeReader.Read(Sample);

        Assert.True(document.IsNovelForge);
        Assert.Equal("The Salt Road", document.Title);
        Assert.Equal(11, document.Files.Count);
        Assert.Equal(
            ["RUL-tide-debt", "LOC-saltgate-harbor", "LOC-the-ledger-house", "CHR-wren-ashby", "CHR-kael-ashby", "CHR-marrow", "CHR-marrow-2", "FAC-the-reckoners",
                "HIS-the-drowned-year", "CUL-lamp-night", "ITM-the-brass-compass", "TRM-greywater", "CHR-old-tam"],
            document.Entities.Select(static entity => entity.ForgeId));
        Assert.Equal(
            [EntityKind.Rule, EntityKind.Place, EntityKind.Place, EntityKind.Character, EntityKind.Character, EntityKind.Character, EntityKind.Character, EntityKind.Faction,
                EntityKind.Event, EntityKind.Culture, EntityKind.Item, EntityKind.Term, EntityKind.Character],
            document.Entities.Select(static entity => entity.Kind));

        // The bible's header, premise, setting and plot fields.
        StoryBible bible = document.Bible!;
        Assert.Equal("Fantasy / low-magic mystery", bible.Header.Get("Genre / Subgenre"));
        Assert.Equal("ch-02", bible.StateAsOf);
        Assert.Equal(["Logline", "Hook / promise of the premise", "Central question", "Themes", "Tone & comps", "Romance spine"], bible.Premise.Select(static field => field.Key));
        Assert.Equal("Cold, close, salt-bitten. <!-- add two comp titles -->", bible.Premise.Get("Tone & comps"));
        Assert.Equal("Saltgate to the Ledger House: one tide on foot along the salt road.", bible.Setting.Get("Travel times"));
        Assert.Equal("Wren throughout, close third; interludes from the ledger.", bible.PlotStructure.Get("POV plan"));
        Assert.Equal(["2026-12-01 \u00B7 bible \u00B7 Created the bible", "2026-12-14 \u00B7 lore \u00B7 Added ITM-the-brass-compass", "2026-12-20 \u00B7 sync \u00B7 Synced ch-02"],
            bible.Changelog.Select(static entry => entry.ToString()));

        // An entry: fields in file order under the labels the file used, the index hook, free text, aliases.
        StoryEntity wren = document.FindEntity("CHR-wren-ashby")!;
        Assert.Equal("Wren Ashby", wren.Name);
        Assert.Equal("A pilot who owes the sea a brother.", wren.Summary);
        Assert.Equal("Wren, Pilot Ashby", wren.Aliases);
        Assert.Equal("Wren was written as a deckhand in the first draft. Keep the rope scar.", wren.Notes);
        Assert.Equal(
            ["Role", "Species / appearance", "Pronouns", "Age", "Want", "Need (internal)", "Wound / lie believed", "Arc", "Voice", "Skills / limits", "Key relationships",
                "Secrets", "Do-not-break", "Story use", "Favourite knot"],
            wren.Attributes.Select(static attribute => attribute.Key));
        // A label written slightly differently is still the Novel Forge field; an unknown one is a custom field.
        Assert.Equal("To get Kael's name out of the ledger.", wren.GetField("Want (external)"));
        Assert.Equal("Bowline", wren.GetField("Favourite knot"));
        Assert.Null(ForgeFields.Canonical(EntityKind.Character, "Favourite knot"));

        // Missing fields are simply absent; a comment placeholder is kept as written and reads as empty.
        StoryEntity kael = document.FindEntity("CHR-kael-ashby")!;
        Assert.Equal(["Role", "Pronouns", "Age", "Want (external)", "Need (internal)", "Key relationships", "Story use"], kael.Attributes.Select(static attribute => attribute.Key));
        Assert.Equal("<!-- to be decided -->", kael.GetField("Need (internal)"));
        Assert.Equal("", ForgeTags.Strip(kael.GetField("Need (internal)")));
        Assert.Equal("CHR-marrow in Saltgate", document.FindEntity("FAC-the-reckoners")!.GetField("Leader(s)"));
        // "Controlled by" is not a label Novel Forge uses for "Who controls it": it is kept as its own field.
        Assert.Equal(("FAC-the-reckoners", ""), (document.FindEntity("LOC-the-ledger-house")!.GetField("Controlled by"), document.FindEntity("LOC-the-ledger-house")!.GetField("Who controls it")));

        // Tags stay in the value.
        Assert.Equal("CHR-wren-ashby (stub from ch-01)", document.FindEntity("ITM-the-brass-compass")!.GetField("Current holder"));
        Assert.Equal(["proposed"], ForgeTags.Split(document.FindEntity("RUL-tide-debt")!.GetField("Known exceptions")).Tags);

        // Two entries with one name keep their own IDs.
        Assert.Equal(["Marrow", "Marrow"], new[] { document.FindEntity("CHR-marrow")!.Name, document.FindEntity("CHR-marrow-2")!.Name });
        Assert.Equal("The harbour master's dog", document.FindEntity("CHR-marrow-2")!.GetField("Role"));

        // Changing state is separate from the fixed facts, with the chapter that last changed each value.
        Assert.Equal(
            [("Location", "LOC-saltgate-harbor", "ch-02"), ("Physical condition", "Bruised ribs", "ch-01"), ("Emotional state", "Wary, sleepless", "ch-02"),
                ("Inventory / carried", "ITM-the-brass-compass", "ch-01"), ("Knows", "The compass points at Kael", "ch-02"),
                ("Doesn't know (yet)", "Who wrote the entry", "ch-00-prologue"), ("Goal right now", "Reach the Ledger House before Marrow", "ch-02")],
            wren.State.Select(static state => (state.Field, state.Value, state.AsOf)));
        Assert.Equal(2, kael.State.Count);
        Assert.Equal(
            [("CHR-wren-ashby \u2194 CHR-kael-ashby", "Close, one-sided honesty", "\u2193", "She hid the compass from him", "ch-02"),
                ("CHR-wren-ashby \u2194 CHR-marrow", "Employer and watched employee", "\u2192", "He asked about the coat", "ch-01")],
            document.RelationshipMatrix.Select(static pair => (pair.Pair, pair.Status, pair.Trend, pair.LastShift, pair.AsOf)));
        Assert.Equal(("The harbour count", "One hull short", "ch-01"), document.WorldState.Select(static world => (world.Element, world.State, world.AsOf)).Single());

        // Threads and arcs.
        Assert.Equal(
            [("THR-the-dead-mans-coat", "Whose coat held the compass?", "ch-01", "The ledger names him in act two", "open"),
                ("THR-one-hull-short", "The count is one hull short.", "ch-01", "It is Kael's boat", "advanced"),
                ("THR-the-bell", "A bell rings with no hand on it.", "ch-00-prologue", "Explained in the interlude", "paid off ch-02a-interlude")],
            document.Threads.Select(static thread => (thread.ForgeId, thread.Description, thread.Planted, thread.PlannedPayoff, thread.ForgeStatus)));
        PlotArc arc = Assert.Single(document.Arcs);
        Assert.Equal(("ARC-main", "The Debt"), (arc.ForgeId, arc.Name));
        Assert.Equal(
            [("Hook", "ch-01", "The compass turns up in a dead man's coat.", "done"), ("Inciting incident", "ch-03", "Wren reads Kael's entry.", "planned"),
                ("Midpoint", "ch-15", "Lamp Night: the harbour learns whose debt it is.", "planned")],
            arc.Beats.Select(static beat => (beat.Name, beat.TargetChapter, beat.Notes, beat.Status)));

        // Text with no place goes to Unsorted, with where it came from.
        UnsortedText appendix = Assert.Single(document.Unsorted);
        Assert.Equal(("story-bible.md \u203A Appendix: Things I cut", "The lighthouse subplot. Keep the keeper's name: Hollis."), (appendix.Source, appendix.Text));

        // An index row with no entry is reported and still imported.
        ForgeProblem problem = Assert.Single(document.Problems);
        Assert.Contains("CHR-old-tam is in the index but has no entry", problem.Message, StringComparison.Ordinal);
        Assert.Equal("A ferryman who has only been mentioned so far.", document.FindEntity("CHR-old-tam")!.Summary);
        Assert.Contains("recent_chapters_in_recap: 3", document.Settings, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadsChaptersOutlinesAndAuditsByChapterId() {
        ForgeDocument document = ForgeReader.Read(Sample);

        // Special chapters sort by their number: prologue first, the interlude after chapter 2.
        Assert.Equal(["ch-00-prologue", "ch-01", "ch-02", "ch-02a-interlude", "ch-03"], document.Chapters.Select(static chapter => chapter.Id));
        Assert.Equal(["Before the Count", "The Coat", "The Needle", "The First Ledger", "The Salt Road"], document.Chapters.Select(static chapter => chapter.Title));

        // Prose: everything after the title line, scene markers and scene break included, exactly as in the file.
        ForgeChapter one = document.Chapters[1];
        string file = File.ReadAllText(Path.Combine(Sample, "chapters", "ch-01.md")).Replace("\r\n", "\n");
        Assert.Equal(file[(file.IndexOf('\n') + 1)..].Trim('\n'), one.Text);
        Assert.StartsWith("<!-- scene:ch-01.s1 -->\nWren saw the coat", one.Text, StringComparison.Ordinal);
        Assert.Contains("<!-- /scene:ch-01.s1 -->\n\n* * *\n\n<!-- scene:ch-01.s2 -->", one.Text, StringComparison.Ordinal);
        Assert.EndsWith("<!-- /scene:ch-01.s2 -->", one.Text, StringComparison.Ordinal);
        // The markers are not prose: they do not count as words.
        Assert.Equal(64, WritingIDE.Core.Analysis.TextStatistics.CountWords(one.Text!));
        Assert.Equal(4, WritingIDE.Core.Analysis.TextStatistics.CountWords("<!-- a note --> two words"));
        Assert.Null(document.Chapters[4].Text);

        ChapterOutline outline = one.Outline!;
        Assert.Equal(OutlineStatus.Drafted, outline.Status);
        Assert.Equal(
            ["Chapter POV(s)", "Story date / time", "Picks up from", "Chapter purpose", "Arc beats served", "Threads", "Target length", "Characters present", "Last updated"],
            outline.Header.Select(static field => field.Key));
        Assert.Equal([(1, "The Body"), (2, "The Compass")], outline.Scenes.Select(static scene => (scene.Number, scene.Title)));
        OutlineScene first = outline.Scenes[0];
        Assert.Equal(("CHR-wren-ashby", "yes-but", "1,200"), (first.PointOfView, first.Outcome, first.Fields.Get("Target words")));
        Assert.Equal(["Wren sees the coat in the water.", "Marrow tells her to leave it.", "She hauls it in anyway."], first.Beats.Select(static beat => beat.Text));
        Assert.Equal(12, first.Fields.Count);
        // A scene with fields missing and one extra.
        Assert.Equal(["POV", "Location / time", "Present", "Scene goal", "Conflict / obstacle", "Turning point", "Outcome", "Exit state", "Weather"],
            outline.Scenes[1].Fields.Select(static field => field.Key));
        Assert.Equal(("The needle swinging toward the house where Kael sleeps.", "Why does it point at him?", "Keep Marrow polite. No explanation of tide-debt yet.", ""),
            (outline.EndsOn, outline.OpenQuestion, outline.DraftingNotes, outline.Unsorted));
        Assert.Equal(OutlineStatus.DraftOutline, document.Chapters[4].Outline!.Status);

        ChapterAudit audit = one.Audit!;
        Assert.Equal("Revise lightly. One continuity slip, two style notes.", audit.Verdict);
        Assert.Equal(("2026-12-06", "story-bible.md, story-recap.md, style-guide.md"), (audit.Header.Get("Audited"), audit.Header.Get("Against")));
        Assert.Equal((0, 1, 2), (audit.Count(AuditSeverity.Critical), audit.Count(AuditSeverity.Major), audit.Count(AuditSeverity.Minor)));
        AuditFinding finding = audit.Findings[0];
        Assert.Equal(
            (1, AuditSeverity.Major, "Continuity", "ch-01.s2 \u00B7 \"The needle swung past north\"", "The bible says the compass has no north mark.", "ITM-the-brass-compass",
                "Say it swung past the harbour mouth only."),
            (finding.Number, finding.Severity, finding.Category, finding.Location, finding.Issue, finding.Source, finding.SuggestedFix));
        Assert.StartsWith("Both scenes present.", audit.OutlineAdherence, StringComparison.Ordinal);
        Assert.Equal("Close third, short sentences. Matches the guide.", audit.VoiceProfile);
        Assert.Equal("- Average sentence length: 11 words\n- Dialogue share: 9%", audit.StyleMetrics);
        Assert.Equal("- /revise ch-01.s2 \"remove the reference to north\"", audit.SuggestedRevisions);
        Assert.Equal("", audit.Unsorted);
    }

    [Fact]
    public void ReadsTheRecapAndTheStyleGuide() {
        ForgeDocument document = ForgeReader.Read(Sample);

        StoryRecap recap = document.Recap!;
        Assert.Equal(("ch-02a-interlude", "412"), (recap.LastSyncedChapter, recap.Header.Get("Total drafted words")));
        Assert.StartsWith("A bell rings in Saltgate", recap.StorySoFar, StringComparison.Ordinal);
        ArcDigest digest = Assert.Single(recap.Digests);
        Assert.Equal(("ch-00-prologue \u2014 Before the count", "The bell rings; a hull goes missing from the count.", "The ledger opens by itself.", "The bell, the missing hull."),
            (digest.Title, digest.Events, digest.Turns, digest.StillLoadBearing));
        Assert.Equal([("ch-01", "The Coat"), ("ch-02", "The Needle"), ("ch-02a-interlude", "The First Ledger")], recap.Chapters.Select(static chapter => (chapter.ChapterId, chapter.Title)));
        Assert.Equal(ForgeFields.RecapChapter, recap.Chapters[0].Fields.Select(static field => field.Key));
        Assert.Equal("The needle swinging toward the house where Kael sleeps.", recap.Chapters[0].EndsOn);
        Assert.Equal(7, recap.Chapters[2].Fields.Count);
        Assert.Equal(["ch-00-prologue", "ch-01", "ch-02", "ch-02a-interlude"], recap.Timeline.Select(static row => row.Chapter));
        Assert.Equal(("Second long tide", "One tide", "LOC-saltgate-harbor", "Wren"),
            (recap.Timeline[2].StoryDate, recap.Timeline[2].Elapsed, recap.Timeline[2].Locations, recap.Timeline[2].PointOfView));
        Assert.Equal([("ch-01", "The harbour has nine bells."), ("ch-01", "Wren's scar is on her left palm."), ("ch-02", "The Ashby kitchen has one window, facing the water.")],
            recap.Flags.Select(static flag => (flag.Chapter, flag.Text)));
        Assert.Equal("", recap.Unsorted);

        StyleGuide guide = document.StyleGuide!;
        Assert.Equal(("Salt and Count", "1.2"), (guide.Name, guide.Header.Get("Version")));
        Assert.Equal(StyleGuide.StandardSections.Select(static section => (section.Number, section.Title)), guide.Sections.Select(static section => (section.Number, section.Title)));
        Assert.Equal(["S-POV-1", "S-POV-2", "S-TNS-1", "S-PAC-1", "S-RHY-1", "S-DLG-1", "S-DLG-3", "S-VOC-1", "S-INT-1", "S-CNT-1", "S-FMT-1"], guide.Rules.Select(static rule => rule.Id));
        Assert.Equal("Person: close third", guide.FindRule("S-POV-1")!.Text);
        Assert.Equal("Stay inside the viewpoint character's senses.", guide.Sections[0].Body);
        Assert.Contains("| Use the sea as a clock | Name an hour |", guide.Sections[9].Body, StringComparison.Ordinal);
        Assert.StartsWith("> The tide went out", guide.Sections[10].Body, StringComparison.Ordinal);
        Assert.Equal("", guide.Unsorted);
        Assert.Equal("", document.StyleGuidePath);
    }

    [Fact]
    public void TheFolderFormsReadTheSameAsTheSingleFiles() {
        string folder = CopySample();
        SplitIntoFolders(folder);
        ForgeDocument single = ForgeReader.Read(Sample);

        ForgeDocument split = ForgeReader.Read(folder);

        Assert.Contains("bible/index.md", split.Files);
        Assert.Contains("recap/ch-02a-interlude.md", split.Files);
        Assert.Contains("style-guide/05-dialogue.md", split.Files);
        Assert.DoesNotContain("story-bible.md", split.Files);
        Assert.Equal(Describe(single), Describe(split));
        Assert.Equal("ch-00-prologue \u2014 Before the count", split.Recap!.Chapters[0].FoldedInto);

        // When both forms are there the folder wins, and the single file is reported as stale.
        File.WriteAllText(Path.Combine(folder, "story-bible.md"), "# Story Bible \u2014 An Old Copy\n\n### CHR-stale \u2014 Stale\n");
        ForgeDocument both = ForgeReader.Read(folder);
        Assert.Null(both.FindEntity("CHR-stale"));
        Assert.Equal("The Salt Road", both.Title);
        Assert.Contains(both.Problems, static problem => (problem.File == "story-bible.md") && problem.Message.Contains("stale", StringComparison.Ordinal));

        // Without an index.md the files of a folder are read in name order.
        File.Delete(Path.Combine(folder, "story-bible.md"));
        File.Move(Path.Combine(folder, "bible", "index.md"), Path.Combine(folder, "bible", "aaa-front.md"));
        ForgeDocument unindexed = ForgeReader.Read(folder);
        Assert.Equal(single.Entities.Select(static entity => entity.ForgeId).Order(), unindexed.Entities.Select(static entity => entity.ForgeId).Order());
        Assert.Equal("ch-02", unindexed.Bible!.StateAsOf);
    }

    [Fact]
    public void ASingleFileOrOneStoreFolderCanBeImportedOnItsOwn() {
        ForgeDocument outline = ForgeReader.Read(Path.Combine(Sample, "outlines", "ch-01.md"));
        ForgeChapter chapter = Assert.Single(outline.Chapters);
        Assert.Equal(("ch-01", "The Coat", 2), (chapter.Id, chapter.Title, chapter.Outline!.Scenes.Count));
        Assert.Null(chapter.Text);
        Assert.Null(outline.Bible);

        ForgeDocument prose = ForgeReader.Read(Path.Combine(Sample, "chapters", "ch-02a-interlude.md"));
        Assert.Equal(("ch-02a-interlude", "The First Ledger"), (prose.Chapters[0].Id, prose.Chapters[0].Title));
        Assert.StartsWith("<!-- scene:ch-02a-interlude.s1 -->", prose.Chapters[0].Text, StringComparison.Ordinal);

        Assert.Equal(11, ForgeReader.Read(Path.Combine(Sample, "style-guide.md")).StyleGuide!.Rules.Count());
        Assert.Equal(3, ForgeReader.Read(Path.Combine(Sample, "story-recap.md")).Recap!.Chapters.Count);
        Assert.Equal(13, ForgeReader.Read(Path.Combine(Sample, "story-bible.md")).Entities.Count);
        Assert.Single(ForgeReader.Read(Path.Combine(Sample, "audits", "ch-01.md")).Chapters, static audited => audited.Audit!.Findings.Count == 3);
        Assert.Equal(4, ForgeReader.Read(Path.Combine(Sample, "chapters")).Chapters.Count);

        // A file renamed away from its usual name is still known by its first heading.
        Directory.CreateDirectory(_directory);
        string renamed = Path.Combine(_directory, "my bible (copy).md");
        File.Copy(Path.Combine(Sample, "story-bible.md"), renamed);
        Assert.Equal(13, ForgeReader.Read(renamed).Entities.Count);

        // Anything else is not Novel Forge: the ordinary importer is offered instead.
        string other = Path.Combine(_directory, "manuscript.md");
        File.WriteAllText(other, "=== CHAPTER: One ===\nIt was a dark and stormy night.\n");
        ForgeDocument unknown = ForgeReader.Read(other);
        Assert.False(unknown.IsNovelForge);
        Assert.True(unknown.IsEmpty);
        Assert.Single(ImportParser.Parse(File.ReadAllText(other)).Chapters);
    }

    [Fact]
    public void VariedAndDamagedFilesLoseNothing() {
        string folder = Path.Combine(_directory, "varied");
        Directory.CreateDirectory(Path.Combine(folder, "chapters"));
        Directory.CreateDirectory(Path.Combine(folder, "outlines"));
        File.WriteAllText(Path.Combine(folder, "story-bible.md"), """
            # Story Bible — Varied

            * **Genre:** Mystery
            - **State as of**: `7`

            A stray paragraph under the header.

            ## 4. Characters

            Cast notes before any entry.

            ### CHR-ana — Ana
            - **role**: Lead
            - **Appearance:** Tall
            - **Leader:** nobody
            - **Wants:** <!-- later -->

            #### Backstory
            Born at sea.

            ### Bo Without An Id
            - **Role:** Friend

            ### CHR-ana — Ana Again
            - **Age:** 30

            ## 8. Dynamic State

            ### STATE: CHR-ghost
            | Field | Value | As of |
            |---|---|---|
            | Location | Nowhere | ch-01 |

            ## 9. Open Threads

            | ID | Setup | Planted | Planned payoff | Status | Owner |
            |---|---|---|---|---|---|
            | THR-a | Who knocked? | 3 | Act two | dormant | Ana |
            | | A thread with no ID | chapter 4 | | open | |

            ## Mood board

            | Colour | Meaning |
            |---|---|
            | Grey | Debt |
            """);
        File.WriteAllText(Path.Combine(folder, "chapters", "7.md"), "No heading here.\n\n<!-- scene:ch-07.s1 -->\nProse.\n<!-- /scene:ch-07.s1 -->\n");
        File.WriteAllText(Path.Combine(folder, "chapters", "ch-99-epilogue.md"), "# After\n\nThe end.\n");
        File.WriteAllText(Path.Combine(folder, "chapters", "notes.md"), "# Loose notes\n\nNot a chapter.\n");
        File.WriteAllText(Path.Combine(folder, "chapters", "ch-08.md"), "");
        File.WriteAllText(Path.Combine(folder, "outlines", "ch-07.md"), """
            # ch-07 — Seven · Beat Sheet

            - **Status:** approved

            Loose line in the header.

            ## Scene 1
            - **POV:** CHR-ana
            - **Beats:** One thing happens.

            A remark under the scene.

            ## Chapter Turn
            - **Ends on:** A door.
            - **Mood:** Grim

            ## Research
            Tide tables.
            """);

        ForgeDocument document = ForgeReader.Read(folder);

        // Loose labels, list marks and colons; the two CHR-ana entries are put together; a sub-heading stays in the notes.
        StoryEntity ana = document.FindEntity("CHR-ana")!;
        Assert.Equal(["role", "Appearance", "Leader", "Wants", "Age"], ana.Attributes.Select(static attribute => attribute.Key));
        Assert.Equal(("Lead", "Tall", "<!-- later -->", "30"), (ana.GetField("Role"), ana.GetField("Species / appearance"), ana.GetField("Want (external)"), ana.GetField("Age")));
        Assert.Equal("#### Backstory\nBorn at sea.", ana.Notes);
        Assert.Equal(("Mystery", "7"), (document.Bible!.Header.Get("Genre / Subgenre"), document.Bible.StateAsOf));
        StoryEntity bo = document.Entities.Single(static entity => entity.Name == "Bo Without An Id");
        Assert.Equal((EntityKind.Character, "", "Friend"), (bo.Kind, bo.ForgeId, bo.GetField("Role")));

        Assert.Equal([("THR-a", "A", "3"), ("", "A thread with no ID", "chapter 4")], document.Threads.Select(static thread => (thread.ForgeId, thread.Name, thread.Planted)));
        Assert.Equal(PlotThreadStatus.Open, document.Threads[0].Status);

        // Chapter IDs from file names, written any way Novel Forge accepts.
        Assert.Equal(["ch-07", "ch-08", "ch-99-epilogue"], document.Chapters.Select(static chapter => chapter.Id));
        Assert.Equal(("Seven", "No heading here.\n\n<!-- scene:ch-07.s1 -->\nProse.\n<!-- /scene:ch-07.s1 -->"), (document.Chapters[0].Title, document.Chapters[0].Text));
        Assert.Equal(("After", "The end."), (document.Chapters[2].Title, document.Chapters[2].Text));
        Assert.Equal("", document.Chapters[1].Text);
        ChapterOutline outline = document.Chapters[0].Outline!;
        Assert.Equal((OutlineStatus.Approved, "A door.", "One thing happens."), (outline.Status, outline.EndsOn, Assert.Single(Assert.Single(outline.Scenes).Beats).Text));
        Assert.Equal("Loose line in the header.\n\n- **Mood:** Grim\n\n## Research\nTide tables.", outline.Unsorted);
        Assert.Equal("A remark under the scene.", outline.Scenes[0].Fields.Get("Notes"));

        // Everything else is in Unsorted, and the problems say why.
        string unsorted = string.Join("\n---\n", document.Unsorted.Select(static text => $"{text.Source}\n{text.Text}"));
        Assert.Contains("A stray paragraph under the header.", unsorted, StringComparison.Ordinal);
        Assert.Contains("Cast notes before any entry.", unsorted, StringComparison.Ordinal);
        Assert.Contains("| Location | Nowhere | ch-01 |", unsorted, StringComparison.Ordinal);
        Assert.Contains("| THR-a | Who knocked? | 3 | Act two | dormant | Ana |", unsorted, StringComparison.Ordinal);
        Assert.Contains("story-bible.md \u203A Mood board\n| Colour | Meaning |\n|---|---|\n| Grey | Debt |", unsorted, StringComparison.Ordinal);
        Assert.Contains("chapters/notes.md\n# Loose notes\n\nNot a chapter.", unsorted, StringComparison.Ordinal);
        string problems = string.Join("\n", document.Problems);
        Assert.Contains("CHR-ana has two entries", problems, StringComparison.Ordinal);
        Assert.Contains("state block for CHR-ghost", problems, StringComparison.Ordinal);
        Assert.Contains("status \"dormant\"", problems, StringComparison.Ordinal);
        Assert.Contains("columns that are not Novel Forge's (Owner)", problems, StringComparison.Ordinal);
        Assert.Contains("chapters/ch-08.md: The file is empty.", problems, StringComparison.Ordinal);
        ForgeProblem unreadable = Assert.Single(document.Problems, static problem => problem.IsUnreadable);
        Assert.Equal("chapters/notes.md", unreadable.File);
    }

    [Fact]
    public void SettingsCanMoveTheChaptersRecapAndStyleGuide() {
        string folder = CopySample();
        string shared = Path.Combine(_directory, "shared-styles");
        Directory.CreateDirectory(shared);
        Directory.Move(Path.Combine(folder, "chapters"), Path.Combine(folder, "manuscript"));
        File.Move(Path.Combine(folder, "story-recap.md"), Path.Combine(folder, "memory.md"));
        File.Move(Path.Combine(folder, "style-guide.md"), Path.Combine(shared, "house.md"));
        File.WriteAllText(Path.Combine(folder, "novel-forge.md"), "- **chapters_dir:** `manuscript`\nrecap_path: memory.md\nstyle_guide_path: ../shared-styles/house.md\n");

        ForgeDocument document = ForgeReader.Read(folder);

        Assert.Equal(4, document.Chapters.Count(static chapter => chapter.Text is not null));
        Assert.Equal(3, document.Recap!.Chapters.Count);
        Assert.Equal(11, document.StyleGuide!.Rules.Count());
        // The guide lives outside the project folder: the import says so, and can keep it linked.
        Assert.Equal(Path.Combine(shared, "house.md"), document.StyleGuidePath);
        NovelProject project = new();
        ForgeImporter.Apply(project, ForgeImporter.Plan(project, document, new ForgeImportOptions { LinkStyleGuide = true }));
        Assert.True(project.StyleGuide!.IsShared);
        Assert.Equal(Path.Combine(shared, "house.md"), project.StyleGuide.ExternalPath);
        // The settings file is kept as written.
        Assert.Equal(File.ReadAllText(Path.Combine(folder, "novel-forge.md")), project.ForgeSettings);
    }

    // =====================================================================
    // Preview
    // =====================================================================

    [Fact]
    public void ThePreviewCountsWhatIsNewAndReportsBrokenReferences() {
        NovelProject project = new();
        string before = ProjectSerializer.Serialize(ProjectSerializer.ToDto(project, static chapter => chapter.Text));

        ForgeImportPlan plan = ForgeImporter.Plan(project, ForgeReader.Read(Sample));

        Assert.True(plan.IsReady);
        Assert.Equal(
            [("Story bible", 1), ("Rule", 1), ("Place", 2), ("Character", 5), ("Faction", 1), ("History", 1), ("Culture", 1), ("Item", 1), ("Term", 1), ("Arc", 1), ("Thread", 3),
                ("Dynamic state", 1), ("Chapter", 5), ("Story recap", 1), ("Style guide", 1), ("Settings", 1), ("Unsorted text", 1)],
            plan.Counts.Select(static count => (count.Type, count.New)));
        Assert.All(plan.Counts, static count => Assert.Equal((0, 0), (count.Updates, count.NameMatches)));
        ForgePlanItem chapter = plan.Items.Single(static item => item.Id == "ch-01");
        Assert.Equal("prose, 64 words; outline, 2 scenes; audit, 3 findings", chapter.Detail);
        Assert.Equal(["Add", "Skip"], chapter.ChoiceNames);
        // IDs that nothing has are reported; the import still goes ahead.
        Assert.Equal(
            ["LOC-the-far-light (in LOC-the-ledger-house, Connected to)", "CHR-nobody (in CHR-kael-ashby, Key relationships)"],
            plan.BrokenReferences.Select(static reference => reference.ToString()));
        Assert.Contains("CHR-old-tam", Assert.Single(plan.Problems).Message, StringComparison.Ordinal);
        Assert.Empty(plan.Unreadable);
        // Working out the preview changes nothing.
        Assert.Equal(before, ProjectSerializer.Serialize(ProjectSerializer.ToDto(project, static chapter => chapter.Text)));
        Assert.False(project.IsDirty);
    }

    // =====================================================================
    // Import
    // =====================================================================

    [Fact]
    public void ImportingIntoANewProjectKeepsEveryIdAndSurvivesSaveAndReload() {
        Directory.CreateDirectory(_directory);
        NovelProject project = new() { FilePath = Path.Combine(_directory, "Salt.novproj"), Name = "Salt" };
        project.Chapters.Add(new Chapter("Chapter 1"));
        ForgeDocument document = ForgeReader.Read(Sample);
        string chapterOne = document.Chapters[1].Text!;

        ForgeImportSummary summary = ForgeImporter.Apply(project, ForgeImporter.Plan(project, document));

        // The placeholder "Chapter 1" (ch-01) is the one chapter that was updated; everything else is new.
        Assert.Equal((26, 1, 0, 1, 2), (summary.Added, summary.Updated, summary.Skipped, summary.UnsortedTexts, summary.BrokenReferences));
        Assert.Null(summary.BackupPath);
        Assert.Equal("26 added, 1 updated, 12 links, 2 broken references, 1 unsorted", summary.ToString());
        Assert.Equal(["ch-00-prologue", "ch-01", "ch-02", "ch-02a-interlude", "ch-03"], project.Chapters.Select(static chapter => chapter.ForgeId));
        Assert.Equal(project.Chapters, summary.Chapters);
        Assert.Equal(["Before the Count", "The Coat", "The Needle", "The First Ledger", "The Salt Road"], project.Chapters.Select(static chapter => chapter.Title));
        Assert.Equal(chapterOne, project.Chapters[1].Text);
        // The recap covers everything up to the interlude: those chapters are synced, and the audited one says so.
        Assert.Equal([ForgeStage.Synced, ForgeStage.Audited, ForgeStage.Synced, ForgeStage.Synced, ForgeStage.Outlined], project.Chapters.Select(NovelProject.GetStage));
        Assert.Equal([ChapterStatus.Draft, ChapterStatus.Draft, ChapterStatus.Draft, ChapterStatus.Draft, ChapterStatus.Outline], project.Chapters.Select(static chapter => chapter.Status));
        Assert.Equal(13, project.Entities.Count);
        Assert.Equal(["CHR-marrow", "CHR-marrow-2"], project.Entities.Where(static entity => entity.Name == "Marrow").Select(static entity => entity.ForgeId));
        Assert.Equal(("Fantasy / low-magic mystery", "A harbour pilot learns the sea keeps accounts, and that her brother's name is still in the book."), (project.Genre, project.Synopsis));

        // ID references became links between entries.
        StoryEntity wren = project.FindEntityByForgeId("CHR-wren-ashby")!;
        Assert.Equal(
            [("CHR-kael-ashby", "brother, pulled from the water ten years ago"), ("CHR-marrow", "employer, not to be trusted")],
            wren.Relationships.Select(relationship => (project.FindEntity(relationship.TargetId)!.ForgeId, relationship.Label)));
        StoryEntity harbor = project.FindEntityByForgeId("LOC-saltgate-harbor")!;
        Assert.Equal(
            [("CHR-marrow", "Who controls it"), ("FAC-the-reckoners", "Who controls it"), ("LOC-the-ledger-house", "Connected to")],
            harbor.Relationships.Select(relationship => (project.FindEntity(relationship.TargetId)!.ForgeId, relationship.Label)));
        // The broken reference made no link and stayed in the field as written.
        StoryEntity kael = project.FindEntityByForgeId("CHR-kael-ashby")!;
        Assert.Equal("CHR-wren-ashby", project.FindEntity(Assert.Single(kael.Relationships).TargetId)!.ForgeId);
        Assert.Contains("CHR-nobody", kael.GetField("Key relationships"), StringComparison.Ordinal);

        // Adding a chapter by hand later renumbers only what is not synced.
        string imported = Describe(project);
        ProjectSerializer.Save(project);
        NovelProject reloaded = ProjectSerializer.Load(project.FilePath);
        Assert.Equal(imported, Describe(reloaded));
        Assert.Equal(chapterOne, reloaded.Chapters[1].Text);
        Assert.Equal(Describe(document), Describe(reloaded, forDocument: true));
        reloaded.Chapters.Add(new Chapter("A new one"));
        Assert.Equal(["ch-00-prologue", "ch-01", "ch-02", "ch-02a-interlude", "ch-03", "ch-04"], reloaded.Chapters.Select(static chapter => chapter.ForgeId));
    }

    [Fact]
    public void ImportingTheSameFolderAgainUpdatesInPlaceAndDuplicatesNothing() {
        Directory.CreateDirectory(_directory);
        NovelProject project = new() { FilePath = Path.Combine(_directory, "Salt.novproj"), Name = "Salt" };
        ForgeImporter.Apply(project, ForgeImporter.Plan(project, ForgeReader.Read(Sample)));
        ProjectSerializer.Save(project);
        string first = Describe(project);

        ForgeImportPlan plan = ForgeImporter.Plan(project, ForgeReader.Read(Sample));
        Assert.All(plan.Items, static item => Assert.Equal(ForgeItemStatus.Update, item.Status));
        Assert.Contains("prose unchanged", plan.Items.Single(static item => item.Id == "ch-01").Detail, StringComparison.Ordinal);
        ForgeImportSummary summary = ForgeImporter.Apply(project, plan);

        Assert.Equal((0, 27, 0, 0, 0), (summary.Added, summary.Updated, summary.Snapshots, summary.Links, summary.UnsortedTexts));
        Assert.Equal(first, Describe(project));
        Assert.Empty(project.RetiredForgeIds);
        // Something was updated, so the saved project was zipped first.
        Assert.Equal(summary.BackupPath, Assert.Single(Directory.GetFiles(Path.Combine(_directory, ProjectMigration.BackupFolder))));
        Assert.Contains("-before-import-", summary.BackupPath, StringComparison.Ordinal);
    }

    [Fact]
    public void ReplacedChapterTextIsSnapshottedFirstAndGoesThroughTheEditor() {
        Directory.CreateDirectory(_directory);
        NovelProject project = new() { FilePath = Path.Combine(_directory, "Salt.novproj"), Name = "Salt" };
        Chapter mine = new("My first chapter") { Text = "Saved text." };
        project.Chapters.Add(mine);
        ProjectSerializer.Save(project);
        Dictionary<Chapter, string> editor = new() { [mine] = "Text typed since the last save." };
        ForgeImportOptions options = new() {
            GetChapterText = chapter => editor.GetValueOrDefault(chapter, chapter.Text),
            SetChapterText = (chapter, text) => editor[chapter] = text
        };

        ForgeImportPlan plan = ForgeImporter.Plan(project, ForgeReader.Read(Path.Combine(Sample, "chapters", "ch-01.md")), options);
        ForgePlanItem item = Assert.Single(plan.Items);
        Assert.Equal((ForgeItemStatus.Update, "Retitles \"My first chapter\"; replaces the prose (64 words); the current text is saved as a snapshot first"), (item.Status, item.Detail));
        ForgeImportSummary summary = ForgeImporter.Apply(project, plan);

        Assert.Equal((0, 1, 1), (summary.Added, summary.Updated, summary.Snapshots));
        Assert.StartsWith("<!-- scene:ch-01.s1 -->", editor[mine], StringComparison.Ordinal);
        Assert.Equal("The Coat", mine.Title);
        // What the writer had, unsaved typing included, is a snapshot of the chapter; the saved project is in the backup zip.
        ChapterSnapshot snapshot = Assert.Single(SnapshotStore.List(_directory, mine.Id));
        Assert.Equal((ForgeImporter.SnapshotLabel, "Text typed since the last save."), (snapshot.Label, SnapshotStore.LoadText(snapshot)));
        Assert.True(File.Exists(summary.BackupPath));

        // Skipping leaves the chapter alone.
        editor[mine] = "Mine again.";
        ForgeImportPlan second = ForgeImporter.Plan(project, ForgeReader.Read(Path.Combine(Sample, "chapters", "ch-01.md")), options);
        second.Items[0].Choice = ForgeChoice.Skip;
        Assert.Equal((0, 0, 1), (ForgeImporter.Apply(project, second) is ForgeImportSummary skipped ? (skipped.Added, skipped.Updated, skipped.Skipped) : default));
        Assert.Equal("Mine again.", editor[mine]);
    }

    [Fact]
    public void ANameMatchWaitsForMergeKeepBothOrSkip() {
        ForgeDocument Read() => ForgeReader.Read(Path.Combine(Sample, "story-bible.md"));
        NovelProject Project() {
            NovelProject project = new();
            StoryEntity kael = new(EntityKind.Character, "kael ashby") { ForgeId = "CHR-kael", Notes = "My own notes." };
            kael.Attributes.Add(new EntityAttribute("Age", "28"));
            kael.Attributes.Add(new EntityAttribute("Goal", "Stay"));
            kael.Attributes.Add(new EntityAttribute("Need (internal)", "To be told the truth"));
            kael.Attributes.Add(new EntityAttribute("Shoe size", "9"));
            project.Entities.Add(kael);
            project.Entities.Add(new StoryEntity(EntityKind.Lore, "Tide-Debt"));
            project.PlotThreads.Add(new PlotThread("The Bell") { ForgeId = "THR-bell", Description = "Mine." });
            return project;
        }

        // Same name, different ID: nothing is decided for the writer, and the import will not run until they choose.
        NovelProject merged = Project();
        ForgeImportPlan plan = ForgeImporter.Plan(merged, Read());
        List<ForgePlanItem> matches = plan.Items.Where(static item => item.Status == ForgeItemStatus.NameMatch).ToList();
        Assert.Equal(["RUL-tide-debt", "CHR-kael-ashby", "THR-the-bell"], matches.Select(static item => item.Id));
        Assert.All(matches, static item => Assert.Null(item.Choice));
        Assert.Equal(["Merge", "Keep both", "Skip"], matches[1].ChoiceNames);
        Assert.Equal("The project has \"kael ashby\" as CHR-kael; state block with 2 values", matches[1].Detail);
        Assert.False(plan.IsReady);
        Assert.Throws<InvalidOperationException>(() => ForgeImporter.Apply(merged, plan));
        Assert.Equal(3, merged.Entities.Count + merged.PlotThreads.Count);

        // Merge: one entry, under the ID the files use; the old ID is retired; nothing the project had is lost.
        matches.ForEach(static item => item.Choice = ForgeChoice.Apply);
        ForgeImporter.Apply(merged, plan);
        StoryEntity kael = Assert.Single(merged.Entities, static entity => entity.Name == "Kael Ashby");
        Assert.Equal("CHR-kael-ashby", kael.ForgeId);
        Assert.Contains("CHR-kael", merged.RetiredForgeIds);
        Assert.Equal(["Age", "Goal", "Need (internal)", "Shoe size", "Role", "Pronouns", "Key relationships", "Story use"], kael.Attributes.Select(static attribute => attribute.Key));
        // The file's value wins, but an empty one or a comment placeholder does not wipe what was there.
        Assert.Equal(("29", "To leave Saltgate.", "To be told the truth", "9"), (kael.GetField("Age"), kael.GetField("Goal"), kael.GetField("Need (internal)"), kael.GetField("Shoe size")));
        Assert.Equal("My own notes.", kael.Notes);
        Assert.Equal(2, kael.State.Count);
        // A legacy Lore entry merged with a rule becomes a rule.
        StoryEntity rule = Assert.Single(merged.Entities, static entity => entity.Name == "Tide-Debt");
        Assert.Equal((EntityKind.Rule, "RUL-tide-debt"), (rule.Kind, rule.ForgeId));
        Assert.Contains("TRM-tide-debt", merged.RetiredForgeIds);
        PlotThread bell = Assert.Single(merged.PlotThreads, static thread => thread.ForgeId == "THR-the-bell");
        Assert.Equal(("The Bell", "A bell rings with no hand on it.", PlotThreadStatus.Resolved, "ch-02a-interlude"), (bell.Name, bell.Description, bell.Status, bell.PaidOffIn));
        Assert.Contains("THR-bell", merged.RetiredForgeIds);
        Assert.Equal(13, merged.Entities.Count);

        // Keep both: the imported one arrives beside the existing one, each with its own ID.
        NovelProject both = Project();
        ForgeImportPlan keep = ForgeImporter.Plan(both, Read());
        keep.Items.Where(static item => item.Status == ForgeItemStatus.NameMatch).ToList().ForEach(static item => item.Choice = ForgeChoice.KeepBoth);
        ForgeImportSummary kept = ForgeImporter.Apply(both, keep);
        Assert.Equal(["CHR-kael", "CHR-kael-ashby"], both.Entities.Where(static entity => entity.Name.Equals("Kael Ashby", StringComparison.OrdinalIgnoreCase)).Select(static entity => entity.ForgeId));
        Assert.Equal(["THR-bell", "THR-the-dead-mans-coat", "THR-one-hull-short", "THR-the-bell"], both.PlotThreads.Select(static thread => thread.ForgeId));
        Assert.Equal((15, 0), (both.Entities.Count, kept.Updated));

        // Skip: the project's own entry is untouched and the imported one is left out.
        NovelProject skipped = Project();
        ForgeImportPlan skip = ForgeImporter.Plan(skipped, Read());
        skip.Items.Where(static item => item.Status == ForgeItemStatus.NameMatch).ToList().ForEach(static item => item.Choice = ForgeChoice.Skip);
        Assert.Equal(3, ForgeImporter.Apply(skipped, skip).Skipped);
        Assert.Null(skipped.FindEntityByForgeId("CHR-kael-ashby"));
        Assert.Equal(("28", "My own notes."), (skipped.FindEntityByForgeId("CHR-kael")!.GetField("Age"), skipped.FindEntityByForgeId("CHR-kael")!.Notes));
        Assert.Equal(13, skipped.Entities.Count);
    }

    [Fact]
    public void InASeriesTheChaptersGoIntoTheChosenBook() {
        NovelProject project = new();
        Book first = project.ConvertToSeries("Book One");
        project.Chapters.Add(new Chapter("Opening") { BookId = first.Id, Text = "Book one, chapter one." });
        Book second = new("Book Two");
        project.Books.Add(second);

        ForgeImportPlan plan = ForgeImporter.Plan(project, ForgeReader.Read(Sample), new ForgeImportOptions { Book = second });
        // Book One has its own ch-01; it is not the one this import means.
        Assert.All(plan.Items.Where(static item => item.Kind == ForgeItemKind.Chapter), static item => Assert.Equal(ForgeItemStatus.New, item.Status));
        ForgeImporter.Apply(project, plan);

        Assert.Equal(("ch-01", "Book one, chapter one."), (project.GetChapters(first).Single().ForgeId, project.GetChapters(first).Single().Text));
        Assert.Equal(["ch-00-prologue", "ch-01", "ch-02", "ch-02a-interlude", "ch-03"], project.GetChapters(second).Select(static chapter => chapter.ForgeId));
    }

    [Fact]
    public void TheOrdinaryImporterStillWorks() {
        ImportDocument document = ImportParser.Parse("=== CHARACTER: Wren Ashby ===\nRole: Pilot\n\n=== CHAPTER: The Coat ===\nWren saw the coat.\n");
        NovelProject project = new();

        ImportSummary summary = ImportApplier.Apply(project, document, ImportConflictMode.Update);

        Assert.Equal((1, 1), (summary.ChaptersAdded, summary.EntitiesAdded));
        Assert.Equal(("CHR-wren-ashby", "Pilot"), (project.Entities[0].ForgeId, project.Entities[0].GetField("Role")));
        Assert.Equal("ch-01", project.Chapters[0].ForgeId);
    }

    // =====================================================================
    // Helpers
    // =====================================================================

    private string CopySample() {
        string target = Path.Combine(_directory, "SaltRoad-" + Guid.NewGuid().ToString("N")[..6]);
        foreach (string file in Directory.EnumerateFiles(Sample, "*", SearchOption.AllDirectories)) {
            string copy = Path.Combine(target, Path.GetRelativePath(Sample, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }
        return target;
    }

    /// <summary>Rewrites the sample's bible, recap and style guide in their folder forms, the way Novel Forge lays them out.</summary>
    private static void SplitIntoFolders(string folder) {
        // bible/: index.md (header, premise, index) and one file per group of sections.
        (string header, Dictionary<string, string> bible) = Sections(Path.Combine(folder, "story-bible.md"), "## ");
        string[] setting = bible["3"].Split("\n### ", 2);
        Write(folder, "bible/index.md", header + bible["0"] + bible["1"]);
        Write(folder, "bible/world.md", "# World\n\n" + bible["2"] + setting[0]);
        Write(folder, "bible/places.md", "# Places\n\n### " + setting[1]);
        Write(folder, "bible/characters.md", bible["4"]);
        Write(folder, "bible/factions.md", bible["5"]);
        Write(folder, "bible/lore.md", bible["6"]);
        Write(folder, "bible/plot.md", bible["7"]);
        Write(folder, "bible/state.md", bible["8"]);
        Write(folder, "bible/threads.md", bible["9"] + bible["10"] + bible["Appendix"]);
        File.Delete(Path.Combine(folder, "story-bible.md"));

        // recap/: index.md (header, Story So Far), digests, one file per synced chapter, timeline, flags.
        (string recapHeader, Dictionary<string, string> recap) = Sections(Path.Combine(folder, "story-recap.md"), "## ");
        Write(folder, "recap/index.md", recapHeader + recap["A"]);
        Write(folder, "recap/digests.md", recap["B"]);
        Write(folder, "recap/timeline.md", recap["D"]);
        Write(folder, "recap/flags.md", recap["E"]);
        foreach (string chapter in recap["C"].Split("\n### ").Skip(1)) {
            string id = chapter[..chapter.IndexOf(' ')];
            Write(folder, $"recap/{id}.md", "# " + chapter);
        }
        // The prologue was folded into a digest: in folder form its file is kept and says so.
        Write(folder, "recap/ch-00-prologue.md", "# ch-00-prologue \u2014 Before the Count\n\n- **Folded into:** ch-00-prologue \u2014 Before the count\n- **Summary:** The bell rings.\n");
        File.Delete(Path.Combine(folder, "story-recap.md"));

        // style-guide/: index.md (header, file list, Do / Don't sheet) and one numbered file per section.
        (string styleHeader, Dictionary<string, string> style) = Sections(Path.Combine(folder, "style-guide.md"), "## ");
        Write(folder, "style-guide/index.md", styleHeader
            + "## Core\n\n- [01-pov.md](01-pov.md)\n- [02-tense.md](02-tense.md)\n\n## Reference\n\n- [11-exemplars.md](11-exemplars.md)\n\n" + style["10"]);
        foreach (StyleSectionInfo section in StyleGuide.StandardSections.Where(static section => section.Number != 10)) {
            // A section file has its own title, with no number: the file name carries it.
            string body = style[section.Number.ToString()];
            Write(folder, $"style-guide/{section.FileName}", $"# {section.Title}\n" + body[body.IndexOf('\n')..]);
        }
        File.Delete(Path.Combine(folder, "style-guide.md"));
    }

    /// <summary>Cuts a file at its "## " headings: the text before the first, and each section under its number or first word.</summary>
    private static (string Header, Dictionary<string, string> Sections) Sections(string path, string mark) {
        string[] parts = ("\n" + File.ReadAllText(path).Replace("\r\n", "\n")).Split("\n" + mark);
        Dictionary<string, string> sections = [];
        foreach (string part in parts.Skip(1)) {
            sections[part[..part.IndexOfAny(['.', ':', ' '])]] = mark + part + "\n";
        }
        return (parts[0].TrimStart('\n') + "\n", sections);
    }

    private static void Write(string folder, string relative, string text) {
        string path = Path.Combine(folder, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text, Encoding.UTF8);
    }

    /// <summary>Everything a document holds, as text, so two readings can be compared. Where a piece of text came from is left out.</summary>
    internal static string Describe(ForgeDocument document) {
        NovelProject project = new();
        ForgeImporter.Apply(project, ForgeImporter.Plan(project, document));
        return Describe(project, forDocument: true);
    }

    internal static string Describe(NovelProject project, bool forDocument = false) {
        StringBuilder text = new();
        void Fields(string title, IEnumerable<EntityAttribute> fields) {
            foreach (EntityAttribute field in fields) {
                text.AppendLine($"{title} | {field.Key} = {field.Value}");
            }
        }
        Fields("bible header", project.Bible.Header);
        Fields("premise", project.Bible.Premise);
        Fields("setting", project.Bible.Setting);
        Fields("plot", project.Bible.PlotStructure);
        foreach (ChangelogEntry entry in project.Bible.Changelog) {
            text.AppendLine($"changelog | {entry}");
        }
        foreach (StoryEntity entity in project.Entities.OrderBy(static entity => entity.ForgeId, StringComparer.Ordinal)) {
            text.AppendLine($"entry | {entity.ForgeId} | {entity.Kind} | {entity.Name} | {entity.Aliases} | {entity.Summary} | {entity.Notes}");
            Fields(entity.ForgeId, entity.Attributes);
            foreach (StateValue state in entity.State) {
                text.AppendLine($"state {entity.ForgeId} | {state.Field} | {state.Value} | {state.AsOf}");
            }
            if (!forDocument) {
                foreach (EntityRelationship relationship in entity.Relationships) {
                    text.AppendLine($"link {entity.ForgeId} | {project.FindEntity(relationship.TargetId)?.ForgeId} | {relationship.Label}");
                }
            }
        }
        foreach (PlotArc arc in project.Arcs) {
            text.AppendLine($"arc | {arc.ForgeId} | {arc.Name}");
            foreach (Beat beat in arc.Beats) {
                text.AppendLine($"beat | {beat.Name} | {beat.TargetChapter} | {beat.Notes} | {beat.Status}");
            }
        }
        foreach (PlotThread thread in project.PlotThreads) {
            text.AppendLine($"thread | {thread.ForgeId} | {thread.Name} | {thread.Description} | {thread.Planted} | {thread.PlannedPayoff} | {thread.ForgeStatus}");
        }
        foreach (RelationshipState pair in project.RelationshipMatrix) {
            text.AppendLine($"pair | {pair.Pair} | {pair.Status} | {pair.Trend} | {pair.LastShift} | {pair.AsOf}");
        }
        foreach (WorldStateValue world in project.WorldState) {
            text.AppendLine($"world | {world.Element} | {world.State} | {world.AsOf}");
        }
        foreach (Chapter chapter in project.Chapters) {
            text.AppendLine($"chapter | {chapter.ForgeId} | {chapter.Title} | {chapter.IsSynced} | {chapter.Text}");
            if (chapter.Outline is ChapterOutline outline) {
                text.AppendLine($"outline | {outline.Status} | {outline.EndsOn} | {outline.OpenQuestion} | {outline.DraftingNotes} | {outline.Unsorted}");
                Fields("outline header", outline.Header);
                foreach (OutlineScene scene in outline.Scenes) {
                    text.AppendLine($"scene | {scene.Number} | {scene.Title} | {string.Join(" / ", scene.Beats.Select(static beat => beat.Text))}");
                    Fields($"scene {scene.Number}", scene.Fields);
                }
            }
            if (chapter.Audit is ChapterAudit audit) {
                text.AppendLine($"audit | {audit.Verdict} | {audit.OutlineAdherence} | {audit.VoiceProfile} | {audit.StyleMetrics} | {audit.SuggestedRevisions} | {audit.Unsorted}");
                Fields("audit header", audit.Header);
                foreach (AuditFinding finding in audit.Findings) {
                    text.AppendLine($"finding | {finding.Number} | {finding.Severity} | {finding.Category} | {finding.Location} | {finding.Issue} | {finding.Source} | {finding.SuggestedFix}");
                }
            }
        }
        Fields("recap header", project.Recap.Header);
        text.AppendLine($"story so far | {project.Recap.StorySoFar} | {project.Recap.Unsorted}");
        foreach (ArcDigest digest in project.Recap.Digests) {
            text.AppendLine($"digest | {digest.Title} | {digest.Events} | {digest.Turns} | {digest.StillLoadBearing}");
        }
        foreach (ChapterRecap chapter in project.Recap.RecentChapters) {
            text.AppendLine($"recap | {chapter.ChapterId} | {chapter.Title}");
            Fields($"recap {chapter.ChapterId}", chapter.Fields);
        }
        foreach (TimelineRow row in project.Recap.Timeline) {
            text.AppendLine($"timeline | {row.Chapter} | {row.StoryDate} | {row.Elapsed} | {row.Locations} | {row.PointOfView}");
        }
        foreach (ContinuityFlag flag in project.Recap.Flags) {
            text.AppendLine($"flag | {flag.Chapter} | {flag.Text}");
        }
        if (project.StyleGuide is StyleGuide guide) {
            Fields("style header", guide.Header);
            foreach (StyleSection section in guide.Sections) {
                text.AppendLine($"style | {section.Number} | {section.Title} | {section.Body} | {string.Join(" / ", section.Rules.Select(static rule => $"{rule.Id} {rule.Text}"))}");
            }
            text.AppendLine($"style unsorted | {guide.Unsorted}");
        }
        foreach (UnsortedText unsorted in project.Unsorted) {
            text.AppendLine($"unsorted | {unsorted.Text}");
        }
        text.AppendLine($"settings | {project.ForgeSettings}");
        return text.ToString();
    }

    public void Dispose() {
        if (Directory.Exists(_directory)) {
            Directory.Delete(_directory, recursive: true);
        }
    }
}