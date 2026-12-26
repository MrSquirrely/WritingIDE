using System.Windows;
using System.Windows.Controls;

using WritingIDE.Core.Model;
using WritingIDE.Core.Workflow;

namespace WritingIDE.Views;

/// <summary>The Lore step's first question: which entry, of what type, and (for the AI) what the idea is.</summary>
public partial class LoreStepDialog : Muzzle.Theme.Controls.MuzzleWindow {
    private readonly NovelProject _project;

    public LoreStepDialog(NovelProject project) {
        InitializeComponent();
        _project = project;
        NameBox.ItemsSource = project.Entities.Select(static entity => entity.Name).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        KindBox.ItemsSource = EntityKindInfo.All.Where(static info => info.Kind != EntityKind.Lore).ToList();
        KindBox.SelectedIndex = 0;
        NameBox.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) => UpdateState()));
        UpdateState();
        Loaded += (_, _) => NameBox.Focus();
    }

    public string EntryName => NameBox.Text.Trim();

    public EntityKind Kind => (KindBox.SelectedItem as EntityKindInfo)?.Kind ?? EntityKind.Character;

    public string Idea => IdeaBox.Text.Trim();

    /// <summary>True when the writer chose to have the AI draft the fields; false to fill them in by hand.</summary>
    public bool UseAi { get; private set; }

    private void UpdateState() {
        StoryEntity? existing = EntryName.Length == 0 ? null : LoreStep.FindOrCreate(_project, Kind, EntryName) is (StoryEntity entity, false) ? entity : null;
        OpenButton.IsEnabled = EntryName.Length > 0;
        AiButton.IsEnabled = EntryName.Length > 0;
        KindBox.IsEnabled = existing is null;
        ExistingText.Text = existing is null
            ? (EntryName.Length > 0 ? "A new entry. It gets the standard fields of its type and an ID from its name." : "")
            : $"{existing.Name} ({existing.ForgeId}) is already in the bible as a {existing.KindInfo.DisplayName.ToLowerInvariant()}. It will be updated; its type stays as it is.";
    }

    private void OnOpen(object sender, RoutedEventArgs e) {
        DialogResult = true;
    }

    private void OnDraft(object sender, RoutedEventArgs e) {
        UseAi = true;
        DialogResult = true;
    }
}