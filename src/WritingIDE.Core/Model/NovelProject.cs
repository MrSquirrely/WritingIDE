using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace WritingIDE.Core.Model;

/// <summary>A novel project: chapters plus every story element. The novel equivalent of a .csproj.</summary>
public sealed partial class NovelProject : ObservableObject {
    public NovelProject() {
        Chapters.CollectionChanged += OnCollectionChanged;
        Entities.CollectionChanged += OnCollectionChanged;
        Books.CollectionChanged += OnCollectionChanged;
        PlotThreads.CollectionChanged += OnCollectionChanged;
        CustomDictionary.CollectionChanged += (_, _) => MarkDirty();
        DisabledRules.CollectionChanged += (_, _) => MarkDirty();
        InitializeForge();
    }

    /// <summary>Raised whenever the set of entities or any entity's names change.</summary>
    public event EventHandler? EntitiesChanged;

    public string Name { get; set => SetAndMarkDirty(ref field, value); } = "Untitled Novel";

    public string Author { get; set => SetAndMarkDirty(ref field, value); } = "";

    public string Genre { get; set => SetAndMarkDirty(ref field, value); } = "";

    public string Synopsis { get; set => SetAndMarkDirty(ref field, value); } = "";

    public int TargetWordCount { get; set => SetAndMarkDirty(ref field, value); } = 80000;

    /// <summary>Words to write each day; 0 when no daily goal is set.</summary>
    public int DailyWordGoal { get; set => SetAndMarkDirty(ref field, Math.Max(0, value)); } = 500;

    /// <summary>The day the manuscript should reach <see cref="TargetWordCount"/>, if the writer set one.</summary>
    public DateOnly? Deadline { get; set => SetAndMarkDirty(ref field, value); }

    /// <summary>Words written per day, oldest first. Kept by WritingIDE as the manuscript grows.</summary>
    public List<WritingDay> WritingLog { get; } = [];

    /// <summary>The beat sheet, once the writer has started one.</summary>
    public BeatSheet? BeatSheet {
        get;
        set {
            if (SetProperty(ref field, value)) {
                // The beat sheet is the story's main arc, so it has an arc ID like any other.
                if ((value is not null) && (value.ForgeId.Length == 0)) {
                    value.ForgeId = CreateForgeId(ForgeId.Arc, value.Template);
                }
                MarkDirty();
            }
        }
    }

    public ProjectKind Kind {
        get;
        set {
            if (SetProperty(ref field, value)) {
                OnPropertyChanged(nameof(IsSeries));
                MarkDirty();
            }
        }
    } = ProjectKind.Novel;

    public bool IsSeries => Kind == ProjectKind.Series;

    /// <summary>The story bible: premise, tone, themes, world rules, plot plan. Free-form text.</summary>
    public string Notes { get; set => SetAndMarkDirty(ref field, value); } = "";

    /// <summary>Full path of the .novproj file. Not serialized.</summary>
    public string FilePath { get; set => SetProperty(ref field, value); } = "";

    public string DirectoryPath => Path.GetDirectoryName(FilePath) ?? "";

    public ObservableCollection<Chapter> Chapters { get; } = [];

    public ObservableCollection<StoryEntity> Entities { get; } = [];

    /// <summary>The books of a series, in reading order. Empty for a single novel.</summary>
    public ObservableCollection<Book> Books { get; } = [];

    /// <summary>Plot threads and foreshadowing tracked across the manuscript.</summary>
    public ObservableCollection<PlotThread> PlotThreads { get; } = [];

    public ObservableCollection<string> CustomDictionary { get; } = [];

    public ObservableCollection<string> DisabledRules { get; } = [];

    /// <summary>Values extensions keep in the project file: extension id, then the extension's own keys.</summary>
    public Dictionary<string, Dictionary<string, string>> ExtensionData { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Chapter files removed since the last save; deleted from disk on save.</summary>
    public List<string> RemovedChapterFiles { get; } = [];

    /// <summary>Problems found while loading (such as a chapter file outside the project), for the Output window.</summary>
    public List<string> LoadWarnings { get; } = [];

    public bool IsDirty { get; set => SetProperty(ref field, value); }

    public IEnumerable<StoryEntity> GetEntities(EntityKind kind) {
        return Entities.Where(entity => entity.Kind == kind);
    }

    public StoryEntity? FindEntity(Guid id) {
        return Entities.FirstOrDefault(entity => entity.Id == id);
    }

    public void MarkDirty() {
        IsDirty = true;
    }

    public Book? FindBook(Guid? id) {
        return id is null ? null : Books.FirstOrDefault(book => book.Id == id);
    }

    /// <summary>Chapters of one book in manuscript order (all chapters when <paramref name="book"/> is null in a novel).</summary>
    public IEnumerable<Chapter> GetChapters(Book? book) {
        return book is null ? Chapters.Where(static chapter => chapter.BookId is null) : Chapters.Where(chapter => chapter.BookId == book.Id);
    }

    /// <summary>"Book title \u203A Chapter title" in a series, the chapter title in a novel.</summary>
    public string GetDisplayName(Chapter chapter) {
        Book? book = FindBook(chapter.BookId);
        return book is null ? chapter.Title : $"{book.Title} \u203A {chapter.Title}";
    }

    /// <summary>
    /// Moves a chapter next to another one (before it, or after it), into that chapter's book. This is what dragging a
    /// card on the corkboard does.
    /// </summary>
    public void MoveChapter(Chapter chapter, Chapter target, bool after) {
        if (ReferenceEquals(chapter, target) || !Chapters.Contains(chapter) || !Chapters.Contains(target)) {
            return;
        }
        chapter.BookId = target.BookId;
        int from = Chapters.IndexOf(chapter);
        int to = Chapters.IndexOf(target) + (after ? 1 : 0);
        if (from < to) {
            to--;
        }
        if (from != to) {
            Chapters.Move(from, to);
        }
    }

    /// <summary>Moves a chapter to the end of a book (or of a novel's manuscript when <paramref name="book"/> is null).</summary>
    public void MoveChapterToEnd(Chapter chapter, Book? book) {
        Chapter? last = GetChapters(book).LastOrDefault(candidate => !ReferenceEquals(candidate, chapter));
        if (last is not null) {
            MoveChapter(chapter, last, after: true);
        }
        else {
            chapter.BookId = book?.Id;
        }
    }

    /// <summary>Turns a single novel into a series whose first book holds every existing chapter.</summary>
    public Book ConvertToSeries(string firstBookTitle) {
        Book book = Books.FirstOrDefault() ?? new Book(firstBookTitle);
        if (!Books.Contains(book)) {
            Books.Add(book);
        }
        foreach (Chapter chapter in Chapters.Where(static chapter => chapter.BookId is null)) {
            chapter.BookId = book.Id;
        }
        Kind = ProjectKind.Series;
        return book;
    }

    private void SetAndMarkDirty<T>(ref T storage, T value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null) {
        if (SetProperty(ref storage, value, propertyName)) {
            MarkDirty();
        }
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) {
        if (e.NewItems is not null) {
            foreach (object item in e.NewItems) {
                if (item is INotifyPropertyChanged notifier) {
                    notifier.PropertyChanged += OnItemPropertyChanged;
                }
            }
        }
        if (e.OldItems is not null) {
            foreach (object item in e.OldItems) {
                if (item is INotifyPropertyChanged notifier) {
                    notifier.PropertyChanged -= OnItemPropertyChanged;
                }
            }
        }
        MarkDirty();
        OnForgeCollectionChanged(sender, e);
        if (sender == Entities) {
            EntitiesChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e) {
        if (sender is Chapter && (e.PropertyName == nameof(Chapter.Text))) {
            // Text is synchronised from the editor; the editor tracks its own dirty state.
            return;
        }
        MarkDirty();
        if ((sender is Chapter) && (e.PropertyName == nameof(Chapter.BookId)) && !IsLoading) {
            // Chapters are numbered per book, so moving one to another book renumbers both.
            RenumberChapters();
        }
        if ((sender is StoryEntity) && (e.PropertyName is nameof(StoryEntity.Name) or nameof(StoryEntity.Aliases))) {
            EntitiesChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}