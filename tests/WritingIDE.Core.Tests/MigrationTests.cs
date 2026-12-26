using System.IO.Compression;
using System.Text;

using WritingIDE.Core.Model;
using WritingIDE.Core.Persistence;

namespace WritingIDE.Core.Tests;

/// <summary>Opening a project saved in format version 2, and saving it as version 3 with a backup first.</summary>
public sealed class MigrationTests : IDisposable {
    private const string ChapterOneText = "The wind had been rising since noon.\r\n\r\n* * *\r\n\r\nElena lit the lamp.";
    private const string PrologueText = "Before the storm, there was the sea.";

    // A project file as WritingIDE 1.1 wrote it: no IDs, no Novel Forge data. Two characters share a name.
    private const string VersionTwoProject = """
        {
          "FormatVersion": 2,
          "Kind": "Novel",
          "Name": "Lighthouse",
          "Author": "Test Author",
          "Genre": "Mystery",
          "Synopsis": "A keeper finds a compass that points to the dead.",
          "Notes": "Premise: grief keeps its own light.\nWorld rule: the lamp must never go out.",
          "TargetWordCount": 90000,
          "Books": [],
          "Chapters": [
            { "Id": "11111111-1111-1111-1111-111111111111", "BookId": null, "Title": "Prologue", "File": "Manuscript\\Prologue.txt", "Synopsis": "The sea, before.", "Status": "Final" },
            { "Id": "22222222-2222-2222-2222-222222222222", "BookId": null, "Title": "Chapter 1 - The Light", "File": "Manuscript\\Chapter 1 - The Light.txt", "Synopsis": "Elena finds a compass.", "Status": "Draft", "PointOfView": "Elena Marsh", "StoryDate": "Day 1",
              "Comments": [ { "Id": "33333333-3333-3333-3333-333333333333", "Kind": "PlotThread", "Thread": "44444444-4444-4444-4444-444444444444", "Offset": 0, "Length": 8, "Anchor": "The wind", "Text": "", "Author": "", "Created": "2026-01-02T03:04:05Z", "Resolved": false } ] },
            { "Id": "55555555-5555-5555-5555-555555555555", "BookId": null, "Title": "Chapter 2", "File": "Manuscript\\Chapter 2.txt", "Synopsis": "", "Status": "Outline" },
            { "Id": "66666666-6666-6666-6666-666666666666", "BookId": null, "Title": "Epilogue", "File": "Manuscript\\Epilogue.txt", "Synopsis": "", "Status": "Outline" }
          ],
          "Entities": [
            { "Id": "aaaaaaaa-0000-0000-0000-000000000001", "Kind": "Character", "Name": "Elena Marsh", "Aliases": "Elena, Marsh", "Summary": "Keeper of the Greyhaven light.", "Notes": "Lost her brother in the Great Storm.",
              "Attributes": [ { "Key": "Role", "Value": "Protagonist" }, { "Key": "Age", "Value": "41" }, { "Key": "Appearance", "Value": "Grey eyes" }, { "Key": "Goal", "Value": "Keep the light burning" }, { "Key": "Personality", "Value": "Stubborn" } ],
              "Relationships": [ { "Target": "aaaaaaaa-0000-0000-0000-000000000002", "Label": "sister of" } ], "MapX": 0.25, "MapY": 0.5 },
            { "Id": "aaaaaaaa-0000-0000-0000-000000000002", "Kind": "Character", "Name": "Tobias Marsh", "Aliases": "", "Summary": "Elena's brother.", "Notes": "", "Attributes": [] },
            { "Id": "aaaaaaaa-0000-0000-0000-000000000003", "Kind": "Character", "Name": "Tobias Marsh", "Aliases": "", "Summary": "Their grandfather, the first keeper.", "Notes": "", "Attributes": [] },
            { "Id": "aaaaaaaa-0000-0000-0000-000000000004", "Kind": "Place", "Name": "Greyhaven", "Aliases": "", "Summary": "A fishing village.", "Notes": "", "Attributes": [ { "Key": "Region", "Value": "North coast" } ] },
            { "Id": "aaaaaaaa-0000-0000-0000-000000000005", "Kind": "Item", "Name": "The Compass", "Aliases": "", "Summary": "", "Notes": "", "Attributes": [ { "Key": "Owner", "Value": "Elena Marsh" } ] },
            { "Id": "aaaaaaaa-0000-0000-0000-000000000006", "Kind": "Faction", "Name": "The Harbour Board", "Aliases": "", "Summary": "", "Notes": "", "Attributes": [] },
            { "Id": "aaaaaaaa-0000-0000-0000-000000000007", "Kind": "Event", "Name": "The Great Storm", "Aliases": "", "Summary": "", "Notes": "", "Attributes": [ { "Key": "Date", "Value": "1888" } ] },
            { "Id": "aaaaaaaa-0000-0000-0000-000000000008", "Kind": "Lore", "Name": "The Keeper's Oath", "Aliases": "", "Summary": "", "Notes": "", "Attributes": [ { "Key": "Category", "Value": "Custom" } ] }
          ],
          "Dictionary": [ "Greyhaven" ],
          "DisabledRules": [ "NW3001" ],
          "PlotThreads": [
            { "Id": "44444444-4444-4444-4444-444444444444", "Name": "The compass points out to sea", "Description": "It points to where Tobias died.", "Status": "Open" },
            { "Id": "44444444-4444-4444-4444-444444444445", "Name": "The cut rope", "Description": "", "Status": "Resolved" }
          ],
          "ExtensionData": { "com.example.maps": { "pins": "3" } },
          "DailyWordGoal": 750,
          "BeatSheet": { "Template": "Three-Act Structure", "Beats": [ { "Name": "Hook", "Description": "The opening image.", "Percent": 0, "Chapter": "22222222-2222-2222-2222-222222222222", "Notes": "The compass turns up." } ] }
        }
        """;

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "WritingIDE.Tests", Guid.NewGuid().ToString("N"));

    private string ProjectPath => Path.Combine(_directory, "Lighthouse.novproj");

    private string WriteVersionTwoProject() {
        Directory.CreateDirectory(Path.Combine(_directory, "Manuscript"));
        File.WriteAllText(ProjectPath, VersionTwoProject, Encoding.UTF8);
        File.WriteAllText(Path.Combine(_directory, "Manuscript", "Prologue.txt"), PrologueText, Encoding.UTF8);
        File.WriteAllText(Path.Combine(_directory, "Manuscript", "Chapter 1 - The Light.txt"), ChapterOneText, Encoding.UTF8);
        return ProjectPath;
    }

    [Fact]
    public void AVersionTwoProjectOpensWithIdsAndLosesNothing() {
        NovelProject project = ProjectSerializer.Load(WriteVersionTwoProject());

        Assert.Equal(2, project.LoadedFormatVersion);
        Assert.False(project.IsDirty);
        Assert.Empty(project.LoadWarnings);

        // Every entry has an ID from its name; the second of two with the same name gets a number.
        Assert.Equal(
            ["CHR-elena-marsh", "CHR-tobias-marsh", "CHR-tobias-marsh-2", "LOC-greyhaven", "ITM-the-compass", "FAC-the-harbour-board", "HIS-the-great-storm", "TRM-the-keepers-oath"],
            project.Entities.Select(static entity => entity.ForgeId));
        Assert.Equal(["THR-the-compass-points-out-to-sea", "THR-the-cut-rope"], project.PlotThreads.Select(static thread => thread.ForgeId));
        Assert.Equal("ARC-three-act-structure", project.BeatSheet!.ForgeId);
        Assert.Equal(["ch-00-prologue", "ch-01", "ch-02", "ch-99-epilogue"], project.Chapters.Select(static chapter => chapter.ForgeId));

        // What was there is still there, under the labels it had.
        StoryEntity elena = project.Entities[0];
        Assert.Equal(new Guid("aaaaaaaa-0000-0000-0000-000000000001"), elena.Id);
        Assert.Equal(["Role", "Age", "Appearance", "Goal", "Personality"], elena.Attributes.Select(static attribute => attribute.Key));
        Assert.Equal("Elena, Marsh", elena.Aliases);
        Assert.Equal("Lost her brother in the Great Storm.", elena.Notes);
        Assert.Equal("sister of", Assert.Single(elena.Relationships).Label);
        Assert.Equal(0.25, elena.MapX);
        Assert.Empty(elena.State);
        // Old labels that mean a Novel Forge field are found as that field; the rest are custom fields.
        Assert.Equal("Keep the light burning", elena.GetField("Want (external)"));
        Assert.Equal("Grey eyes", elena.GetField("Species / appearance"));
        Assert.Null(ForgeFields.Canonical(EntityKind.Character, "Personality"));
        Assert.Equal("Elena Marsh", project.Entities[4].GetField("Current holder"));
        Assert.Equal("1888", project.Entities[6].GetField("When"));

        Assert.Equal("Premise: grief keeps its own light.\nWorld rule: the lamp must never go out.", project.Notes);
        Assert.Equal(ChapterOneText, project.Chapters[1].Text);
        Assert.Equal(ChapterStatus.Final, project.Chapters[0].Status);
        Assert.Equal(ForgeStage.Drafted, NovelProject.GetStage(project.Chapters[1]));
        Assert.Equal(ForgeStage.None, NovelProject.GetStage(project.Chapters[2]));
        Assert.Single(project.Chapters[1].Comments);
        Assert.Equal(PlotThreadStatus.Resolved, project.PlotThreads[1].Status);
        Assert.Equal("3", project.ExtensionData["com.example.maps"]["pins"]);
        Assert.Equal(750, project.DailyWordGoal);
        Assert.Equal("The compass turns up.", Assert.Single(project.BeatSheet.Beats).Notes);
        Assert.True(project.Bible.IsEmpty);
        Assert.True(project.Recap.IsEmpty);
        Assert.Null(project.StyleGuide);

        // Opening changes nothing on disk.
        Assert.Equal(VersionTwoProject, File.ReadAllText(ProjectPath));
        Assert.False(Directory.Exists(Path.Combine(_directory, ProjectMigration.BackupFolder)));
    }

    [Fact]
    public void TheFirstSaveBacksUpTheOldProjectThenWritesVersionThree() {
        NovelProject project = ProjectSerializer.Load(WriteVersionTwoProject());
        project.Chapters[1].Text = ChapterOneText + "\r\n\r\nThe compass was warm.";

        ProjectSerializer.Save(project);

        string backup = Assert.Single(Directory.GetFiles(Path.Combine(_directory, ProjectMigration.BackupFolder)));
        Assert.Equal(backup, project.MigrationBackupPath);
        Assert.StartsWith("Lighthouse-v2-", Path.GetFileName(backup), StringComparison.Ordinal);
        using (ZipArchive archive = ZipFile.OpenRead(backup)) {
            Assert.Equal(
                ["Lighthouse.novproj", "Manuscript/Chapter 1 - The Light.txt", "Manuscript/Prologue.txt"],
                archive.Entries.Select(static entry => entry.FullName).Order(StringComparer.Ordinal));
            // The backup holds the project and the manuscript as they were before the save.
            Assert.Equal(VersionTwoProject, ReadEntry(archive, "Lighthouse.novproj"));
            Assert.Equal(ChapterOneText, ReadEntry(archive, "Manuscript/Chapter 1 - The Light.txt"));
            Assert.Equal(PrologueText, ReadEntry(archive, "Manuscript/Prologue.txt"));
        }

        Assert.Equal(ProjectSerializer.CurrentFormatVersion, ProjectMigration.ReadFormatVersion(ProjectPath));
        NovelProject reloaded = ProjectSerializer.Load(ProjectPath);
        Assert.Equal(3, reloaded.LoadedFormatVersion);
        Assert.Equal(project.Entities.Select(static entity => (entity.Id, entity.ForgeId)), reloaded.Entities.Select(static entity => (entity.Id, entity.ForgeId)));
        Assert.Equal(project.Chapters.Select(static chapter => chapter.ForgeId), reloaded.Chapters.Select(static chapter => chapter.ForgeId));
        Assert.Equal(project.PlotThreads.Select(static thread => thread.ForgeId), reloaded.PlotThreads.Select(static thread => thread.ForgeId));
        Assert.Equal("ARC-three-act-structure", reloaded.BeatSheet!.ForgeId);
        Assert.EndsWith("The compass was warm.", reloaded.Chapters[1].Text, StringComparison.Ordinal);

        // Once the file is version 3, saving again makes no further backup.
        reloaded.Author = "Someone Else";
        ProjectSerializer.Save(reloaded);
        Assert.Null(reloaded.MigrationBackupPath);
        Assert.Single(Directory.GetFiles(Path.Combine(_directory, ProjectMigration.BackupFolder)));
    }

    [Fact]
    public void ARecoveredProjectStillBacksUpTheOldFileOnDisk() {
        NovelProject project = ProjectSerializer.Load(WriteVersionTwoProject());

        // What crash recovery does: the whole project, chapter text included, written out and read back. (RecoveryStore
        // itself keeps its folder in a static that other test classes set, so the same two steps are done directly.)
        ProjectSerializer.ProjectFileDto snapshot = ProjectSerializer.Deserialize<ProjectSerializer.ProjectFileDto>(
            ProjectSerializer.Serialize(ProjectSerializer.ToDto(project, static chapter => chapter.Text + " (unsaved)")))!;
        NovelProject recovered = ProjectSerializer.FromDto(snapshot, ProjectPath, static chapter => chapter.Text ?? "");
        Assert.Equal(ProjectSerializer.CurrentFormatVersion, recovered.LoadedFormatVersion);
        Assert.Equal("CHR-tobias-marsh-2", recovered.Entities[2].ForgeId);
        ProjectSerializer.Save(recovered);

        // The snapshot is already version 3, but the file being replaced is not: it is backed up all the same.
        string backup = Assert.Single(Directory.GetFiles(Path.Combine(_directory, ProjectMigration.BackupFolder)));
        using ZipArchive archive = ZipFile.OpenRead(backup);
        Assert.Equal(PrologueText, ReadEntry(archive, "Manuscript/Prologue.txt"));
        Assert.Equal(PrologueText + " (unsaved)", File.ReadAllText(Path.Combine(_directory, "Manuscript", "Prologue.txt")));
    }

    [Fact]
    public void IfTheBackupCannotBeMadeNothingIsWritten() {
        NovelProject project = ProjectSerializer.Load(WriteVersionTwoProject());
        project.Chapters[1].Text = "Overwritten.";
        // A file where the Backups folder should be makes the backup impossible.
        File.WriteAllText(Path.Combine(_directory, ProjectMigration.BackupFolder), "in the way");

        Assert.ThrowsAny<IOException>(() => ProjectSerializer.Save(project));

        Assert.Equal(VersionTwoProject, File.ReadAllText(ProjectPath));
        Assert.Equal(ChapterOneText, File.ReadAllText(Path.Combine(_directory, "Manuscript", "Chapter 1 - The Light.txt")));
    }

    [Fact]
    public void NovelForgeDataRoundTripsThroughTheProjectFile() {
        Directory.CreateDirectory(_directory);
        NovelProject project = new() { FilePath = ProjectPath, Name = "Lighthouse" };
        StoryEntity wren = new(EntityKind.Character, "Wren Ashby");
        wren.Attributes.Add(new EntityAttribute("Want (external)", "Find her brother (proposed)"));
        wren.Attributes.Add(new EntityAttribute("Favourite knot", "Bowline"));
        wren.SetState("Location", "LOC-saltgate-harbor", "ch-06");
        wren.SetState("Knows", "<!-- nothing yet -->", "ch-01");
        project.Entities.Add(wren);
        project.Entities.Add(new StoryEntity(EntityKind.Rule, "Salt Law"));
        project.Entities.Add(new StoryEntity(EntityKind.Culture, "Lamp Night"));
        project.Entities.Add(new StoryEntity(EntityKind.Term, "Greywater"));
        StoryEntity gone = new(EntityKind.Place, "The Old Pier");
        project.Entities.Add(gone);
        project.Entities.Remove(gone);

        project.Bible.Header.Set("Genre / Subgenre", "Fantasy / gaslamp");
        project.Bible.StateAsOf = "ch-06";
        project.Bible.Premise.Set("Central question", "What does the sea keep?");
        project.Bible.Setting.Set("Travel times", "Greyhaven to Saltgate: two days by sail");
        project.Bible.PlotStructure.Set("POV plan", "Wren, close third");
        project.Bible.Changelog.Add(new ChangelogEntry("2026-12-25", "lore", "Added CHR-wren-ashby"));

        PlotArc arc = new("Romance");
        arc.Beats.Add(new Beat { Name = "Meet", TargetChapter = "ch-03", Notes = "On the pier.", Status = "done" });
        project.Arcs.Add(arc);
        PlotThread thread = new("The compass") { Description = "Points out to sea.", Planted = "ch-01", PlannedPayoff = "The wreck, act three" };
        thread.SetForgeStatus("paid off ch-12");
        project.PlotThreads.Add(thread);
        project.RelationshipMatrix.Add(new RelationshipState { Pair = "CHR-wren-ashby \u2194 CHR-kael", Status = "wary allies", Trend = RelationshipState.Rising, LastShift = "He kept her secret", AsOf = "ch-05" });
        project.WorldState.Add(new WorldStateValue { Element = "The harbour", State = "blockaded", AsOf = "ch-04" });

        Chapter one = new("The Light") { Text = "<!-- scene:ch-01.s1 -->\nThe wind had been rising.\n<!-- /scene:ch-01.s1 -->", IsSynced = true };
        ChapterOutline outline = new() { Status = OutlineStatus.Drafted, EndsOn = "The lamp goes out.", OpenQuestion = "Who cut the rope?", DraftingNotes = "Keep it cold.", Unsorted = "## Stray heading\nA line." };
        outline.Header.Set("Chapter POV(s)", "Wren");
        OutlineScene scene = new() { Number = 1, Title = "At the gate" };
        scene.Fields.Set("POV", "Wren");
        scene.Fields.Set("Outcome", OutlineScene.OutcomeYesBut);
        scene.Fields.Set("Weather", "Sleet");
        scene.Beats.Add(new OutlineBeat("Wren reaches the gate."));
        scene.Beats.Add(new OutlineBeat("It is locked."));
        outline.Scenes.Add(scene);
        one.Outline = outline;
        ChapterAudit audit = new() { Verdict = "Revise", OutlineAdherence = "Scene 2 missing.", VoiceProfile = "Close.", StyleMetrics = "Avg sentence 14 words.", SuggestedRevisions = "/revise ch-01.s1 \"tighten\"" };
        audit.Header.Set("Audited", "2026-12-25");
        audit.Findings.Add(new AuditFinding { Number = 1, Severity = AuditSeverity.Critical, Category = "Continuity", Location = "ch-01.s1 \u00B7 \"The wind had been rising\"", Issue = "It was calm in the outline.", Source = "S-POV-1", SuggestedFix = "Cut the wind." });
        one.Audit = audit;
        project.Chapters.Add(one);
        project.Chapters.Add(new Chapter("Interlude") { ForgeId = "ch-01a-interlude" });

        project.Recap.LastSyncedChapter = "ch-01";
        project.Recap.StorySoFar = "Wren finds the compass.";
        project.Recap.Digests.Add(new ArcDigest { Title = "ch-01 to ch-05", Events = "The storm.", Turns = "The compass moves.", StillLoadBearing = "The cut rope." });
        ChapterRecap recap = new() { ChapterId = "ch-01", Title = "The Light", FoldedInto = "ch-01 to ch-05" };
        recap.Fields.Set("Ends on", "The lamp goes out.");
        project.Recap.Chapters.Add(recap);
        project.Recap.Timeline.Add(new TimelineRow { Chapter = "ch-01", StoryDate = "Day 1, dusk", Elapsed = "\u2014", Locations = "LOC-greyhaven", PointOfView = "Wren" });
        project.Recap.Flags.Add(new ContinuityFlag("ch-01", "The inn has three floors."));
        project.Recap.Unsorted = "A note with no home.";

        StyleGuide guide = new() { ExternalPath = @"D:\Styles\house", Unsorted = "Trailing note." };
        guide.Header.Set("Guide name", "House style");
        StyleSection pov = new() { Number = 1, Title = "Point of View & Narrative Distance", Body = "Stay close." };
        pov.Rules.Add(new StyleRule("S-POV-1", "Person: close third"));
        guide.Sections.Add(pov);
        guide.Sections.Add(new StyleSection { Number = 10, Title = "Do / Don't Quick Sheet", Body = "Do: verbs. Don't: adverbs." });
        project.StyleGuide = guide;

        project.Unsorted.Add(new UnsortedText("story-bible.md \u203A 4. Characters", "A paragraph that fitted nowhere."));
        project.ForgeSettings = "chapters_dir: chapters\nrecent_chapters_in_recap: 5\n";

        ProjectSerializer.Save(project);
        NovelProject loaded = ProjectSerializer.Load(ProjectPath);

        Assert.False(loaded.IsDirty);
        Assert.Equal(["CHR-wren-ashby", "RUL-salt-law", "CUL-lamp-night", "TRM-greywater"], loaded.Entities.Select(static entity => entity.ForgeId));
        Assert.Equal([EntityKind.Character, EntityKind.Rule, EntityKind.Culture, EntityKind.Term], loaded.Entities.Select(static entity => entity.Kind));
        Assert.Equal(["LOC-the-old-pier"], loaded.RetiredForgeIds);
        StoryEntity loadedWren = loaded.Entities[0];
        Assert.Equal([("Want (external)", "Find her brother (proposed)"), ("Favourite knot", "Bowline")], loadedWren.Attributes.Select(static attribute => (attribute.Key, attribute.Value)));
        Assert.Equal(
            [("Location", "LOC-saltgate-harbor", "ch-06"), ("Knows", "<!-- nothing yet -->", "ch-01")],
            loadedWren.State.Select(static state => (state.Field, state.Value, state.AsOf)));
        // A retired ID stays retired after a reload.
        StoryEntity pier = new(EntityKind.Place, "The Old Pier");
        loaded.Entities.Add(pier);
        Assert.Equal("LOC-the-old-pier-2", pier.ForgeId);

        Assert.Equal("Fantasy / gaslamp", loaded.Bible.Header.Get("Genre / Subgenre"));
        Assert.Equal("ch-06", loaded.Bible.StateAsOf);
        Assert.Equal("What does the sea keep?", loaded.Bible.Premise.Get("Central question"));
        Assert.Equal("Greyhaven to Saltgate: two days by sail", loaded.Bible.Setting.Get("Travel times"));
        Assert.Equal("Wren, close third", loaded.Bible.PlotStructure.Get("POV plan"));
        Assert.Equal("2026-12-25 \u00B7 lore \u00B7 Added CHR-wren-ashby", Assert.Single(loaded.Bible.Changelog).ToString());

        PlotArc loadedArc = Assert.Single(loaded.Arcs);
        Assert.Equal(("ARC-romance", "Romance"), (loadedArc.ForgeId, loadedArc.Name));
        Beat beat = Assert.Single(loadedArc.Beats);
        Assert.Equal(("Meet", "ch-03", "On the pier.", "done"), (beat.Name, beat.TargetChapter, beat.Notes, beat.Status));
        PlotThread loadedThread = Assert.Single(loaded.PlotThreads);
        Assert.Equal(("THR-the-compass", "ch-01", "The wreck, act three", "paid off ch-12"), (loadedThread.ForgeId, loadedThread.Planted, loadedThread.PlannedPayoff, loadedThread.ForgeStatus));
        RelationshipState pair = Assert.Single(loaded.RelationshipMatrix);
        Assert.Equal(("CHR-wren-ashby \u2194 CHR-kael", "wary allies", "\u2191", "He kept her secret", "ch-05"), (pair.Pair, pair.Status, pair.Trend, pair.LastShift, pair.AsOf));
        WorldStateValue world = Assert.Single(loaded.WorldState);
        Assert.Equal(("The harbour", "blockaded", "ch-04"), (world.Element, world.State, world.AsOf));

        Chapter loadedOne = loaded.Chapters[0];
        Assert.Equal("ch-01", loadedOne.ForgeId);
        Assert.True(loadedOne.IsSynced);
        Assert.Equal(one.Text, loadedOne.Text);
        Assert.Equal(ForgeStage.Audited, NovelProject.GetStage(loadedOne));
        Assert.Equal("ch-01a-interlude", loaded.Chapters[1].ForgeId);
        ChapterOutline loadedOutline = loadedOne.Outline!;
        Assert.Equal(OutlineStatus.Drafted, loadedOutline.Status);
        Assert.Equal(("The lamp goes out.", "Who cut the rope?", "Keep it cold.", "## Stray heading\nA line."), (loadedOutline.EndsOn, loadedOutline.OpenQuestion, loadedOutline.DraftingNotes, loadedOutline.Unsorted));
        Assert.Equal("Wren", loadedOutline.Header.Get("Chapter POV(s)"));
        OutlineScene loadedScene = Assert.Single(loadedOutline.Scenes);
        Assert.Equal((1, "At the gate", "Wren", "yes-but"), (loadedScene.Number, loadedScene.Title, loadedScene.PointOfView, loadedScene.Outcome));
        Assert.Equal(["POV", "Outcome", "Weather"], loadedScene.Fields.Select(static field => field.Key));
        Assert.Equal(["Wren reaches the gate.", "It is locked."], loadedScene.Beats.Select(static item => item.Text));
        ChapterAudit loadedAudit = loadedOne.Audit!;
        Assert.Equal(("Revise", "Scene 2 missing.", "Close.", "Avg sentence 14 words.", "/revise ch-01.s1 \"tighten\""),
            (loadedAudit.Verdict, loadedAudit.OutlineAdherence, loadedAudit.VoiceProfile, loadedAudit.StyleMetrics, loadedAudit.SuggestedRevisions));
        Assert.Equal("2026-12-25", loadedAudit.Header.Get("Audited"));
        AuditFinding finding = Assert.Single(loadedAudit.Findings);
        Assert.Equal((1, AuditSeverity.Critical, "Continuity", "ch-01.s1 \u00B7 \"The wind had been rising\"", "It was calm in the outline.", "S-POV-1", "Cut the wind."),
            (finding.Number, finding.Severity, finding.Category, finding.Location, finding.Issue, finding.Source, finding.SuggestedFix));

        Assert.Equal("ch-01", loaded.Recap.LastSyncedChapter);
        Assert.Equal("Wren finds the compass.", loaded.Recap.StorySoFar);
        ArcDigest digest = Assert.Single(loaded.Recap.Digests);
        Assert.Equal(("ch-01 to ch-05", "The storm.", "The compass moves.", "The cut rope."), (digest.Title, digest.Events, digest.Turns, digest.StillLoadBearing));
        ChapterRecap loadedRecap = loaded.Recap.Find("CH-01")!;
        Assert.Equal(("The Light", "ch-01 to ch-05", "The lamp goes out."), (loadedRecap.Title, loadedRecap.FoldedInto, loadedRecap.EndsOn));
        Assert.Empty(loaded.Recap.RecentChapters);
        TimelineRow row = Assert.Single(loaded.Recap.Timeline);
        Assert.Equal(("ch-01", "Day 1, dusk", "\u2014", "LOC-greyhaven", "Wren"), (row.Chapter, row.StoryDate, row.Elapsed, row.Locations, row.PointOfView));
        ContinuityFlag flag = Assert.Single(loaded.Recap.Flags);
        Assert.Equal(("ch-01", "The inn has three floors."), (flag.Chapter, flag.Text));
        Assert.Equal("A note with no home.", loaded.Recap.Unsorted);

        StyleGuide loadedGuide = loaded.StyleGuide!;
        Assert.True(loadedGuide.IsShared);
        Assert.Equal((@"D:\Styles\house", "Trailing note.", "House style"), (loadedGuide.ExternalPath, loadedGuide.Unsorted, loadedGuide.Name));
        Assert.Equal([(1, "Point of View & Narrative Distance", "Stay close."), (10, "Do / Don't Quick Sheet", "Do: verbs. Don't: adverbs.")],
            loadedGuide.Sections.Select(static section => (section.Number, section.Title, section.Body)));
        Assert.Equal("Person: close third", loadedGuide.FindRule("S-POV-1")!.Text);

        UnsortedText unsorted = Assert.Single(loaded.Unsorted);
        Assert.Equal(("story-bible.md \u203A 4. Characters", "A paragraph that fitted nowhere."), (unsorted.Source, unsorted.Text));
        Assert.Equal("chapters_dir: chapters\nrecent_chapters_in_recap: 5\n", loaded.ForgeSettings);
        // A new project is already in the current format: nothing to back up.
        Assert.False(Directory.Exists(Path.Combine(_directory, ProjectMigration.BackupFolder)));
    }

    [Fact]
    public void AProjectWithoutNovelForgeDataStaysSmall() {
        Directory.CreateDirectory(_directory);
        NovelProject project = new() { FilePath = ProjectPath, Name = "Plain" };
        project.Chapters.Add(new Chapter("One") { Text = "Text." });
        ProjectSerializer.Save(project);

        string json = File.ReadAllText(ProjectPath);
        Assert.Contains("\"FormatVersion\": 3", json, StringComparison.Ordinal);
        foreach (string absent in new[] { "\"Bible\"", "\"Recap\"", "\"StyleGuide\"", "\"Arcs\"", "\"Outline\"", "\"Audit\"", "\"Unsorted\"", "\"RetiredIds\"", "\"Synced\"", "\"State\"" }) {
            Assert.DoesNotContain(absent, json, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AProjectFromANewerVersionOpensWithAWarning() {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(ProjectPath, VersionTwoProject.Replace("\"FormatVersion\": 2", "\"FormatVersion\": 9", StringComparison.Ordinal), Encoding.UTF8);

        NovelProject project = ProjectSerializer.Load(ProjectPath);

        Assert.Contains("newer version of WritingIDE", Assert.Single(project.LoadWarnings), StringComparison.Ordinal);
        Assert.Equal(9, ProjectMigration.ReadFormatVersion(ProjectPath));
        Assert.Null(ProjectMigration.ReadFormatVersion(Path.Combine(_directory, "missing.novproj")));
        // Nothing older is on disk, so saving makes no backup.
        Assert.Null(ProjectMigration.BackUpBeforeUpgrade(ProjectPath));
    }

    private static string ReadEntry(ZipArchive archive, string name) {
        using StreamReader reader = new(archive.GetEntry(name)!.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    public void Dispose() {
        if (Directory.Exists(_directory)) {
            Directory.Delete(_directory, recursive: true);
        }
    }
}