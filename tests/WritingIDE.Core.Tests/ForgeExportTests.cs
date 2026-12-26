using WritingIDE.Core.Export;
using WritingIDE.Core.Import;
using WritingIDE.Core.Model;

namespace WritingIDE.Core.Tests;

/// <summary>Exporting a Novel Forge folder, and the round trip: import the sample, export it, read it again.</summary>
public sealed class ForgeExportTests : IDisposable {
    private static readonly string Sample = ForgeImportTests.Sample;

    private static readonly ForgeExportOptions AllFolders = new() { Bible = ForgeStoreForm.Folder, Recap = ForgeStoreForm.Folder, StyleGuide = ForgeStoreForm.Folder };

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "WritingIDE.Tests", Guid.NewGuid().ToString("N"));

    private static NovelProject Import(string path) {
        NovelProject project = new() { Name = "The Salt Road" };
        ForgeImporter.Apply(project, ForgeImporter.Plan(project, ForgeReader.Read(path)));
        return project;
    }

    private string Export(NovelProject project, string name, ForgeExportOptions? options = null) {
        string folder = Path.Combine(_directory, name);
        ForgeExporter.Write(ForgeExporter.Plan(project, folder, options));
        return folder;
    }

    private static string Text(string folder, string relative) {
        return File.ReadAllText(Path.Combine(folder, relative)).Replace("\r\n", "\n");
    }

    private static IEnumerable<string> Lines(string text) {
        return text.Replace("\r\n", "\n").Split('\n').Select(static line => line.Trim()).Where(static line => line.Length > 0);
    }

    // =====================================================================
    // Round trip
    // =====================================================================

    [Fact]
    public void ImportThenExportKeepsEveryLineOfTheSingleFileProject() {
        NovelProject project = Import(Sample);

        string folder = Export(project, "single");

        Assert.Equal(
            ["audits/ch-01.md", "chapters/ch-00-prologue.md", "chapters/ch-01.md", "chapters/ch-02.md", "chapters/ch-02a-interlude.md", "novel-forge.md", "outlines/ch-01.md",
                "outlines/ch-03.md", "story-bible.md", "story-recap.md", "style-guide.md"],
            Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(folder, file).Replace('\\', '/')).Order(StringComparer.Ordinal));

        // Prose, scene markers, outlines, the audit, the recap, the style guide and the settings come back character for character.
        foreach (string file in new[] { "chapters/ch-00-prologue.md", "chapters/ch-01.md", "chapters/ch-02.md", "chapters/ch-02a-interlude.md", "outlines/ch-01.md", "outlines/ch-03.md",
            "audits/ch-01.md", "story-recap.md", "style-guide.md", "novel-forge.md" }) {
            Assert.Equal(Text(Sample, file), Text(folder, file));
        }

        // The bible is rebuilt from the entries, so a field can move within its entry; but every line of the original is in it.
        string bible = Text(folder, "story-bible.md");
        HashSet<string> exported = new(Lines(bible), StringComparer.Ordinal);
        Assert.DoesNotContain(Lines(Text(Sample, "story-bible.md")), line => !exported.Contains(line));
        // The Index is rebuilt: one row per entry, in section order, including the entry that had only an index row.
        string index = bible[bible.IndexOf("## 0. Index", StringComparison.Ordinal)..bible.IndexOf("## 1. Premise", StringComparison.Ordinal)];
        Assert.Equal(13, index.Split('\n').Count(static line => line.StartsWith("| ", StringComparison.Ordinal)) - 1);
        Assert.Contains("| CHR-marrow-2 | Marrow | Character | The harbour master's dog, who answers to the same name. |", index, StringComparison.Ordinal);
        Assert.Contains("### CHR-old-tam \u2014 Old Tam", bible, StringComparison.Ordinal);
        // Broken references, comment placeholders, tags and the unplaced appendix are still there as written.
        Assert.Contains("CHR-nobody \u2014 the creditor he will not name", bible, StringComparison.Ordinal);
        Assert.Contains("- **Need (internal):** <!-- to be decided -->", bible, StringComparison.Ordinal);
        Assert.Contains("- **Current holder:** CHR-wren-ashby (stub from ch-01)", bible, StringComparison.Ordinal);
        Assert.EndsWith("## Appendix: Things I cut\n\nThe lighthouse subplot. Keep the keeper's name: Hollis.\n", bible, StringComparison.Ordinal);

        // Read again, it is the same project: every ID, field, table row and state value.
        Assert.Equal(ForgeImportTests.Describe(ForgeReader.Read(Sample)), ForgeImportTests.Describe(ForgeReader.Read(folder)));
        Assert.Equal(ForgeImportTests.Describe(project), ForgeImportTests.Describe(Import(folder)));
    }

    [Fact]
    public void TheFolderFormsRoundTripToo() {
        NovelProject project = Import(Sample);

        string folder = Export(project, "folders", AllFolders);

        Assert.Equal(
            ["bible/characters.md", "bible/factions.md", "bible/index.md", "bible/lore.md", "bible/places.md", "bible/plot.md", "bible/state.md", "bible/threads.md", "bible/world.md",
                "recap/ch-01.md", "recap/ch-02.md", "recap/ch-02a-interlude.md", "recap/digests.md", "recap/flags.md", "recap/index.md", "recap/timeline.md",
                "style-guide/01-pov.md", "style-guide/02-tense.md", "style-guide/03-pacing.md", "style-guide/04-rhythm.md", "style-guide/05-dialogue.md", "style-guide/06-vocabulary.md",
                "style-guide/07-interiority.md", "style-guide/08-content.md", "style-guide/09-formatting.md", "style-guide/11-exemplars.md", "style-guide/index.md"],
            Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(folder, file).Replace('\\', '/'))
                .Where(static file => file.StartsWith("bible/", StringComparison.Ordinal) || file.StartsWith("recap/", StringComparison.Ordinal) || file.StartsWith("style-guide/", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal));
        Assert.StartsWith("# Story Bible \u2014 The Salt Road\n\n- **Series / Book:**", Text(folder, "bible/index.md"), StringComparison.Ordinal);
        Assert.Contains("## 0. Index", Text(folder, "bible/index.md"), StringComparison.Ordinal);
        Assert.StartsWith("# Characters\n\n### CHR-wren-ashby \u2014 Wren Ashby\n", Text(folder, "bible/characters.md"), StringComparison.Ordinal);
        Assert.Contains("### STATE: CHR-wren-ashby", Text(folder, "bible/state.md"), StringComparison.Ordinal);
        Assert.Contains("- [05-dialogue.md](05-dialogue.md)", Text(folder, "style-guide/index.md"), StringComparison.Ordinal);
        Assert.Contains("## 10. Do / Don't Quick Sheet", Text(folder, "style-guide/index.md"), StringComparison.Ordinal);
        Assert.Equal("# Dialogue Mechanics\n\n- **S-DLG-1** \"Said\" is the default tag.\n- **S-DLG-3** No adverbs on dialogue tags.\n", Text(folder, "style-guide/05-dialogue.md"));
        Assert.StartsWith("# ch-02 \u2014 The Needle\n\n- **POV:** CHR-wren-ashby\n", Text(folder, "recap/ch-02.md"), StringComparison.Ordinal);

        // The folder forms read back as the same project as the single files.
        ForgeDocument read = ForgeReader.Read(folder);
        Assert.DoesNotContain(read.Problems, static problem => problem.IsUnreadable);
        Assert.Equal(ForgeImportTests.Describe(ForgeReader.Read(Sample)), ForgeImportTests.Describe(read));

        // And going on round and round changes nothing: folder form in, single files out, identical to the first export.
        string single = Export(project, "single");
        string again = Export(Import(folder), "single-again");
        foreach (string file in Directory.EnumerateFiles(single, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(single, file))) {
            Assert.Equal(Text(single, file), Text(again, file));
        }
        string foldersAgain = Export(Import(folder), "folders-again", AllFolders);
        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(folder, file))) {
            Assert.Equal(Text(folder, file), Text(foldersAgain, file));
        }
    }

    [Fact]
    public void AFoldedRecapChapterKeepsItsFileAndItsLine() {
        NovelProject project = Import(Sample);
        ChapterRecap folded = new() { ChapterId = "ch-00-prologue", Title = "Before the Count", FoldedInto = "ch-00-prologue \u2014 Before the count" };
        folded.Fields.Set("Summary", "The bell rings.");
        project.Recap.Chapters.Insert(0, folded);

        string folder = Export(project, "folded", AllFolders);
        Assert.Equal("# ch-00-prologue \u2014 Before the Count\n\n- **Folded into:** ch-00-prologue \u2014 Before the count\n- **Summary:** The bell rings.\n", Text(folder, "recap/ch-00-prologue.md"));
        ChapterRecap read = ForgeReader.Read(folder).Recap!.Find("ch-00-prologue")!;
        Assert.Equal(("ch-00-prologue \u2014 Before the count", "The bell rings."), (read.FoldedInto, read.Fields.Get("Summary")));

        // One file has no separate place for it, so it stays in the chapter list with its line rather than being dropped.
        string single = Export(project, "folded-single");
        Assert.Contains("### ch-00-prologue \u2014 Before the Count\n\n- **Folded into:** ch-00-prologue \u2014 Before the count\n", Text(single, "story-recap.md"), StringComparison.Ordinal);
        Assert.True(ForgeReader.Read(single).Recap!.Find("ch-00-prologue")!.IsFolded);
    }

    [Fact]
    public void VariedAndDamagedFilesSurviveTheRoundTrip() {
        string source = Path.Combine(_directory, "varied");
        Directory.CreateDirectory(Path.Combine(source, "chapters"));
        Directory.CreateDirectory(Path.Combine(source, "outlines"));
        File.WriteAllText(Path.Combine(source, "story-bible.md"), """
            # Story Bible — Varied

            - **Genre:** Mystery

            A stray paragraph under the header.

            ## 4. Characters

            ### CHR-ana — Ana
            - **role**: Lead
            - **Wants:** <!-- later -->
            - **Shoe size:** 7 | wide

            #### Backstory
            Born at sea.

            ### Bo Without An Id
            - **Role:** Friend of CHR-ana and CHR-missing

            ## 8. Dynamic State

            ### STATE: CHR-ghost
            | Field | Value | As of |
            |---|---|---|
            | Location | Nowhere | ch-01 |

            ## 9. Open Threads

            | ID | Setup | Planted | Planned payoff | Status |
            |---|---|---|---|---|
            | THR-a | Who knocked? | ch-03 | Act two | open |

            ## Mood board

            | Colour | Meaning |
            |---|---|
            | Grey | Debt |
            """);
        File.WriteAllText(Path.Combine(source, "chapters", "ch-07.md"), "# ch-07 \u2014 Seven\n\n<!-- scene:ch-07.s1 -->\nProse.\n<!-- /scene:ch-07.s1 -->\n");
        File.WriteAllText(Path.Combine(source, "chapters", "notes.md"), "# Loose notes\n\nNot a chapter.\n");
        File.WriteAllText(Path.Combine(source, "outlines", "ch-07.md"), """
            # ch-07 — Seven · Beat Sheet

            - **Status:** approved

            Loose line in the header.

            ## Scene 1
            - **POV:** CHR-ana
            - **Beats:** One thing happens.

            A remark under the scene.

            ## Chapter Turn
            - **Ends on:** A door.

            ## Research
            Tide tables.
            """);
        NovelProject project = Import(source);

        string folder = Export(project, "varied-out");

        string bible = Text(folder, "story-bible.md");
        // Renamed labels and custom fields under the labels they had; a placeholder as written; a "|" in a value is safe in a table or out of one.
        Assert.Contains("### CHR-ana \u2014 Ana\n\n- **role:** Lead\n- **Wants:** <!-- later -->\n- **Shoe size:** 7 | wide\n\n#### Backstory\nBorn at sea.\n", bible, StringComparison.Ordinal);
        // An entry that had no ID was given one, and keeps it.
        Assert.Contains("### CHR-bo-without-an-id \u2014 Bo Without An Id\n\n- **Role:** Friend of CHR-ana and CHR-missing\n", bible, StringComparison.Ordinal);
        foreach (string kept in new[] { "A stray paragraph under the header.", "| Location | Nowhere | ch-01 |", "## Mood board\n\n| Colour | Meaning |\n|---|---|\n| Grey | Debt |",
            "| THR-a | Who knocked? | ch-03 | Act two | open |" }) {
            Assert.Contains(kept, bible, StringComparison.Ordinal);
        }
        // A file that was no chapter goes back where it was, as it was.
        Assert.Equal("# Loose notes\n\nNot a chapter.\n", Text(folder, "chapters/notes.md"));
        Assert.Equal("# ch-07 \u2014 Seven\n\n<!-- scene:ch-07.s1 -->\nProse.\n<!-- /scene:ch-07.s1 -->\n", Text(folder, "chapters/ch-07.md"));
        string outline = Text(folder, "outlines/ch-07.md");
        Assert.Contains("- **Status:** approved\n\nLoose line in the header.\n\n\n## Research\nTide tables.\n\n## Scene 1\n\n- **POV:** CHR-ana\n- **Notes:** A remark under the scene.\n- **Beats:**\n  1. One thing happens.\n",
            outline, StringComparison.Ordinal);

        // Exporting what was just read back gives the same files: the round trip is stable.
        NovelProject second = Import(folder);
        string again = Export(second, "varied-again");
        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(folder, file))) {
            Assert.Equal(Text(folder, file), Text(again, file));
        }
        Assert.Equal(ForgeImportTests.Describe(ForgeReader.Read(folder)), ForgeImportTests.Describe(ForgeReader.Read(again)));
    }

    // =====================================================================
    // A project made in the app
    // =====================================================================

    [Fact]
    public void AProjectMadeInTheAppExportsAsAFolderNovelForgeCanRead() {
        NovelProject project = new() { Name = "Lighthouse", Notes = "Premise: grief keeps its own light." };
        StoryEntity elena = StoryEntity.CreateWithDefaults(EntityKind.Character, "Elena Marsh");
        elena.Summary = "Keeper of the light.";
        elena.SetField("Role", "Protagonist");
        StoryEntity tobias = new(EntityKind.Character, "Tobias Marsh");
        StoryEntity oath = new(EntityKind.Lore, "The Keeper's Oath") { Summary = "Never let it go out." };
        project.Entities.Add(elena);
        project.Entities.Add(tobias);
        project.Entities.Add(oath);
        elena.Relationships.Add(new EntityRelationship(tobias.Id, "sister of"));
        oath.Relationships.Add(new EntityRelationship(elena.Id, "sworn by"));
        project.PlotThreads.Add(new PlotThread("The cut rope") { Status = PlotThreadStatus.Resolved });
        project.BeatSheet = BeatTemplate.All[0].Create();
        Chapter prologue = new("Prologue") { Text = "Before the storm, there was the sea." };
        Chapter one = new("The Light") { Text = "The wind had been rising since noon.\r\n\r\n* * *\r\n\r\nElena lit the lamp." };
        project.Chapters.Add(prologue);
        project.Chapters.Add(one);
        project.Chapters.Add(new Chapter("Not written yet"));
        project.BeatSheet.Beats[0].ChapterId = one.Id;
        project.BeatSheet.Beats[0].Notes = "The compass turns up.";

        IReadOnlyList<ForgeExportFile> files = ForgeExporter.Build(project);

        Assert.Equal(["story-bible.md", "chapters/ch-00-prologue.md", "chapters/ch-01.md"], files.Select(static file => file.Path));
        string bible = files[0].Content.Replace("\r\n", "\n");
        Assert.StartsWith("# Story Bible \u2014 Lighthouse\n\n## 0. Index\n\n| ID | Name | Type | One-line hook |\n|---|---|---|---|\n| CHR-elena-marsh | Elena Marsh | Character | Keeper of the light. |\n"
            + "| CHR-tobias-marsh | Tobias Marsh | Character |  |\n| TRM-the-keepers-oath | The Keeper's Oath | Term | Never let it go out. |\n", bible, StringComparison.Ordinal);
        // Every Novel Forge field is there, filled or not, and a relationship made in the app is written as one.
        Assert.Contains("### CHR-elena-marsh \u2014 Elena Marsh\n\n- **Role:** Protagonist\n- **Species / appearance:**\n", bible, StringComparison.Ordinal);
        Assert.Contains("- **Key relationships:** CHR-tobias-marsh \u2014 sister of\n", bible, StringComparison.Ordinal);
        Assert.Contains("### TRM-the-keepers-oath \u2014 The Keeper's Oath\n\n- **Related to:** CHR-elena-marsh \u2014 sworn by\n", bible, StringComparison.Ordinal);
        Assert.Contains($"### {project.BeatSheet.ForgeId} \u2014 {project.BeatSheet.Template}\n\n| Beat | Target ch | Summary | Status |\n|---|---|---|---|\n| {project.BeatSheet.Beats[0].Name} | ch-01 | The compass turns up. |  |\n",
            bible, StringComparison.Ordinal);
        Assert.Contains("| THR-the-cut-rope | The cut rope |  |  | paid off |", bible, StringComparison.Ordinal);
        Assert.Contains("## Project Notes\n\nPremise: grief keeps its own light.\n", bible, StringComparison.Ordinal);

        // Scenes get their markers in the exported file, with the break between them; the project's own text is untouched.
        Assert.Equal("# ch-00-prologue \u2014 Prologue\n\n<!-- scene:ch-00-prologue.s1 -->\nBefore the storm, there was the sea.\n<!-- /scene:ch-00-prologue.s1 -->\n", files[1].Content);
        Assert.Equal(
            "# ch-01 \u2014 The Light\n\n<!-- scene:ch-01.s1 -->\nThe wind had been rising since noon.\n<!-- /scene:ch-01.s1 -->\n\n* * *\n\n<!-- scene:ch-01.s2 -->\nElena lit the lamp.\n<!-- /scene:ch-01.s2 -->\n",
            files[2].Content);
        Assert.DoesNotContain("scene:", one.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("<!-- scene", ForgeExporter.Build(project, new ForgeExportOptions { AddSceneMarkers = false })[2].Content, StringComparison.Ordinal);

        // Read back, it is a Novel Forge project with the same IDs.
        string folder = Export(project, "native");
        ForgeDocument read = ForgeReader.Read(folder);
        Assert.Empty(read.Problems);
        Assert.Equal(["CHR-elena-marsh", "CHR-tobias-marsh", "TRM-the-keepers-oath"], read.Entities.Select(static entity => entity.ForgeId));
        Assert.Equal(["ch-00-prologue", "ch-01"], read.Chapters.Select(static chapter => chapter.Id));
        Assert.Equal(project.BeatSheet.Beats.Select(static beat => beat.Name), read.Arcs.Single().Beats.Select(static beat => beat.Name));
        Assert.Empty(ForgeImporter.Plan(new NovelProject(), read).BrokenReferences);
    }

    [Fact]
    public void InASeriesOneBookIsExportedWithTheWholeBible() {
        NovelProject project = new() { Name = "The Tide Ledger" };
        Book first = project.ConvertToSeries("The Salt Road");
        Book second = new("The Ledger House");
        project.Books.Add(second);
        project.Chapters.Add(new Chapter("Opening") { BookId = first.Id, Text = "Book one." });
        project.Chapters.Add(new Chapter("Return") { BookId = second.Id, Text = "Book two." });
        project.Entities.Add(new StoryEntity(EntityKind.Character, "Wren Ashby"));

        IReadOnlyList<ForgeExportFile> files = ForgeExporter.Build(project, new ForgeExportOptions { Book = second });

        Assert.Equal(["story-bible.md", "chapters/ch-01.md"], files.Select(static file => file.Path));
        Assert.StartsWith("# Story Bible \u2014 The Ledger House\n", files[0].Content, StringComparison.Ordinal);
        Assert.Contains("CHR-wren-ashby", files[0].Content, StringComparison.Ordinal);
        Assert.Contains("Book two.", files[1].Content, StringComparison.Ordinal);
    }

    // =====================================================================
    // Writing into a folder that is already there
    // =====================================================================

    [Fact]
    public void AFileIsArchivedBeforeItIsReplacedAndTheSettingsFileIsNeverEdited() {
        NovelProject project = Import(Sample);
        string folder = Export(project, "out");

        // Nothing changed: nothing is written, nothing archived.
        ForgeExportPlan same = ForgeExporter.Plan(project, folder);
        Assert.All(same.Files, static file => Assert.Equal(ForgeFileState.Unchanged, file.State));
        ForgeExportResult nothing = ForgeExporter.Write(same);
        Assert.Equal((0, 10, 0, (string?)null), (nothing.Written, nothing.Unchanged, nothing.Archived, nothing.ArchiveFolder));
        Assert.False(Directory.Exists(Path.Combine(folder, ".novel-forge")));

        // The author edits files in the folder; the project changes too.
        string edited = Text(folder, "chapters/ch-02.md") + "\nA line added outside the app.\n";
        File.WriteAllText(Path.Combine(folder, "chapters", "ch-02.md"), edited);
        File.WriteAllText(Path.Combine(folder, "novel-forge.md"), "recap_path: story-recap.md\ntarget_chapter_length: 9999\n");
        project.FindEntityByForgeId("CHR-wren-ashby")!.SetField("Age", "35");
        project.ForgeSettings = "something else entirely";

        ForgeExportPlan plan = ForgeExporter.Plan(project, folder);
        Assert.Equal(["chapters/ch-02.md", "story-bible.md"], plan.Files.Where(static file => file.State == ForgeFileState.Changed).Select(static file => file.Path).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(plan.Files, static file => file.Path == "novel-forge.md");
        ForgeExportResult result = ForgeExporter.Write(plan);

        Assert.Equal((2, 8, 2), (result.Written, result.Unchanged, result.Archived));
        Assert.Equal("2 written, 8 unchanged, 2 archived first", result.ToString());
        Assert.StartsWith(Path.Combine(folder, ".novel-forge", "archive"), result.ArchiveFolder, StringComparison.Ordinal);
        // What was there is in the archive; the folder has the project's version.
        Assert.Equal(edited, Text(result.ArchiveFolder!, "chapters/ch-02.md"));
        Assert.Contains("- **Age:** 34", Text(result.ArchiveFolder!, "story-bible.md"), StringComparison.Ordinal);
        Assert.Contains("- **Age:** 35", Text(folder, "story-bible.md"), StringComparison.Ordinal);
        Assert.DoesNotContain("A line added outside the app.", Text(folder, "chapters/ch-02.md"), StringComparison.Ordinal);
        Assert.Equal("recap_path: story-recap.md\ntarget_chapter_length: 9999\n", Text(folder, "novel-forge.md"));
        // The archive is not read as part of the project.
        Assert.Equal(11, ForgeReader.Read(folder).Files.Count);
    }

    [Fact]
    public void ChangingFormMovesTheOtherFormIntoTheArchive() {
        NovelProject project = Import(Sample);
        string folder = Export(project, "forms");
        File.WriteAllText(Path.Combine(folder, "novel-forge.md"), "chapters_dir: manuscript\n");

        ForgeExportPlan plan = ForgeExporter.Plan(project, folder, AllFolders);
        Assert.Equal(["story-bible.md", "story-recap.md", "style-guide.md"], plan.Stale);
        ForgeExportResult result = ForgeExporter.Write(plan);

        // Novel Forge reads the folder when both forms exist, so the single files must not stay behind looking current.
        Assert.False(File.Exists(Path.Combine(folder, "story-bible.md")));
        Assert.True(File.Exists(Path.Combine(result.ArchiveFolder!, "story-bible.md")));
        Assert.True(File.Exists(Path.Combine(folder, "bible", "index.md")));
        // The folder's own settings say where chapters go.
        Assert.True(File.Exists(Path.Combine(folder, "manuscript", "ch-01.md")));
        Assert.Equal(ForgeImportTests.Describe(ForgeReader.Read(Sample)).Replace("chapters_dir: chapters", "chapters_dir: manuscript", StringComparison.Ordinal).Split("settings |")[0],
            ForgeImportTests.Describe(ForgeReader.Read(folder)).Split("settings |")[0]);

        // And back again: the folders go to the archive, and a stray file in one is pointed out, not deleted.
        ForgeExportPlan back = ForgeExporter.Plan(project, folder);
        Assert.Equal(["bible/", "recap/", "style-guide/"], back.Stale);
        ForgeExportResult second = ForgeExporter.Write(back);
        Assert.False(Directory.Exists(Path.Combine(folder, "bible")));
        Assert.True(File.Exists(Path.Combine(second.ArchiveFolder!, "bible", "characters.md")));
        Assert.DoesNotContain(ForgeReader.Read(folder).Problems, static problem => problem.Message.Contains("stale", StringComparison.Ordinal));

        ForgeExporter.Write(ForgeExporter.Plan(project, folder, AllFolders));
        File.WriteAllText(Path.Combine(folder, "bible", "my-own-notes.md"), "Mine.");
        ForgeExportPlan third = ForgeExporter.Plan(project, folder, AllFolders);
        Assert.Contains(third.Warnings, static warning => warning.StartsWith("bible/my-own-notes.md is in the folder", StringComparison.Ordinal));
        ForgeExporter.Write(third);
        Assert.Equal("Mine.", File.ReadAllText(Path.Combine(folder, "bible", "my-own-notes.md")));
    }

    [Fact]
    public void ASharedStyleGuideIsNotWrittenUnlessAsked() {
        NovelProject project = Import(Sample);
        project.StyleGuide!.ExternalPath = @"D:\Styles\house.md";

        ForgeExportPlan plan = ForgeExporter.Plan(project, Path.Combine(_directory, "shared"));
        Assert.DoesNotContain(plan.Files, static file => file.Path == "style-guide.md");
        Assert.Contains(plan.Warnings, static warning => warning.Contains(@"lives at D:\Styles\house.md", StringComparison.Ordinal));

        Assert.Contains(ForgeExporter.Build(project, new ForgeExportOptions { WriteSharedStyleGuide = true }), static file => file.Path == "style-guide.md");
    }

    public void Dispose() {
        if (Directory.Exists(_directory)) {
            Directory.Delete(_directory, recursive: true);
        }
    }
}