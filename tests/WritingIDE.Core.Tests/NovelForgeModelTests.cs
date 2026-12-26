using WritingIDE.Core.Grammar.Rules;
using WritingIDE.Core.Model;

namespace WritingIDE.Core.Tests;

/// <summary>Novel Forge IDs, loose field labels, value tags, chapter numbering and change tracking.</summary>
public sealed class NovelForgeModelTests {
    [Theory]
    [InlineData("Wren Ashby", "wren-ashby")]
    [InlineData("  The  Salt-Gate Harbor!  ", "the-salt-gate-harbor")]
    [InlineData("Zo\u00EB O'Brien", "zoe-obrien")]
    [InlineData("Dock 9", "dock-9")]
    [InlineData("???", "unnamed")]
    public void SlugsAreLowercaseHyphenated(string name, string expected) {
        Assert.Equal(expected, ForgeId.Slug(name));
    }

    [Fact]
    public void EveryKindHasAPrefixThatReadsBack() {
        Assert.Equal("CHR", ForgeId.Prefix(EntityKind.Character));
        Assert.Equal("LOC", ForgeId.Prefix(EntityKind.Place));
        Assert.Equal("ITM", ForgeId.Prefix(EntityKind.Item));
        Assert.Equal("FAC", ForgeId.Prefix(EntityKind.Faction));
        Assert.Equal("HIS", ForgeId.Prefix(EntityKind.Event));
        Assert.Equal("RUL", ForgeId.Prefix(EntityKind.Rule));
        Assert.Equal("CUL", ForgeId.Prefix(EntityKind.Culture));
        Assert.Equal("TRM", ForgeId.Prefix(EntityKind.Term));
        // Lore has no prefix of its own in Novel Forge.
        Assert.Equal("TRM", ForgeId.Prefix(EntityKind.Lore));

        Assert.True(ForgeId.TryGetKind("HIS", out EntityKind kind));
        Assert.Equal(EntityKind.Event, kind);
        Assert.False(ForgeId.TryGetKind("THR", out _));
        Assert.True(ForgeId.TryParse("CHR-wren-ashby", out string prefix, out string slug));
        Assert.Equal(("CHR", "wren-ashby"), (prefix, slug));
        Assert.False(ForgeId.IsValid("chr-Wren"));

        // The metadata table is indexed by the enum's value: every kind must find its own row.
        foreach (EntityKind each in Enum.GetValues<EntityKind>()) {
            Assert.Equal(each, EntityKindInfo.Get(each).Kind);
        }
    }

    [Fact]
    public void EntitiesGetAnIdFromTheirNameAndDuplicatesGetANumber() {
        NovelProject project = new();
        StoryEntity first = new(EntityKind.Character, "Wren Ashby");
        StoryEntity second = new(EntityKind.Character, "Wren Ashby");
        StoryEntity place = new(EntityKind.Place, "Wren Ashby");
        project.Entities.Add(first);
        project.Entities.Add(second);
        project.Entities.Add(place);

        Assert.Equal("CHR-wren-ashby", first.ForgeId);
        Assert.Equal("CHR-wren-ashby-2", second.ForgeId);
        Assert.Equal("LOC-wren-ashby", place.ForgeId);
        Assert.Same(second, project.FindEntityByForgeId("chr-wren-ashby-2"));
    }

    [Fact]
    public void RenamingNeverChangesAnIdAndADeletedIdIsNeverReused() {
        NovelProject project = new();
        StoryEntity wren = new(EntityKind.Character, "Wren Ashby");
        project.Entities.Add(wren);

        wren.Name = "Wren Marsh";
        Assert.Equal("CHR-wren-ashby", wren.ForgeId);

        project.Entities.Remove(wren);
        Assert.Contains("CHR-wren-ashby", project.RetiredForgeIds);

        StoryEntity again = new(EntityKind.Character, "Wren Ashby");
        project.Entities.Add(again);
        Assert.Equal("CHR-wren-ashby-2", again.ForgeId);

        // Putting the removed element back (an undo) gives it its ID back.
        project.Entities.Add(wren);
        Assert.Equal("CHR-wren-ashby", wren.ForgeId);
        Assert.DoesNotContain("CHR-wren-ashby", project.RetiredForgeIds);
    }

    [Fact]
    public void ThreadsArcsAndTheBeatSheetGetIds() {
        NovelProject project = new();
        PlotThread thread = new("The compass points out to sea");
        project.PlotThreads.Add(thread);
        PlotArc arc = new("Romance");
        project.Arcs.Add(arc);
        project.BeatSheet = BeatTemplate.All[0].Create();

        Assert.Equal("THR-the-compass-points-out-to-sea", thread.ForgeId);
        Assert.Equal("ARC-romance", arc.ForgeId);
        Assert.Equal("ARC-three-act-structure", project.BeatSheet.ForgeId);
        Assert.True(project.IsForgeIdTaken("ARC-three-act-structure"));
    }

    [Fact]
    public void ReclassifyingLoreKeepsEverythingAndRetiresTheOldId() {
        NovelProject project = new();
        StoryEntity lore = new(EntityKind.Lore, "The Salt Law") { Summary = "No fire on the water.", Aliases = "Salt Law" };
        lore.Attributes.Add(new EntityAttribute("Category", "Law"));
        lore.State.Add(new StateValue("Status", "suspended", "ch-03"));
        project.Entities.Add(lore);
        Assert.Equal("TRM-the-salt-law", lore.ForgeId);

        StoryEntity rule = project.ReclassifyEntity(lore, EntityKind.Rule);

        Assert.Equal(EntityKind.Rule, rule.Kind);
        Assert.Equal(lore.Id, rule.Id);
        Assert.Equal("RUL-the-salt-law", rule.ForgeId);
        Assert.Equal("No fire on the water.", rule.Summary);
        Assert.Equal("Law", rule.Attributes.Single(attribute => attribute.Key == "Category").Value);
        Assert.Equal("ch-03", Assert.Single(rule.State).AsOf);
        Assert.Same(rule, Assert.Single(project.Entities));
        Assert.Contains("TRM-the-salt-law", project.RetiredForgeIds);

        // Lore and Term share a prefix, so that move keeps the ID.
        StoryEntity other = new(EntityKind.Lore, "Greywater");
        project.Entities.Add(other);
        Assert.Equal("TRM-greywater", project.ReclassifyEntity(other, EntityKind.Term).ForgeId);
        Assert.DoesNotContain("TRM-greywater", project.RetiredForgeIds);
    }

    [Theory]
    [InlineData("7", "ch-07")]
    [InlineData("ch7", "ch-07")]
    [InlineData("chapter 7", "ch-07")]
    [InlineData("Chapter 12", "ch-12")]
    [InlineData("ch-07", "ch-07")]
    [InlineData("ch-07.md", "ch-07")]
    [InlineData("ch-100", "ch-100")]
    [InlineData("ch-00-prologue", "ch-00-prologue")]
    [InlineData("CH-07a-Interlude", "ch-07a-interlude")]
    [InlineData("ch-99-epilogue", "ch-99-epilogue")]
    public void ChapterIdsAreReadLoosely(string text, string expected) {
        Assert.True(ChapterRef.TryParse(text, out ChapterRef chapter));
        Assert.Equal(expected, chapter.ToString());
    }

    [Fact]
    public void ChaptersSortByNumberThenLetter() {
        string[] ids = ["ch-99-epilogue", "ch-07a-interlude", "ch-10", "ch-07", "ch-00-prologue", "ch-08", "ch-100"];
        List<string> sorted = ids.Select(static id => {
            Assert.True(ChapterRef.TryParse(id, out ChapterRef chapter));
            return chapter;
        }).Order().Select(static chapter => chapter.ToString()).ToList();

        Assert.Equal(["ch-00-prologue", "ch-07", "ch-07a-interlude", "ch-08", "ch-10", "ch-99-epilogue", "ch-100"], sorted);
        Assert.False(ChapterRef.TryParse("the end", out _));
    }

    [Fact]
    public void SceneIdsNameAChapterAndAScene() {
        Assert.True(SceneRef.TryParse("ch-07.s2", out SceneRef scene));
        Assert.Equal(7, scene.Chapter.Number);
        Assert.Equal(2, scene.Scene);
        Assert.Equal("ch-07.s2", scene.ToString());
        Assert.True(SceneRef.TryParse("ch-07a-interlude.s1", out SceneRef interlude));
        Assert.Equal("ch-07a-interlude.s1", interlude.ToString());
        Assert.False(SceneRef.TryParse("ch-07", out _));
    }

    [Fact]
    public void ChaptersAreNumberedInOrderWithSpecialChaptersNamed() {
        NovelProject project = new();
        foreach (string title in new[] { "Prologue", "The Light", "The Compass", "Interlude: The Sea", "The Storm", "Epilogue" }) {
            project.Chapters.Add(new Chapter(title));
        }

        Assert.Equal(["ch-00-prologue", "ch-01", "ch-02", "ch-02a-interlude", "ch-03", "ch-99-epilogue"], project.Chapters.Select(static chapter => chapter.ForgeId));
        Assert.Same(project.Chapters[2], project.FindChapter("chapter 2"));
        Assert.Same(project.Chapters[0], project.FindChapter("ch-00-prologue"));
        Assert.Null(project.FindChapter("ch-08"));
    }

    [Fact]
    public void ReorderingRenumbersOnlyChaptersThatAreNotSynced() {
        NovelProject project = new();
        Chapter one = new("One");
        Chapter two = new("Two");
        Chapter three = new("Three");
        project.Chapters.Add(one);
        project.Chapters.Add(two);
        project.Chapters.Add(three);
        one.IsSynced = true;
        two.IsSynced = true;

        // An unsynced chapter moves freely and takes the number of its new place.
        Chapter four = new("Four");
        project.Chapters.Add(four);
        project.MoveChapter(four, three, after: false);
        Assert.Equal(["ch-01", "ch-02", "ch-03", "ch-04"], project.Chapters.Select(static chapter => chapter.ForgeId));
        Assert.Equal(["One", "Two", "Four", "Three"], project.Chapters.Select(static chapter => chapter.Title));

        // Put in front of a synced chapter, it takes a letter rather than the synced chapter's number.
        project.MoveChapter(four, two, after: false);
        Assert.Equal("ch-01", one.ForgeId);
        Assert.Equal("ch-02", two.ForgeId);
        Assert.Equal("ch-01a", four.ForgeId);
        Assert.Equal("ch-03", three.ForgeId);

        // A synced chapter keeps its ID even out of order, and the project says so.
        project.MoveChapter(one, three, after: true);
        Assert.Equal("ch-01", one.ForgeId);
        Assert.Contains(project.RenumberChapters(), warning => warning.Contains("'One' is synced as ch-01", StringComparison.Ordinal));
    }

    [Fact]
    public void ASeriesNumbersEachBookFromOne() {
        NovelProject series = new();
        Book one = series.ConvertToSeries("Salt");
        Book two = new("Ash");
        series.Books.Add(two);
        Chapter first = new("One") { BookId = one.Id };
        Chapter second = new("Two") { BookId = one.Id };
        Chapter sequel = new("One") { BookId = two.Id };
        series.Chapters.Add(first);
        series.Chapters.Add(second);
        series.Chapters.Add(sequel);

        Assert.Equal(["ch-01", "ch-02", "ch-01"], series.Chapters.Select(static chapter => chapter.ForgeId));
        Assert.Same(sequel, series.FindChapter("ch-01", two));

        series.MoveChapterToEnd(second, two);
        Assert.Equal("ch-02", second.ForgeId);
        Assert.Equal(two.Id, second.BookId);
    }

    [Theory]
    [InlineData(EntityKind.Character, "Want", "Want (external)")]
    [InlineData(EntityKind.Character, "want (External)", "Want (external)")]
    [InlineData(EntityKind.Character, "Goal", "Want (external)")]
    [InlineData(EntityKind.Character, "Appearance", "Species / appearance")]
    [InlineData(EntityKind.Character, "Wound", "Wound / lie believed")]
    [InlineData(EntityKind.Character, "Secret", "Secrets")]
    [InlineData(EntityKind.Character, "Do not break", "Do-not-break")]
    [InlineData(EntityKind.Faction, "Leader", "Leader(s)")]
    [InlineData(EntityKind.Faction, "Purpose", "Purpose / ideology")]
    [InlineData(EntityKind.Item, "Owner", "Current holder")]
    [InlineData(EntityKind.Rule, "Who can / can\u2019t", "Who can / can't")]
    [InlineData(EntityKind.Event, "Date", "When")]
    public void LabelsMatchFieldsLoosely(EntityKind kind, string label, string field) {
        Assert.Equal(field, ForgeFields.Canonical(kind, label));
    }

    [Theory]
    [InlineData(EntityKind.Character, "Personality")]
    [InlineData(EntityKind.Character, "Favourite food")]
    [InlineData(EntityKind.Place, "Region")]
    [InlineData(EntityKind.Item, "Type")]
    [InlineData(EntityKind.Character, "")]
    public void UnknownLabelsAreCustomFields(EntityKind kind, string label) {
        Assert.Null(ForgeFields.Canonical(kind, label));
    }

    [Fact]
    public void FieldsAreFoundUnderWhateverLabelTheyWereSaved() {
        StoryEntity wren = new(EntityKind.Character, "Wren");
        wren.Attributes.Add(new EntityAttribute("Goal", "Find her brother"));
        wren.Attributes.Add(new EntityAttribute("Personality", "Stubborn"));

        Assert.Equal("Find her brother", wren.GetField("Want (external)"));
        wren.SetField("Want (external)", "Leave the island");
        Assert.Equal("Leave the island", wren.Attributes.Single(attribute => attribute.Key == "Goal").Value);
        Assert.Equal(2, wren.Attributes.Count);

        wren.SetField("Voice", "Clipped");
        Assert.Equal("Clipped", wren.Attributes.Single(attribute => attribute.Key == "Voice").Value);

        FieldList header = [new EntityAttribute("Genre", "Fantasy / gaslamp")];
        Assert.Equal("Fantasy / gaslamp", header.Get("Genre / Subgenre"));
        header.Set("State as of (chapter)", "ch-06");
        Assert.Equal("ch-06", header.Get("State as of"));
        Assert.Equal("", header.Get("Target length"));
    }

    [Fact]
    public void TagsAndCommentPlaceholdersAreNotPartOfAValue() {
        (string text, IReadOnlyList<string> tags) = ForgeTags.Split("Harbour master of Saltgate (proposed) (stub from ch-03)");
        Assert.Equal("Harbour master of Saltgate", text);
        Assert.Equal(["proposed", "stub from ch-03"], tags);

        Assert.Equal("41", ForgeTags.Strip("41 (proposed)"));
        Assert.Equal("Wren (the younger)", ForgeTags.Strip("Wren (the younger)"));
        Assert.True(ForgeTags.IsPlaceholder("<!-- one line: what they want -->"));
        Assert.Equal("", ForgeTags.Strip("  <!-- fill in -->  "));
        Assert.False(ForgeTags.IsPlaceholder("Tall <!-- check -->"));
        Assert.Equal("Tall (proposed)", ForgeTags.AddTag("Tall", "proposed"));
        Assert.Equal("Tall (proposed)", ForgeTags.AddTag("Tall (proposed)", "proposed"));
    }

    [Fact]
    public void ContinuityRulesReadNovelForgeLabelsAndIgnoreTags() {
        StoryEntity compass = new(EntityKind.Item, "The Compass");
        compass.Attributes.Add(new EntityAttribute("Current holder", "Wren (proposed)"));
        StoryEntity wren = new(EntityKind.Character, "Wren");
        wren.Attributes.Add(new EntityAttribute("Age", "41 (stub from ch-02)"));
        wren.Attributes.Add(new EntityAttribute("Pronouns", "<!-- she/her? -->"));

        Assert.Equal("Wren", Continuity.Attribute(compass, "Owner", "Belongs to", "Owned by", "Current holder"));
        Assert.Equal("41", Continuity.Attribute(wren, "Age"));
        Assert.Null(Continuity.Attribute(wren, "Pronouns", "Pronoun"));
    }

    [Fact]
    public void StateValuesRecordTheChapterThatChangedThem() {
        StoryEntity wren = new(EntityKind.Character, "Wren");
        wren.SetState("Location", "LOC-greyhaven", "ch-01");
        wren.SetState("Location", "LOC-saltgate-harbor", "ch-06");
        wren.SetState("Knows", "The compass is her brother's", "ch-04");

        Assert.Equal(2, wren.State.Count);
        StateValue location = wren.FindState("location")!;
        Assert.Equal(("LOC-saltgate-harbor", "ch-06"), (location.Value, location.AsOf));
        // State is separate from the fixed facts.
        Assert.Empty(wren.Attributes);
    }

    [Fact]
    public void ThreadStatusesReadAndWriteTheNovelForgeWords() {
        PlotThread thread = new("The compass");
        Assert.Equal("open", thread.ForgeStatus);

        thread.SetForgeStatus("advanced");
        Assert.Equal(PlotThreadStatus.Advanced, thread.Status);

        thread.SetForgeStatus("paid off ch-12");
        Assert.Equal(PlotThreadStatus.Resolved, thread.Status);
        Assert.Equal("ch-12", thread.PaidOffIn);
        Assert.Equal("paid off ch-12", thread.ForgeStatus);

        thread.SetForgeStatus("paid off chapter 7");
        Assert.Equal("paid off ch-07", thread.ForgeStatus);

        thread.Status = PlotThreadStatus.Abandoned;
        Assert.Equal("abandoned", thread.ForgeStatus);
    }

    [Fact]
    public void AChapterMovesThroughTheStages() {
        Chapter chapter = new("One");
        Assert.Equal(ForgeStage.None, NovelProject.GetStage(chapter));

        chapter.Outline = new ChapterOutline();
        Assert.Equal(ForgeStage.Outlined, NovelProject.GetStage(chapter));

        chapter.Text = "The wind had been rising since noon.";
        Assert.Equal(ForgeStage.Drafted, NovelProject.GetStage(chapter));

        chapter.IsSynced = true;
        Assert.Equal(ForgeStage.Synced, NovelProject.GetStage(chapter));

        chapter.Audit = new ChapterAudit();
        Assert.Equal(ForgeStage.Audited, NovelProject.GetStage(chapter));

        Assert.Equal(OutlineStatus.Approved, ChapterOutline.ParseStatus(" Approved "));
        Assert.Equal(OutlineStatus.DraftOutline, ChapterOutline.ParseStatus("draft-outline"));
        Assert.Equal("drafted", ChapterOutline.FormatStatus(OutlineStatus.Drafted));
    }

    [Fact]
    public void StyleRuleIdsArePermanentSoGapsAreNotFilled() {
        StyleGuide guide = new();
        StyleSection pov = new() { Number = 1, Title = "Point of View & Narrative Distance" };
        pov.Rules.Add(new StyleRule("S-POV-1", "Person: close third"));
        pov.Rules.Add(new StyleRule("S-POV-4", "No head-hopping inside a scene"));
        guide.Sections.Add(pov);

        Assert.Equal("S-POV-5", guide.NextRuleId(pov.Info!));
        Assert.Equal("S-TNS-1", guide.NextRuleId(StyleGuide.StandardSections[1]));
        Assert.Equal("Person: close third", guide.FindRule("s-pov-1")!.Text);
        Assert.False(guide.IsShared);
        Assert.Equal(11, StyleGuide.StandardSections.Count);
        Assert.Equal(9, StyleGuide.StandardSections.Count(static section => section.HasRules));
    }

    [Fact]
    public void EditingAnythingNestedMarksTheProjectDirty() {
        NovelProject project = new();
        ChapterOutline outline = new();
        StyleGuide guide = new();
        Chapter chapter = new("One") { Outline = outline };
        OutlineScene scene = new() { Number = 1, Title = "At the gate" };
        scene.Fields.Add(new EntityAttribute("POV", "Wren"));
        outline.Scenes.Add(scene);
        StoryEntity wren = new(EntityKind.Character, "Wren");
        wren.State.Add(new StateValue("Location", "LOC-greyhaven", "ch-01"));
        project.Chapters.Add(chapter);
        project.Entities.Add(wren);
        project.StyleGuide = guide;
        project.Recap.Chapters.Add(new ChapterRecap { ChapterId = "ch-01" });

        void AssertDirties(Action edit) {
            project.IsDirty = false;
            edit();
            Assert.True(project.IsDirty);
        }

        AssertDirties(() => scene.Fields[0].Value = "Kael");
        AssertDirties(() => scene.Beats.Add(new OutlineBeat("Wren reaches the gate.")));
        AssertDirties(() => outline.EndsOn = "The gate closes.");
        AssertDirties(() => chapter.Audit = new ChapterAudit());
        AssertDirties(() => chapter.Audit!.Findings.Add(new AuditFinding { Number = 1, Severity = AuditSeverity.Major }));
        AssertDirties(() => wren.State[0].AsOf = "ch-02");
        AssertDirties(() => guide.Header.Set("Guide name", "House style"));
        AssertDirties(() => project.Recap.Chapters[0].Fields.Set("Ends on", "A knock at the door."));
        AssertDirties(() => project.Recap.StorySoFar = "Wren finds the compass.");
        AssertDirties(() => project.Bible.Premise.Set("Themes", "Grief, salt"));
        AssertDirties(() => project.Bible.Log("lore", "Added CHR-wren"));
        AssertDirties(() => project.WorldState.Add(new WorldStateValue { Element = "The harbour", State = "blockaded", AsOf = "ch-04" }));
        AssertDirties(() => project.WorldState[0].State = "open");
        AssertDirties(() => project.RelationshipMatrix.Add(new RelationshipState { Pair = "CHR-wren \u2194 CHR-kael", Trend = RelationshipState.Rising }));
        AssertDirties(() => project.Unsorted.Add(new UnsortedText("story-bible.md", "A stray paragraph.")));
        AssertDirties(() => project.ForgeSettings = "chapters_dir: chapters");
        AssertDirties(() => chapter.IsSynced = true);

        Assert.Equal(1, chapter.Audit!.Count(AuditSeverity.Major));
        Assert.Equal(0, chapter.Audit.Count(AuditSeverity.Critical));
    }
}