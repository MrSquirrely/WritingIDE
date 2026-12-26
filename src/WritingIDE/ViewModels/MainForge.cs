using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

using WritingIDE.Core.Analysis;
using WritingIDE.Core.Model;
using WritingIDE.Infrastructure;
using WritingIDE.Views;

namespace WritingIDE.ViewModels;

/// <summary>The Novel Forge screens: outlines, the recap, the dynamic state, the style guide and the Lore reclassify screen.</summary>
public sealed partial class MainViewModel {
    public ICommand OpenOutlineCommand => field ??= new RelayCommand(() => {
        if (ActiveChapter?.Chapter is Chapter chapter) {
            OpenOutline(chapter);
        }
    }, () => ActiveChapter is not null);

    public ICommand OpenRecapCommand => field ??= new RelayCommand(() => OpenRecap(), () => HasProject);

    public ICommand OpenStoryTimelineCommand => field ??= new RelayCommand(() => OpenRecap(StoryRecapDocumentViewModel.TimelineTab), () => HasProject);

    public ICommand OpenStoryStateCommand => field ??= new RelayCommand(OpenStoryState, () => HasProject);

    public ICommand OpenStyleGuideCommand => field ??= new RelayCommand(OpenStyleGuide, () => HasProject);

    public ICommand ReclassifyLoreCommand => field ??= new RelayCommand(ReclassifyLore, () => Project?.Entities.Any(static entity => entity.Kind == EntityKind.Lore) ?? false);

    /// <summary>View > Show Scene Markers: off by default, so the Novel Forge marker lines do not sit in the prose.</summary>
    public bool ShowSceneMarkers {
        get;
        set {
            if (SetProperty(ref field, value)) {
                foreach (ChapterDocumentViewModel document in Documents.OfType<ChapterDocumentViewModel>()) {
                    document.Editor?.RefreshHighlighting();
                }
            }
        }
    }

    public OutlineDocumentViewModel OpenOutline(Chapter chapter) {
        OutlineDocumentViewModel? document = Documents.OfType<OutlineDocumentViewModel>().FirstOrDefault(d => d.Chapter == chapter);
        if (document is null) {
            document = new OutlineDocumentViewModel(this, chapter);
            Documents.Add(document);
        }
        ActiveDocument = document;
        return document;
    }

    public void OpenRecap(int? tab = null) {
        if (Project is null) {
            return;
        }
        OpenToolDocument(() => new StoryRecapDocumentViewModel(this, Project));
        if (tab is int index && ActiveDocument is StoryRecapDocumentViewModel recap) {
            recap.SelectedTab = index;
        }
    }

    public void OpenStoryState() {
        if (Project is not null) {
            OpenToolDocument(() => new StoryStateDocumentViewModel(this, Project));
        }
    }

    public void OpenStyleGuide() {
        if (Project is not null) {
            OpenToolDocument(() => new StyleGuideDocumentViewModel(this, Project));
        }
    }

    /// <summary>Opens what an ID link or a "mentioned in" row points at.</summary>
    public void OpenForgeTarget(object? parameter) {
        if (Project is null) {
            return;
        }
        (object? target, ForgePlace? place) = parameter switch {
            ForgeLink link => (link.Target, null),
            ForgeMention mention => (mention.Target, mention.Place),
            _ => (parameter, (ForgePlace?)null)
        };
        switch (target) {
            case StoryEntity entity when Project.Entities.Contains(entity):
                OpenEntity(entity);
                break;
            case PlotThread thread:
                OpenPlotThreadsCommand.Execute(null);
                if (ActiveDocument is PlotThreadsDocumentViewModel threads) {
                    threads.Selected = threads.Rows.FirstOrDefault(row => row.Thread == thread);
                }
                break;
            case Chapter chapter when place == ForgePlace.Outline:
                OpenOutline(chapter);
                break;
            case Chapter chapter when (place == ForgePlace.Audit) && (chapter.Audit is not null):
                OpenAudit(chapter);
                break;
            case Chapter chapter:
                OpenChapter(chapter);
                break;
            case PlotArc or BeatSheet:
                OpenBeatSheetCommand.Execute(null);
                break;
            case StoryRecap:
                OpenRecap();
                break;
            case StyleRule rule:
                OpenStyleGuide();
                if (ActiveDocument is StyleGuideDocumentViewModel style) {
                    style.SelectedSection = style.Guide?.Sections.FirstOrDefault(section => section.Rules.Contains(rule)) ?? style.SelectedSection;
                }
                break;
            case StoryBible or UnsortedText:
                OpenStoryBible();
                break;
            case not null when place == ForgePlace.State:
                OpenStoryState();
                break;
        }
    }

    /// <summary>Asks before something is removed. For the screens, which have no window of their own to ask from.</summary>
    public bool ConfirmAction(string message) {
        return Confirm(message);
    }

    /// <summary>
    /// Project > Reclassify Lore: the older format had one "Lore" kind where Novel Forge has rules, cultures, terms,
    /// history and items. Shows every Lore entry with a suggested kind and moves the ones the writer agrees to.
    /// </summary>
    public void ReclassifyLore() {
        if (Project is null) {
            return;
        }
        LoreReclassifyDialog dialog = new(Project) { Owner = Application.Current.MainWindow };
        if (dialog.ShowDialog() != true) {
            return;
        }
        int moved = 0;
        foreach (LoreRow row in dialog.Rows.Where(static row => row.Kind.Kind != EntityKind.Lore)) {
            foreach (EntityDocumentViewModel document in Documents.OfType<EntityDocumentViewModel>().Where(d => d.Entity == row.Entity).ToList()) {
                CloseDocument(document);
            }
            string oldId = row.Entity.ForgeId;
            StoryEntity entity = ForgeLinks.Reclassify(Project, row.Entity, row.Kind.Kind);
            Log($"Reclassified '{entity.Name}' as {row.Kind.DisplayName}: {oldId} is now {entity.ForgeId}.");
            moved++;
        }
        if (moved > 0) {
            RefreshSolutionTree();
            Notify($"{moved} Lore {(moved == 1 ? "entry" : "entries")} reclassified. Old IDs were rewritten in the bible, outlines and recap; chapter prose was not touched.", NotificationKind.Success);
        }
    }

    /// <summary>After an older project is upgraded, offers the reclassify screen once.</summary>
    private void OfferLoreReclassify() {
        if ((Project?.MigrationBackupPath is not null) && Project.Entities.Any(static entity => entity.Kind == EntityKind.Lore)) {
            Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, ReclassifyLore);
        }
    }
}