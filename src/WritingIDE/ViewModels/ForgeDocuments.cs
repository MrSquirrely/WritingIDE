using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

using WritingIDE.Core;
using WritingIDE.Core.Analysis;
using WritingIDE.Core.Model;
using WritingIDE.Infrastructure;
using WritingIDE.Views;

namespace WritingIDE.ViewModels;

// =========================================================================
// Chapter outline
// =========================================================================

/// <summary>One scene of an outline as a card. Its beats are edited as text, one beat per line.</summary>
public sealed class SceneCard(OutlineScene scene) : ObservableObject {
    public OutlineScene Scene { get; } = scene;

    public IReadOnlyList<string> SuggestedFields => ForgeFields.OutlineScene;

    public string BeatsText {
        get => string.Join(Environment.NewLine, Scene.Beats.Select(static beat => beat.Text));
        set {
            List<string> lines = value.Replace("\r\n", "\n").Split('\n').Select(static line => line.Trim()).Where(static line => line.Length > 0).ToList();
            if (lines.SequenceEqual(Scene.Beats.Select(static beat => beat.Text))) {
                return;
            }
            // Keep the beats that did not change, so an edit to one line is one change.
            for (int index = 0; index < lines.Count; index++) {
                if (index < Scene.Beats.Count) {
                    Scene.Beats[index].Text = lines[index];
                }
                else {
                    Scene.Beats.Add(new OutlineBeat(lines[index]));
                }
            }
            while (Scene.Beats.Count > lines.Count) {
                Scene.Beats.RemoveAt(Scene.Beats.Count - 1);
            }
            OnPropertyChanged();
        }
    }
}

/// <summary>A chapter's beat sheet: its header, a card per scene, how the chapter turns, and notes for drafting.</summary>
public sealed class OutlineDocumentViewModel : DocumentViewModel {
    public OutlineDocumentViewModel(MainViewModel shell, Chapter chapter) : base(shell) {
        Chapter = chapter;
        chapter.PropertyChanged += (_, e) => {
            if (e.PropertyName is nameof(Chapter.Title) or nameof(Chapter.ForgeId)) {
                OnPropertyChanged(nameof(Title));
                OnPropertyChanged(nameof(Heading));
            }
            if (e.PropertyName == nameof(Chapter.Outline)) {
                Rebuild();
            }
        };
        CreateCommand = new RelayCommand(() => {
            if (Chapter.Outline is null) {
                ChapterOutline outline = new();
                foreach (string label in ForgeFields.OutlineHeader) {
                    outline.Header.Add(new EntityAttribute(label, ""));
                }
                Chapter.Outline = outline;
                AddScene();
            }
        });
        AddSceneCommand = new RelayCommand(AddScene, () => Outline is not null);
        RemoveSceneCommand = new RelayCommand(parameter => {
            if (parameter is SceneCard card && Outline is ChapterOutline outline
                && Shell.ConfirmAction($"Remove scene {card.Scene.Number}{(card.Scene.Title.Length > 0 ? $" ({card.Scene.Title})" : "")} from the outline? The chapter's prose is not touched.")) {
                outline.Scenes.Remove(card.Scene);
                Renumber();
            }
        });
        MoveSceneUpCommand = new RelayCommand(parameter => MoveScene(parameter as SceneCard, -1));
        MoveSceneDownCommand = new RelayCommand(parameter => MoveScene(parameter as SceneCard, 1));
        OpenChapterCommand = new RelayCommand(() => Shell.OpenChapter(Chapter));
        OpenLinkCommand = new RelayCommand(Shell.OpenForgeTarget);
        Rebuild();
    }

    public Chapter Chapter { get; }

    public ChapterOutline? Outline => Chapter.Outline;

    public bool HasOutline => Outline is not null;

    public override string Title => $"Outline: {Chapter.Title}";

    public string Heading => $"{Chapter.ForgeId} \u2014 {Chapter.Title}".Trim(' ', '\u2014');

    public override string Glyph => "\uE8FD";

    public override Brush GlyphBrush => Visuals.ChapterBrush;

    public ObservableCollection<SceneCard> Scenes { get; } = [];

    public IReadOnlyList<OutlineStatus> Statuses { get; } = Enum.GetValues<OutlineStatus>();

    public IReadOnlyList<string> SuggestedHeader => ForgeFields.OutlineHeader;

    /// <summary>The IDs the outline names, to click through to.</summary>
    public IReadOnlyList<ForgeLink> Links { get; private set => SetProperty(ref field, value); } = [];

    public bool HasUnsorted => (Outline?.Unsorted.Length ?? 0) > 0;

    public ICommand CreateCommand { get; }

    public ICommand AddSceneCommand { get; }

    public ICommand RemoveSceneCommand { get; }

    public ICommand MoveSceneUpCommand { get; }

    public ICommand MoveSceneDownCommand { get; }

    public ICommand OpenChapterCommand { get; }

    public ICommand OpenLinkCommand { get; }

    protected override FrameworkElement CreateView() {
        return new OutlineView { DataContext = this };
    }

    public override FrameworkElement? CreateSecondaryView() {
        return new OutlineView { DataContext = this };
    }

    public override void OnActivated() {
        RefreshLinks();
    }

    private void AddScene() {
        if (Outline is not ChapterOutline outline) {
            return;
        }
        OutlineScene scene = new() { Number = outline.Scenes.Count + 1 };
        foreach (string label in ForgeFields.OutlineScene) {
            scene.Fields.Add(new EntityAttribute(label, ""));
        }
        outline.Scenes.Add(scene);
    }

    private void MoveScene(SceneCard? card, int delta) {
        if ((card is null) || (Outline is not ChapterOutline outline)) {
            return;
        }
        int index = outline.Scenes.IndexOf(card.Scene);
        int target = index + delta;
        if ((index >= 0) && (target >= 0) && (target < outline.Scenes.Count)) {
            outline.Scenes.Move(index, target);
            Renumber();
        }
    }

    private void Renumber() {
        if (Outline is ChapterOutline outline) {
            for (int index = 0; index < outline.Scenes.Count; index++) {
                outline.Scenes[index].Number = index + 1;
            }
        }
    }

    private ChapterOutline? _watched;

    private void Rebuild() {
        if (_watched is not null) {
            _watched.Scenes.CollectionChanged -= OnScenesChanged;
        }
        _watched = Outline;
        if (_watched is not null) {
            _watched.Scenes.CollectionChanged += OnScenesChanged;
        }
        RebuildCards();
        OnPropertyChanged(nameof(Outline));
        OnPropertyChanged(nameof(HasOutline));
        OnPropertyChanged(nameof(HasUnsorted));
        RefreshLinks();
    }

    private void OnScenesChanged(object? sender, NotifyCollectionChangedEventArgs e) {
        RebuildCards();
    }

    private void RebuildCards() {
        List<SceneCard> existing = Scenes.ToList();
        Scenes.Clear();
        foreach (OutlineScene scene in Outline?.Scenes ?? []) {
            Scenes.Add(existing.FirstOrDefault(card => card.Scene == scene) ?? new SceneCard(scene));
        }
    }

    private void RefreshLinks() {
        NovelProject? project = Shell.Project;
        if ((project is null) || (Outline is not ChapterOutline outline)) {
            Links = [];
            return;
        }
        IEnumerable<string> texts = outline.Header.Select(static field => field.Value)
            .Concat(outline.Scenes.SelectMany(static scene => scene.Fields.Select(static field => field.Value).Concat(scene.Beats.Select(static beat => beat.Text))))
            .Append(outline.EndsOn)
            .Append(outline.DraftingNotes);
        Links = ForgeLinks.In(project, texts).Where(link => !ReferenceEquals(link.Target, Chapter)).ToList();
    }
}

// =========================================================================
// Story recap
// =========================================================================

/// <summary>The story recap: the story so far, arc digests, the recent chapters, the timeline and the continuity flags.</summary>
public sealed class StoryRecapDocumentViewModel : DocumentViewModel {
    public const int TimelineTab = 3;

    public StoryRecapDocumentViewModel(MainViewModel shell, NovelProject project) : base(shell) {
        Recap = project.Recap;
        Recap.PropertyChanged += (_, e) => {
            if (e.PropertyName == nameof(StoryRecap.StorySoFar)) {
                OnPropertyChanged(nameof(StorySoFarCount));
            }
        };
        AddDigestCommand = new RelayCommand(() => {
            ArcDigest digest = new() { Title = "New digest" };
            Recap.Digests.Add(digest);
            SelectedDigest = digest;
        });
        RemoveDigestCommand = new RelayCommand(() => {
            if (SelectedDigest is ArcDigest digest && Shell.ConfirmAction($"Remove the digest \"{digest.Title}\"?")) {
                Recap.Digests.Remove(digest);
            }
        }, () => SelectedDigest is not null);
        AddChapterCommand = new RelayCommand(() => {
            ChapterRecap chapter = new() { ChapterId = NextChapterId(project) };
            chapter.Title = project.FindChapter(chapter.ChapterId)?.Title ?? "";
            foreach (string label in ForgeFields.RecapChapter) {
                chapter.Fields.Add(new EntityAttribute(label, ""));
            }
            Recap.Chapters.Add(chapter);
            SelectedChapter = chapter;
        });
        RemoveChapterCommand = new RelayCommand(() => {
            if (SelectedChapter is ChapterRecap chapter && Shell.ConfirmAction($"Remove the recap of {chapter.ChapterId}? The chapter itself is not touched.")) {
                Recap.Chapters.Remove(chapter);
            }
        }, () => SelectedChapter is not null);
        SelectedChapter = Recap.Chapters.LastOrDefault();
        SelectedDigest = Recap.Digests.FirstOrDefault();
    }

    public StoryRecap Recap { get; }

    public override string Title => "Story Recap";

    public override string Glyph => "\uE81C";

    public override Brush GlyphBrush => Visuals.ProjectBrush;

    public int SelectedTab { get; set => SetProperty(ref field, value); }

    public ArcDigest? SelectedDigest { get; set => SetProperty(ref field, value); }

    public ChapterRecap? SelectedChapter { get; set => SetProperty(ref field, value); }

    public IReadOnlyList<string> SuggestedHeader => ForgeFields.RecapHeader;

    public IReadOnlyList<string> SuggestedChapterFields => ForgeFields.RecapChapter;

    public string StorySoFarCount {
        get {
            int words = TextStatistics.CountWords(Recap.StorySoFar);
            return words > StoryRecap.StorySoFarWordLimit
                ? $"{words} words. Novel Forge keeps this under {StoryRecap.StorySoFarWordLimit}; fold older events into an arc digest."
                : $"{words} of {StoryRecap.StorySoFarWordLimit} words.";
        }
    }

    public bool IsOverLimit => TextStatistics.CountWords(Recap.StorySoFar) > StoryRecap.StorySoFarWordLimit;

    public ICommand AddDigestCommand { get; }

    public ICommand RemoveDigestCommand { get; }

    public ICommand AddChapterCommand { get; }

    public ICommand RemoveChapterCommand { get; }

    /// <summary>The first chapter of the manuscript that has no recap yet.</summary>
    private string NextChapterId(NovelProject project) {
        return project.Chapters.Select(static chapter => chapter.ForgeId).FirstOrDefault(id => (id.Length > 0) && (Recap.Find(id) is null)) ?? "";
    }

    protected override FrameworkElement CreateView() {
        return new StoryRecapView { DataContext = this };
    }
}

// =========================================================================
// Dynamic state
// =========================================================================

/// <summary>One current-state value of one entry, for the overview of everything that is true "as of" some chapter.</summary>
public sealed record EntryStateRow(StoryEntity Entity, StateValue State) {
    public string Name => Entity.Name;

    public string Id => Entity.ForgeId;
}

/// <summary>The dynamic state: the relationship matrix, the world state, and every entry's current state in one list.</summary>
public sealed class StoryStateDocumentViewModel : DocumentViewModel {
    public StoryStateDocumentViewModel(MainViewModel shell, NovelProject project) : base(shell) {
        Project = project;
        OpenEntryCommand = new RelayCommand(parameter => {
            if (parameter is EntryStateRow row) {
                Shell.OpenEntity(row.Entity);
            }
        });
    }

    public NovelProject Project { get; }

    public override string Title => "Story State";

    public override string Glyph => "\uE9D9";

    public override Brush GlyphBrush => Visuals.ProjectBrush;

    public IReadOnlyList<EntryStateRow> EntryStates { get; private set => SetProperty(ref field, value); } = [];

    public string Summary { get; private set => SetProperty(ref field, value); } = "";

    public IReadOnlyList<string> Trends { get; } = [RelationshipState.Rising, RelationshipState.Steady, RelationshipState.Falling];

    public ICommand OpenEntryCommand { get; }

    protected override FrameworkElement CreateView() {
        return new StoryStateView { DataContext = this };
    }

    public override void OnActivated() {
        EntryStates = Project.Entities.SelectMany(static entity => entity.State.Select(state => new EntryStateRow(entity, state))).ToList();
        string asOf = Project.Bible.StateAsOf;
        Summary = asOf.Length > 0
            ? $"The bible says its state is as of {asOf}. Each value carries the chapter it was last true in."
            : "What is true right now in the story, and the chapter each value was last updated in.";
    }
}

// =========================================================================
// Style guide
// =========================================================================

/// <summary>The style guide: its header, its numbered sections, and the numbered rules of each.</summary>
public sealed class StyleGuideDocumentViewModel : DocumentViewModel {
    public StyleGuideDocumentViewModel(MainViewModel shell, NovelProject project) : base(shell) {
        Project = project;
        project.PropertyChanged += (_, e) => {
            if (e.PropertyName == nameof(NovelProject.StyleGuide)) {
                Reload();
            }
        };
        CreateCommand = new RelayCommand(() => {
            if (Project.StyleGuide is null) {
                StyleGuide guide = new();
                foreach (string label in ForgeFields.StyleHeader) {
                    guide.Header.Add(new EntityAttribute(label, ""));
                }
                foreach (StyleSectionInfo info in StyleGuide.StandardSections) {
                    guide.Sections.Add(new StyleSection { Number = info.Number, Title = info.Title });
                }
                Project.StyleGuide = guide;
            }
        });
        AddRuleCommand = new RelayCommand(() => {
            if (Guide is StyleGuide guide && SelectedSection is StyleSection section && section.Info is StyleSectionInfo { HasRules: true } info) {
                section.Rules.Add(new StyleRule(guide.NextRuleId(info), ""));
            }
        }, () => !IsLocked && (SelectedSection?.Info?.HasRules == true));
        RemoveRuleCommand = new RelayCommand(parameter => {
            if (parameter is StyleRule rule && SelectedSection is StyleSection section
                && Shell.ConfirmAction($"Remove rule {rule.Id}? Rule IDs are permanent: its number will not be used again, and audits that cite it will point at nothing.")) {
                section.Rules.Remove(rule);
            }
        }, _ => !IsLocked);
        UnlockCommand = new RelayCommand(() => {
            if (Shell.ConfirmAction($"This style guide is shared: it was read from\n{Guide?.ExternalPath}\nand other books may use it too.\n\nChanges you make here are saved in this project only. The shared file changes only if you export over it. Edit it anyway?")) {
                IsLocked = false;
            }
        });
        Reload();
    }

    public NovelProject Project { get; }

    public StyleGuide? Guide => Project.StyleGuide;

    public bool HasGuide => Guide is not null;

    public override string Title => "Style Guide";

    public override string Glyph => "\uE771";

    public override Brush GlyphBrush => Visuals.ProjectBrush;

    public StyleSection? SelectedSection {
        get;
        set {
            if (SetProperty(ref field, value)) {
                OnPropertyChanged(nameof(SectionHasRules));
                OnPropertyChanged(nameof(RuleHint));
            }
        }
    }

    public bool SectionHasRules => SelectedSection?.Info?.HasRules ?? ((SelectedSection?.Rules.Count ?? 0) > 0);

    public string RuleHint => SelectedSection?.Info is StyleSectionInfo { HasRules: true } info
        ? $"Rules here are numbered {info.RulePrefix}-1, {info.RulePrefix}-2... An audit cites a rule by its ID, so an ID is never reused."
        : "This section is reference material: it has no numbered rules.";

    /// <summary>A shared guide cannot be edited until the writer has been told what editing it means.</summary>
    public bool IsLocked {
        get;
        private set {
            if (SetProperty(ref field, value)) {
                OnPropertyChanged(nameof(CanEdit));
            }
        }
    }

    public bool CanEdit => !IsLocked;

    public bool IsShared => Guide?.IsShared == true;

    public string SharedText => $"Shared style guide, read from {Guide?.ExternalPath}.";

    public IReadOnlyList<string> SuggestedHeader => ForgeFields.StyleHeader;

    public ICommand CreateCommand { get; }

    public ICommand AddRuleCommand { get; }

    public ICommand RemoveRuleCommand { get; }

    public ICommand UnlockCommand { get; }

    private void Reload() {
        IsLocked = Guide?.IsShared == true;
        SelectedSection = Guide?.Sections.FirstOrDefault();
        OnPropertyChanged(nameof(Guide));
        OnPropertyChanged(nameof(HasGuide));
        OnPropertyChanged(nameof(IsShared));
        OnPropertyChanged(nameof(SharedText));
    }

    protected override FrameworkElement CreateView() {
        return new StyleGuideView { DataContext = this };
    }
}

// =========================================================================
// Lore reclassify
// =========================================================================

/// <summary>One legacy Lore entry and the kind it should become.</summary>
public sealed class LoreRow(StoryEntity entity, EntityKind suggested) : ObservableObject {
    public static IReadOnlyList<EntityKindInfo> Kinds { get; } =
        new[] { EntityKind.Lore, EntityKind.Rule, EntityKind.Culture, EntityKind.Term, EntityKind.Event, EntityKind.Item }.Select(EntityKindInfo.Get).ToList();

    public StoryEntity Entity { get; } = entity;

    public string Name => Entity.Name;

    public string Category => Entity.GetField("Category");

    public string Summary => Entity.Summary;

    public EntityKindInfo Kind {
        get;
        set {
            if (SetProperty(ref field, value)) {
                OnPropertyChanged(nameof(NewId));
            }
        }
    } = EntityKindInfo.Get(suggested);

    /// <summary>The ID the entry will have: the same slug under the new kind's prefix.</summary>
    public string NewId => (Kind.Kind == EntityKind.Lore) || !ForgeId.TryParse(Entity.ForgeId, out _, out string slug) ? Entity.ForgeId : $"{ForgeId.Prefix(Kind.Kind)}-{slug}";
}