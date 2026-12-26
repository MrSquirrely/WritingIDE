using WritingIDE.Core.Analysis;
using WritingIDE.Core.Grammar;
using WritingIDE.Core.Import;
using WritingIDE.Core.Model;

namespace WritingIDE.Core.Tests;

/// <summary>What the Novel Forge screens are built on: ID links, "mentioned in", hidden scene markers and the Lore reclassify.</summary>
public sealed class ForgeScreensTests {
    private static NovelProject Sample() {
        NovelProject project = new() { Name = "The Salt Road" };
        ForgeImporter.Apply(project, ForgeImporter.Plan(project, ForgeReader.Read(ForgeImportTests.Sample)));
        return project;
    }

    // =====================================================================
    // ID links
    // =====================================================================

    [Fact]
    public void IdsInATextAreFoundInOrderAndOnce() {
        Assert.Equal(
            ["CHR-wren-ashby", "ch-02.s1", "THR-the-dead-mans-coat", "S-POV-1", "ch-00-prologue", "ch-02a-interlude", "LOC-greywater"],
            ForgeLinks.Ids("CHR-wren-ashby (in ch-02.s1) carries THR-the-dead-mans-coat; see S-POV-1, ch-00-prologue and ch-02a-interlude. CHR-wren-ashby again, at LOC-greywater."));
        // Ordinary words with hyphens, and an ID inside a longer word, are not links.
        Assert.Empty(ForgeLinks.Ids("A well-known search-and-rescue; XCHR-a; a touch-up."));
    }

    [Fact]
    public void AnIdResolvesToWhatItNames() {
        NovelProject project = Sample();

        ForgeLink entry = ForgeLinks.Resolve(project, "CHR-wren-ashby");
        Assert.Equal((ForgeLinkKind.Entry, "Wren Ashby", "CHR-wren-ashby \u2014 Wren Ashby", true), (entry.Kind, entry.Name, entry.Label, entry.CanOpen));
        Assert.Same(project.FindEntityByForgeId("CHR-wren-ashby"), entry.Target);
        Assert.Equal(ForgeLinkKind.Thread, ForgeLinks.Resolve(project, project.PlotThreads[0].ForgeId).Kind);
        Assert.Equal(ForgeLinkKind.Arc, ForgeLinks.Resolve(project, project.Arcs[0].ForgeId).Kind);
        Assert.Equal(ForgeLinkKind.StyleRule, ForgeLinks.Resolve(project, "S-DLG-1").Kind);
        ForgeLink chapter = ForgeLinks.Resolve(project, "ch-02a-interlude");
        Assert.Equal(ForgeLinkKind.Chapter, chapter.Kind);
        Assert.Same(project.FindChapter("ch-02a-interlude"), chapter.Target);
        // A scene reference opens its chapter.
        Assert.Same(project.FindChapter("ch-01"), ForgeLinks.Resolve(project, "ch-01.s2").Target);

        ForgeLink broken = ForgeLinks.Resolve(project, "CHR-nobody");
        Assert.True(broken.IsBroken);
        Assert.False(broken.CanOpen);
        Assert.Equal("CHR-nobody (nothing has this ID)", broken.Label);
    }

    [Fact]
    public void AnEntryListsItsLinksAndWhereItIsMentioned() {
        NovelProject project = Sample();
        StoryEntity wren = project.FindEntityByForgeId("CHR-wren-ashby")!;

        IReadOnlyList<ForgeLink> links = ForgeLinks.From(project, wren);
        Assert.DoesNotContain(links, static link => link.Id == "CHR-wren-ashby");
        Assert.Contains(links, static link => (link.Id == "CHR-marrow") && (link.Kind == ForgeLinkKind.Entry));
        Assert.Contains(links, static link => link.Id.StartsWith("ch-", StringComparison.Ordinal) && (link.Kind == ForgeLinkKind.Chapter));

        IReadOnlyList<ForgeMention> mentions = ForgeLinks.MentionedIn(project, wren.ForgeId, wren);
        // Other entries, the outline, the recap and the relationship matrix name her; her own page is left out.
        Assert.DoesNotContain(mentions, mention => ReferenceEquals(mention.Target, wren));
        Assert.Contains(mentions, static mention => mention.Place == ForgePlace.Entry);
        ForgeMention outline = Assert.Single(mentions, static mention => (mention.Place == ForgePlace.Outline) && mention.Where.StartsWith("Outline of ch-01", StringComparison.Ordinal));
        Assert.Same(project.FindChapter("ch-01"), outline.Target);
        Assert.Contains("scene 1", outline.Fields, StringComparison.Ordinal);
        ForgeMention recap = Assert.Single(mentions, static mention => mention.Place == ForgePlace.Recap);
        Assert.Same(project.Recap, recap.Target);
        Assert.Contains(mentions, static mention => (mention.Place == ForgePlace.State) && (mention.Where == "Relationship matrix"));
        // One row per place, however many of its fields name her.
        Assert.Equal(mentions.Count, mentions.Select(static mention => (mention.Place, mention.Where)).Distinct().Count());

        Assert.Empty(ForgeLinks.MentionedIn(project, "CHR-never-used"));
        Assert.Empty(ForgeLinks.MentionedIn(project, ""));
    }

    // =====================================================================
    // Lore reclassify
    // =====================================================================

    [Fact]
    public void ReclassifyingALoreEntryRewritesItsIdWhereverItIsNamed() {
        NovelProject project = new();
        StoryEntity oath = new(EntityKind.Lore, "The Keeper's Oath") { Summary = "Never let it go out.", Notes = "Sworn at the lamp." };
        oath.SetField("Category", "Custom");
        StoryEntity longer = new(EntityKind.Lore, "The Keeper's Oath Book");
        StoryEntity elena = new(EntityKind.Character, "Elena Marsh");
        project.Entities.Add(oath);
        project.Entities.Add(longer);
        project.Entities.Add(elena);
        Assert.Equal(("TRM-the-keepers-oath", "TRM-the-keepers-oath-book"), (oath.ForgeId, longer.ForgeId));
        elena.SetField("Belief / lie", "Bound by TRM-the-keepers-oath, not by TRM-the-keepers-oath-book.");
        elena.Relationships.Add(new EntityRelationship(oath.Id, "sworn to"));
        elena.State.Add(new StateValue("Knowledge", "Has broken TRM-the-keepers-oath once", "ch-01"));
        project.PlotThreads.Add(new PlotThread("The oath") { Description = "Who else swore TRM-the-keepers-oath?" });
        Chapter chapter = new("The Light") { Text = "She thought of TRM-the-keepers-oath.", Outline = new ChapterOutline() };
        chapter.Outline.Scenes.Add(new OutlineScene { Number = 1 });
        chapter.Outline.Scenes[0].Beats.Add(new OutlineBeat("Elena recites TRM-the-keepers-oath."));
        project.Chapters.Add(chapter);
        project.Recap.StorySoFar = "TRM-the-keepers-oath holds.";

        Assert.Equal(EntityKind.Culture, ForgeLinks.SuggestKind(oath));
        StoryEntity moved = ForgeLinks.Reclassify(project, oath, EntityKind.Culture);

        Assert.Equal((EntityKind.Culture, "CUL-the-keepers-oath", "The Keeper's Oath", "Never let it go out.", "Sworn at the lamp."), (moved.Kind, moved.ForgeId, moved.Name, moved.Summary, moved.Notes));
        Assert.Equal("Custom", moved.GetField("Category"));
        Assert.Same(moved, project.FindEntity(oath.Id));
        Assert.Contains("TRM-the-keepers-oath", project.RetiredForgeIds);
        // Named by ID in a field, a state value, a thread, an outline and the recap: all follow. The longer ID is another entry and is left alone.
        Assert.Equal("Bound by CUL-the-keepers-oath, not by TRM-the-keepers-oath-book.", elena.GetField("Belief / lie"));
        Assert.Equal("Has broken CUL-the-keepers-oath once", elena.State[0].Value);
        Assert.Equal("Who else swore CUL-the-keepers-oath?", project.PlotThreads[0].Description);
        Assert.Equal("Elena recites CUL-the-keepers-oath.", chapter.Outline.Scenes[0].Beats[0].Text);
        Assert.Equal("CUL-the-keepers-oath holds.", project.Recap.StorySoFar);
        Assert.Equal("TRM-the-keepers-oath-book", longer.ForgeId);
        // The relationship is by entry, not by ID, and still points at it. The manuscript is never rewritten.
        Assert.Same(moved, project.FindEntity(elena.Relationships[0].TargetId));
        Assert.Equal("She thought of TRM-the-keepers-oath.", chapter.Text);
        Assert.DoesNotContain(ForgeLinks.From(project, elena), static link => link.IsBroken);
    }

    [Theory]
    [InlineData("Magic system", "The Tide-Debt", EntityKind.Rule)]
    [InlineData("Religion", "The Drowned Saints", EntityKind.Culture)]
    [InlineData("History", "The Salt War", EntityKind.Event)]
    [InlineData("Artifact", "The Needle", EntityKind.Item)]
    [InlineData("", "Brine-sick", EntityKind.Term)]
    public void ALoreEntryGetsASuggestedKind(string category, string name, EntityKind expected) {
        StoryEntity entity = new(EntityKind.Lore, name);
        entity.SetField("Category", category);
        Assert.Equal(expected, ForgeLinks.SuggestKind(entity));
    }

    // =====================================================================
    // Scene markers
    // =====================================================================

    [Fact]
    public void SceneMarkersAreFoundAndMaskedWithoutMovingAnything() {
        string text = "<!-- scene:ch-07.s1 -->\r\nThe tide went out.\r\n<!-- /scene:ch-07.s1 -->\r\n\r\n<!--scene:ch-07.s2-->\nShe waited. <!-- not a marker -->\n<!-- /scene:ch-07.s2 -->";

        IReadOnlyList<(int Offset, int Length, string Scene, bool IsClosing)> markers = SceneMarker.Find(text);
        Assert.Equal([("ch-07.s1", false), ("ch-07.s1", true), ("ch-07.s2", false), ("ch-07.s2", true)], markers.Select(static marker => (marker.Scene, marker.IsClosing)));
        Assert.All(markers, marker => Assert.StartsWith("<!--", text.Substring(marker.Offset, marker.Length), StringComparison.Ordinal));
        Assert.All(markers, marker => Assert.EndsWith("-->", text.Substring(marker.Offset, marker.Length), StringComparison.Ordinal));

        string masked = SceneMarker.Mask(text);
        Assert.Equal(text.Length, masked.Length);
        Assert.DoesNotContain("scene:", masked, StringComparison.Ordinal);
        Assert.Equal(text.IndexOf("The tide", StringComparison.Ordinal), masked.IndexOf("The tide", StringComparison.Ordinal));
        Assert.Equal(text.IndexOf("She waited", StringComparison.Ordinal), masked.IndexOf("She waited", StringComparison.Ordinal));
        // Another comment is the writer's own and stays.
        Assert.Contains("<!-- not a marker -->", masked, StringComparison.Ordinal);
        string plain = "No markers here.";
        Assert.Same(plain, SceneMarker.Mask(plain));
    }

    [Fact]
    public void GrammarChecksDoNotSeeSceneMarkers() {
        GrammarEngine engine = new();
        string prose = "The tide went out. She waited by the the wall.";
        string marked = $"<!-- scene:ch-07.s1 -->\n{prose}\n<!-- /scene:ch-07.s1 -->";

        IReadOnlyList<GrammarDiagnostic> plain = engine.Check(prose);
        IReadOnlyList<GrammarDiagnostic> withMarkers = engine.Check(marked);

        // The same findings, each moved by the length of the opening marker line, and none inside a marker.
        int shift = marked.IndexOf(prose, StringComparison.Ordinal);
        Assert.NotEmpty(plain);
        Assert.Equal(plain.Select(diagnostic => (diagnostic.RuleId, diagnostic.Offset + shift, diagnostic.Length)), withMarkers.Select(static diagnostic => (diagnostic.RuleId, diagnostic.Offset, diagnostic.Length)));
        Assert.Equal(plain.Count, engine.Analyze(marked, GrammarOptions.Default).Diagnostics.Count);
    }
}