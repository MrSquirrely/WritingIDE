using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

using WritingIDE.Core.Ai;
using WritingIDE.Core.Export;
using WritingIDE.Core.Import;
using WritingIDE.Core.Model;
using WritingIDE.Core.Persistence;
using WritingIDE.Core.Workflow;
using WritingIDE.Infrastructure;
using WritingIDE.Views;

using HcMessageBox = Muzzle.Theme.Controls.MessageBox;

namespace WritingIDE.ViewModels;

/// <summary>
/// The Novel Forge workflow: Bible, Lore, Style, Outline, Draft, Sync, Audit and Revise. Each step can be done by
/// hand; where a step offers the AI, it sends only what the chapter needs. Each step changes only its own part of the
/// project, and keeps a copy of anything it replaces.
/// </summary>
public sealed partial class MainViewModel {
    public ICommand BibleStepCommand => field ??= new RelayCommand(BibleSetup, () => HasProject);

    public ICommand LoreStepCommand => field ??= new RelayCommand(LoreEntry, () => HasProject);

    public ICommand StyleStepCommand => field ??= new RelayCommand(StyleSetup, () => HasProject);

    public ICommand OutlineStepCommand => field ??= new RelayCommand(() => PlanOutline(StepChapter!), () => StepChapter is not null);

    public ICommand OutlineWithAiCommand => field ??= new RelayCommand(() => _ = PlanOutlineWithAiAsync(StepChapter!), () => (StepChapter is not null) && !Ai.IsBusy);

    public ICommand DraftStepCommand => field ??= new RelayCommand(() => DraftChapter(StepChapter!), () => StepChapter is not null);

    public ICommand SyncStepCommand => field ??= new RelayCommand(() => SyncChapter(StepChapter!), () => StepChapter is not null);

    public ICommand AuditStepCommand => field ??= new RelayCommand(() => AuditChapter(StepChapter!), () => StepChapter is not null);

    public ICommand ReviseStepCommand => field ??= new RelayCommand(() => ReviseSelection(useAi: false), () => ActiveChapter is not null);

    public ICommand ReviseWithAiCommand => field ??= new RelayCommand(() => ReviseSelection(useAi: true), () => (ActiveChapter is not null) && !Ai.IsBusy);

    /// <summary>The chapter a step works on: the one whose prose, outline or audit is in front.</summary>
    private Chapter? StepChapter => ActiveDocument switch {
        ChapterDocumentViewModel document => document.Chapter,
        OutlineDocumentViewModel outline => outline.Chapter,
        AuditDocumentViewModel audit => audit.Chapter,
        _ => null
    };

    /// <summary>True once the project is worked the Novel Forge way, so order warnings are not shown to a writer who does not use it.</summary>
    private bool UsesForge => (Project is NovelProject project) && (project.Chapters.Any(static chapter => chapter.IsSynced || (chapter.Outline is not null)) || (project.Recap.Chapters.Count > 0));

    // =====================================================================
    // Bible, Lore, Style
    // =====================================================================

    private void BibleSetup() {
        if (Project is null) {
            return;
        }
        BibleSetupDialog dialog = new(this, Project) { Owner = Application.Current.MainWindow };
        if (dialog.ShowDialog() != true) {
            return;
        }
        int saved = BibleStep.Apply(Project, dialog.Gaps);
        Log($"Bible setup: {saved} gap(s) filled in.");
        Notify($"Saved {saved} answer(s) to the bible.", NotificationKind.Success);
    }

    private void LoreEntry() {
        if (Project is null) {
            return;
        }
        LoreStepDialog dialog = new(Project) { Owner = Application.Current.MainWindow };
        if (dialog.ShowDialog() != true) {
            return;
        }
        (StoryEntity entity, bool isNew) = LoreStep.FindOrCreate(Project, dialog.Kind, dialog.EntryName);
        if (dialog.UseAi) {
            _ = LoreWithAiAsync(entity, isNew, dialog.Idea);
            return;
        }
        if (isNew) {
            LoreStep.Apply(Project, entity, isNew: true, []);
            Log($"Lore: added {entity.ForgeId}.");
        }
        OpenEntity(entity);
    }

    private async Task LoreWithAiAsync(StoryEntity entity, bool isNew, string idea) {
        NovelProject project = Project!;
        string? reply = await Ai.RunAsync("Lore", ForgePrompts.Lore(project, entity, idea));
        if (reply is null) {
            return;
        }
        IReadOnlyList<ForgeChange> changes = LoreStep.Propose(entity, reply);
        if (changes.Count == 0) {
            Log($"Lore: the AI's reply had no fields that could be read.\n{reply}");
            Notify("The AI's reply had no fields that could be read (it is in the Output window). Nothing was changed.", NotificationKind.Warning);
            return;
        }
        ForgeChangesDialog review = new(
            isNew ? $"Lore: add {entity.Name}" : $"Lore: update {entity.Name} ({entity.ForgeId})",
            isNew ? "The AI drafted these fields for the new entry. Tick what to keep; you can edit everything on the entry's page afterwards. Only this entry is added."
                : "The AI proposed these fields. A field the entry already has is not ticked, so what you wrote is kept unless you choose otherwise. Only this entry changes.",
            isNew ? "Add the entry" : "Update the entry", changes, [], []) { Owner = Application.Current.MainWindow };
        if (review.ShowDialog() != true) {
            return;
        }
        int saved = LoreStep.Apply(project, entity, isNew, changes);
        Log($"Lore: {(isNew ? "added" : "updated")} {entity.ForgeId} ({saved} field(s)).");
        OpenEntity(entity);
    }

    private void StyleSetup() {
        if (Project is null) {
            return;
        }
        StyleStepDialog dialog = new(Project) { Owner = Application.Current.MainWindow };
        if (dialog.ShowDialog() != true) {
            return;
        }
        if (dialog.Mode == StyleStepMode.DraftWithAi) {
            _ = StyleWithAiAsync(dialog.GuideName);
            return;
        }
        StyleGuide? guide;
        try {
            guide = dialog.Mode switch {
                StyleStepMode.Import => StyleStep.Read(dialog.GuidePath, shared: false),
                StyleStepMode.Switch => StyleStep.Read(dialog.GuidePath, shared: true),
                _ => StyleStep.CreateEmpty(dialog.GuideName)
            };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) {
            Notify($"The style guide could not be read: {exception.Message}", NotificationKind.Error);
            return;
        }
        if (guide is null) {
            Notify("No style guide was found there. Choose a style-guide.md file or a style-guide folder.", NotificationKind.Warning);
            return;
        }
        ReplaceStyleGuide(guide, dialog.Mode == StyleStepMode.Switch ? "Switched to the shared style guide" : dialog.Mode == StyleStepMode.Import ? "Imported the style guide" : "Started a new style guide");
    }

    private async Task StyleWithAiAsync(string name) {
        NovelProject project = Project!;
        string sample = StyleStep.Sample(project, GetChapterText);
        if (sample.Length == 0) {
            Notify("There is no prose to describe a style from yet. Write a chapter first, or start an empty guide.", NotificationKind.Warning);
            return;
        }
        string? reply = await Ai.RunAsync("Style guide", ForgePrompts.Style(name, sample));
        if (reply is null) {
            return;
        }
        StyleGuide? guide = StyleStep.Parse(AiTools.CleanRewrite(reply));
        if ((guide is null) || !guide.Rules.Any()) {
            Log($"Style: the AI's reply could not be read as a style guide.\n{reply}");
            Notify("The AI's reply could not be read as a style guide (it is in the Output window). Nothing was changed.", NotificationKind.Warning);
            return;
        }
        ReplaceStyleGuide(guide, $"The AI drafted a style guide with {guide.Rules.Count()} rule(s). Read every rule before you rely on it");
    }

    /// <summary>Puts a style guide in place of the project's, after keeping a copy of the one it replaces.</summary>
    private void ReplaceStyleGuide(StyleGuide guide, string what) {
        NovelProject project = Project!;
        if (project.StyleGuide is not null) {
            if (!Confirm($"Replace the project's style guide ({(project.StyleGuide.Name.Length > 0 ? project.StyleGuide.Name : "unnamed")}, {project.StyleGuide.Rules.Count()} rule(s))?\n\nA copy of it is saved to the project's Backups folder first. Audits that cite its rule IDs will point at the new guide's rules.")
                || !KeepCopy("style-guide", ForgeArchive.StyleGuideText(project))) {
                return;
            }
        }
        project.StyleGuide = guide;
        Log($"Style: {what}.");
        OpenStyleGuide();
        Notify($"{what}.", NotificationKind.Success);
    }

    // =====================================================================
    // Outline
    // =====================================================================

    /// <summary>Asks before a chapter is planned or drafted while an earlier one with prose is not synced.</summary>
    private bool ConfirmOrder(Chapter chapter, string action) {
        IReadOnlyList<string> warnings = ForgeOrder.StartWarnings(Project!, chapter, GetChapterText);
        return (warnings.Count == 0) || Confirm($"{string.Join("\n\n", warnings)}\n\n{action} anyway?");
    }

    public void PlanOutline(Chapter chapter) {
        if ((Project is null) || !ConfirmOrder(chapter, "Plan this chapter")) {
            return;
        }
        IReadOnlyList<string> filled = OutlineStep.Start(Project, chapter);
        OpenOutline(chapter);
        Log($"Outline {chapter.ForgeId}: {(filled.Count > 0 ? $"filled {string.Join(", ", filled)}" : "nothing to fill in")}.");
        Notify(filled.Count > 0 ? $"Filled in from the story so far: {string.Join(", ", filled)}. Now plan the scenes." : "The outline is open. Nothing new could be filled in from the recap, threads or arcs.");
    }

    public async Task PlanOutlineWithAiAsync(Chapter chapter) {
        if ((Project is not NovelProject project) || !ConfirmOrder(chapter, "Plan this chapter")) {
            return;
        }
        string? direction = HcMessageBox.Prompt(Application.Current.MainWindow, $"What should {chapter.ForgeId} do? A line or two is enough; leave it empty to let the threads and arcs decide.", "Outline with AI", " ");
        if (direction is null) {
            return;
        }
        string? reply = await Ai.RunAsync("Outline", ForgePrompts.Outline(project, chapter, GetChapterText(chapter), direction));
        if (reply is null) {
            return;
        }
        string before = ForgeExporter.OutlineText(chapter);
        RewriteDialog dialog = new(before, AiTools.CleanRewrite(reply), $"Outline {chapter.ForgeId} from AI",
            "Edit the outline as you like, then Replace. The outline it replaces is saved to the project's Backups folder first. Only the outline changes.",
            "The outline now", "Proposed outline") { Owner = Application.Current.MainWindow };
        if (dialog.ShowDialog() != true) {
            return;
        }
        ChapterOutline? outline = ForgeReader.ParseOutline(dialog.Result, chapter.ForgeId);
        if (outline is null) {
            Notify("That text could not be read as an outline (no scenes or fields were found). The outline was not changed.", NotificationKind.Warning);
            return;
        }
        if (!KeepCopy($"outline-{chapter.ForgeId}", before)) {
            return;
        }
        outline.Status = OutlineStatus.DraftOutline;
        chapter.Outline = outline;
        OpenOutline(chapter);
        Log($"Outline {chapter.ForgeId}: replaced with the AI's plan ({outline.Scenes.Count} scene(s)).");
    }

    // =====================================================================
    // Draft
    // =====================================================================

    public void DraftChapter(Chapter chapter) {
        if (Project is null) {
            return;
        }
        if (chapter.Outline is not ChapterOutline outline || (outline.Scenes.Count == 0)) {
            Notify("This chapter has no outlined scenes yet. Plan it first with Workflow > Outline.", NotificationKind.Warning);
            return;
        }
        DraftStepDialog dialog = new(this, chapter, outline, ForgeOrder.StartWarnings(Project, chapter, GetChapterText)) { Owner = Application.Current.MainWindow };
        dialog.ShowDialog();
    }

    /// <summary>Adds an empty pair of scene markers for each outlined scene the chapter has none for. What is written stays as it is.</summary>
    public void LayOutScenes(Chapter chapter) {
        if (chapter.Outline is not ChapterOutline outline) {
            return;
        }
        string text = GetChapterText(chapter);
        string laidOut = text;
        foreach (OutlineScene scene in outline.Scenes.Where(scene => DraftStep.SceneRange(text, chapter.ForgeId, scene.Number) is null)) {
            laidOut = DraftStep.WithScene(laidOut, chapter.ForgeId, scene.Number, "");
        }
        if (laidOut != text) {
            ReplaceChapterText(chapter, laidOut);
            Log($"Draft {chapter.ForgeId}: laid out the outlined scenes.");
        }
    }

    /// <summary>Has the AI draft one scene; the writer edits it and decides. A scene that already has prose is saved as a snapshot first.</summary>
    public async Task DraftSceneAsync(Chapter chapter, OutlineScene scene, Window owner) {
        if (Project is not NovelProject project) {
            return;
        }
        string? reply = await Ai.RunAsync("Draft", ForgePrompts.Draft(project, chapter, GetChapterText(chapter), scene));
        if (reply is null) {
            return;
        }
        string current = DraftStep.SceneText(GetChapterText(chapter), chapter.ForgeId, scene.Number);
        RewriteDialog dialog = new(current, AiTools.CleanRewrite(reply), $"Draft {chapter.ForgeId}, scene {scene.Number}",
            "Edit the draft as you like, then Replace to put it between the scene's markers. If the scene already has prose, the chapter is saved as a snapshot first.",
            "The scene now", "Draft") { Owner = owner };
        if (dialog.ShowDialog() != true) {
            return;
        }
        string text = GetChapterText(chapter);
        if ((DraftStep.SceneText(text, chapter.ForgeId, scene.Number).Length > 0) && !KeepSnapshot(chapter, text, $"Before the draft of scene {scene.Number}")) {
            return;
        }
        ReplaceChapterText(chapter, DraftStep.WithScene(text, chapter.ForgeId, scene.Number, dialog.Result));
        Log($"Draft {chapter.ForgeId}: scene {scene.Number} written.");
    }

    // =====================================================================
    // Sync
    // =====================================================================

    public void SyncChapter(Chapter chapter) {
        if (Project is null) {
            return;
        }
        string text = GetChapterText(chapter);
        if (string.IsNullOrWhiteSpace(Core.Model.SceneMarker.Mask(text))) {
            Notify("This chapter has no prose yet. Sync records what happened in a finished chapter.", NotificationKind.Warning);
            return;
        }
        SyncDialog dialog = new(this, Project, chapter, text) { Owner = Application.Current.MainWindow };
        if ((dialog.ShowDialog() != true) || (dialog.Proposal is not SyncProposal proposal)) {
            return;
        }
        int saved = ForgeSync.Apply(Project, proposal);
        Log($"Sync {chapter.ForgeId}: {saved} change(s) saved; the chapter is marked synced.");
        foreach (string conflict in proposal.Conflicts) {
            Log($"Sync {chapter.ForgeId}, conflict with a fixed fact: {conflict}");
        }
        Notify(proposal.Conflicts.Count > 0
            ? $"{chapter.ForgeId} is synced ({saved} change(s)). {proposal.Conflicts.Count} conflict(s) with fixed facts were not applied; they are in the Output window."
            : $"{chapter.ForgeId} is synced ({saved} change(s)).", proposal.Conflicts.Count > 0 ? NotificationKind.Warning : NotificationKind.Success);
    }

    /// <summary>Says so when a chapter is added while an earlier one has prose that is not synced.</summary>
    private void WarnIfStartedEarly(Chapter chapter) {
        if (UsesForge && ForgeOrder.StartWarnings(Project!, chapter, GetChapterText) is { Count: > 0 } warnings) {
            Log(warnings[0]);
            Notify(warnings[0], NotificationKind.Warning);
        }
    }

    // =====================================================================
    // Audit
    // =====================================================================

    public void AuditChapter(Chapter chapter) {
        if (RunAudit(chapter)) {
            OpenAudit(chapter);
        }
    }

    public AuditDocumentViewModel OpenAudit(Chapter chapter) {
        AuditDocumentViewModel? document = Documents.OfType<AuditDocumentViewModel>().FirstOrDefault(d => d.Chapter == chapter);
        if (document is null) {
            document = new AuditDocumentViewModel(this, chapter);
            Documents.Add(document);
        }
        ActiveDocument = document;
        return document;
    }

    /// <summary>Runs the built-in checks and stores the report, keeping a copy of the report it replaces. Nothing else changes.</summary>
    public bool RunAudit(Chapter chapter) {
        if (Project is null) {
            return false;
        }
        ChapterAudit audit = AuditStep.Run(Project, chapter, GetChapterText(chapter));
        if ((chapter.Audit is not null) && !KeepCopy($"audit-{chapter.ForgeId}", ForgeExporter.AuditText(chapter))) {
            return false;
        }
        chapter.Audit = audit;
        Log($"Audit {chapter.ForgeId}: {audit.Verdict}");
        return true;
    }

    /// <summary>Asks the AI for findings and adds them to the chapter's report.</summary>
    public async Task AddAiFindingsAsync(Chapter chapter) {
        if ((Project is not NovelProject project) || ((chapter.Audit is null) && !RunAudit(chapter))) {
            return;
        }
        string? reply = await Ai.RunAsync("Audit", ForgePrompts.Audit(project, chapter, GetChapterText(chapter)));
        if (reply is null) {
            return;
        }
        ChapterAudit? fromAi = ForgeReader.ParseAudit(AiTools.CleanRewrite(reply), chapter.ForgeId);
        if ((fromAi is null) || ((fromAi.Findings.Count == 0) && (fromAi.Verdict.Trim().Length == 0))) {
            Log($"Audit: the AI's reply could not be read as a report.\n{reply}");
            Notify("The AI's reply could not be read as an audit report (it is in the Output window). The report was not changed.", NotificationKind.Warning);
            return;
        }
        int added = AuditStep.Merge(chapter.Audit!, fromAi);
        Notify(added == 0 ? "The AI found nothing to add." : $"Added {added} finding(s) from the AI to the report.", NotificationKind.Success);
    }

    // =====================================================================
    // Revise
    // =====================================================================

    private void ReviseSelection(bool useAi) {
        if (ActiveChapter is not ChapterDocumentViewModel document) {
            return;
        }
        int length = document.Editor?.SelectionLength ?? 0;
        if (length == 0) {
            Notify("Select the passage to revise in the chapter first.", NotificationKind.Warning);
            return;
        }
        _ = ReviseAsync(document, document.Editor!.SelectionStart, length, useAi);
    }

    /// <summary>
    /// Rewrites one selected passage, by hand or with the AI. The chapter as it was is saved as a snapshot before the
    /// passage is replaced, and nothing outside the passage changes.
    /// </summary>
    public async Task ReviseAsync(ChapterDocumentViewModel document, int start, int length, bool useAi) {
        if (Project is not NovelProject project) {
            return;
        }
        string text = document.Document.Text;
        if ((start + length) > text.Length) {
            return;
        }
        string passage = text.Substring(start, length);
        string suggestion = passage;
        if (useAi) {
            string? instruction = HcMessageBox.Prompt(Application.Current.MainWindow, "How should the passage change? (e.g. \"cut the second paragraph's backstory\", \"she must not know about the letter yet\")", "Revise with AI");
            if (string.IsNullOrWhiteSpace(instruction)) {
                return;
            }
            int contextStart = Math.Max(0, start - 600);
            int contextEnd = Math.Min(text.Length, start + length + 600);
            string surrounding = text[contextStart..start] + "[PASSAGE]" + text[(start + length)..contextEnd];
            string? reply = await Ai.RunAsync("Revise", ForgePrompts.Revise(project, document.Chapter, passage, instruction, surrounding));
            if (reply is null) {
                return;
            }
            suggestion = AiTools.CleanRewrite(reply);
        }
        RewriteDialog dialog = new(passage, suggestion, $"Revise {document.Chapter.ForgeId}",
            "Edit the revision as you like, then Replace. The chapter as it is now is saved as a snapshot first (the chapter's Snapshots list brings it back). Only this passage changes.",
            "The passage now", useAi ? "Suggestion" : "Your revision") { Owner = Application.Current.MainWindow };
        if ((dialog.ShowDialog() != true) || (dialog.Result == passage)) {
            return;
        }
        if (SceneMarker.Find(passage).Select(static marker => (marker.Scene, marker.IsClosing)).SequenceEqual(SceneMarker.Find(dialog.Result).Select(static marker => (marker.Scene, marker.IsClosing))) == false) {
            Clipboard.SetText(dialog.Result);
            Notify("The passage has scene markers and the revision does not have the same ones, so nothing was replaced (the revision is on the clipboard). Select prose inside one scene.", NotificationKind.Warning);
            return;
        }
        if (((start + length) > document.Document.TextLength) || (document.Document.GetText(start, length) != passage)) {
            Clipboard.SetText(dialog.Result);
            Notify("The passage changed in the meantime, so the revision was copied to the clipboard instead.", NotificationKind.Warning);
            return;
        }
        if (!KeepSnapshot(document.Chapter, document.Document.Text, "Before revise")) {
            return;
        }
        document.Document.Replace(start, length, dialog.Result);
        document.Select(start, dialog.Result.Length);
        Log($"Revise {document.Chapter.ForgeId}: one passage replaced; the old text is in the chapter's snapshots.");
    }

    // =====================================================================
    // Keeping what is replaced
    // =====================================================================

    /// <summary>Saves a copy of an outline, audit or style guide before it is replaced. False (and a message) when it could not be saved: the caller must stop.</summary>
    private bool KeepCopy(string name, string text) {
        try {
            if (ForgeArchive.Save(Project!, name, text) is string path) {
                Log($"Kept a copy of what was replaced: {path}");
            }
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) {
            Notify($"{exception.Message} Nothing was replaced.", NotificationKind.Error);
            return false;
        }
    }

    /// <summary>Saves a chapter's text as a snapshot before a step rewrites part of it. False (and a message) when it could not be saved.</summary>
    private bool KeepSnapshot(Chapter chapter, string text, string label) {
        if (string.IsNullOrEmpty(Project?.FilePath)) {
            Notify("Save the project first: the old text is kept as a snapshot beside the project file, and there is nowhere to keep it yet. Nothing was replaced.", NotificationKind.Warning);
            return false;
        }
        try {
            SnapshotStore.Take(Project.DirectoryPath, chapter, text, label);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) {
            Notify($"The old text could not be saved as a snapshot ({exception.Message}). Nothing was replaced.", NotificationKind.Error);
            return false;
        }
    }

    /// <summary>Changes an open chapter's text to a new whole text, touching only the part that differs so the rest (and undo) is left alone.</summary>
    private void ReplaceChapterText(Chapter chapter, string text) {
        ChapterDocumentViewModel document = OpenChapter(chapter);
        string old = document.Document.Text;
        int limit = Math.Min(old.Length, text.Length);
        int prefix = 0;
        while ((prefix < limit) && (old[prefix] == text[prefix])) {
            prefix++;
        }
        int suffix = 0;
        while ((suffix < (limit - prefix)) && (old[^(suffix + 1)] == text[^(suffix + 1)])) {
            suffix++;
        }
        if ((prefix == old.Length) && (prefix == text.Length)) {
            return;
        }
        document.Document.Replace(prefix, old.Length - prefix - suffix, text[prefix..(text.Length - suffix)]);
    }
}

/// <summary>A chapter's audit report.</summary>
public sealed class AuditDocumentViewModel : DocumentViewModel {
    public AuditDocumentViewModel(MainViewModel shell, Chapter chapter) : base(shell) {
        Chapter = chapter;
        chapter.PropertyChanged += (_, e) => {
            if (e.PropertyName is nameof(Chapter.Title) or nameof(Chapter.ForgeId)) {
                OnPropertyChanged(nameof(Title));
                OnPropertyChanged(nameof(Heading));
            }
            if (e.PropertyName == nameof(Chapter.Audit)) {
                Refresh();
            }
        };
        RunCommand = new RelayCommand(() => {
            if (Shell.RunAudit(Chapter)) {
                Refresh();
            }
        });
        AiCommand = new RelayCommand(async () => {
            await Shell.AddAiFindingsAsync(Chapter);
            Refresh();
        }, () => !Shell.Ai.IsBusy);
        OpenChapterCommand = new RelayCommand(() => Shell.OpenChapter(Chapter));
    }

    public Chapter Chapter { get; }

    public ChapterAudit? Audit => Chapter.Audit;

    public bool HasAudit => Audit is not null;

    public override string Title => $"Audit: {Chapter.Title}";

    public string Heading => $"Audit \u2014 {Chapter.ForgeId} \u2014 {Chapter.Title}";

    public override string Glyph => "\uE9D5";

    public override Brush GlyphBrush => Visuals.ChapterBrush;

    public string Summary => Audit is ChapterAudit audit
        ? $"{audit.Count(AuditSeverity.Critical)} critical, {audit.Count(AuditSeverity.Major)} major, {audit.Count(AuditSeverity.Minor)} minor"
            + string.Concat(audit.Header.Where(static item => item.Value.Trim().Length > 0).Select(static item => $"  \u00B7  {item.Key}: {item.Value}"))
        : "";

    public string VoiceText => Or(Audit?.VoiceProfile);

    public string MetricsText => Or(Audit?.StyleMetrics);

    public string RevisionsText => Or(Audit?.SuggestedRevisions);

    public ICommand RunCommand { get; }

    public ICommand AiCommand { get; }

    public ICommand OpenChapterCommand { get; }

    private static string Or(string? text) {
        return string.IsNullOrWhiteSpace(text) ? "Not in this report. The built-in checks do not judge voice or style; the AI's findings do." : text;
    }

    private void Refresh() {
        OnPropertyChanged(nameof(Audit));
        OnPropertyChanged(nameof(HasAudit));
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(VoiceText));
        OnPropertyChanged(nameof(MetricsText));
        OnPropertyChanged(nameof(RevisionsText));
    }

    /// <summary>Opens the chapter at a finding: at the words it quotes when they can be found, else at its scene.</summary>
    public void GoTo(AuditFinding finding) {
        ChapterDocumentViewModel document = Shell.OpenChapter(Chapter);
        string text = document.Document.Text;
        int quoteStart = finding.Location.IndexOfAny(['"', '\u201C']);
        int quoteEnd = finding.Location.LastIndexOfAny(['"', '\u201D']);
        if (quoteEnd > quoteStart) {
            string quote = finding.Location[(quoteStart + 1)..quoteEnd].Trim();
            int index = quote.Length == 0 ? -1 : text.IndexOf(quote, StringComparison.OrdinalIgnoreCase);
            if (index >= 0) {
                document.Select(index, quote.Length);
                return;
            }
        }
        string scene = finding.Location.Split(' ', '\u00B7')[0].Trim();
        if (SceneRef.TryParse(scene, out SceneRef parsed) && (DraftStep.SceneRange(text, Chapter.ForgeId, parsed.Scene) is (int start, _))) {
            document.Select(Math.Min(text.Length, start + 2), 0);
        }
    }

    protected override FrameworkElement CreateView() {
        return new AuditView { DataContext = this };
    }
}