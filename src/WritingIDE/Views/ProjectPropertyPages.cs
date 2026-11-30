using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Windows;
using System.Windows.Controls;

using Muzzle.Theme.Controls;

using WritingIDE.Core.Grammar;
using WritingIDE.Core.Model;

namespace WritingIDE.Views;

/// <summary>The Project page of Project Properties, as the property grid shows it.</summary>
public sealed class ProjectPropertiesPage(NovelProject project) {
    [Display(Order = 0)]
    [Description("The name of the novel or series. It appears on the title page of exports.")]
    public string Title {
        get => project.Name;
        set => project.Name = value;
    }

    [Display(Order = 1)]
    [Description("Who wrote it. Used on title pages and in the header of a manuscript export.")]
    public string Author {
        get => project.Author;
        set => project.Author = value;
    }

    [Display(Order = 2)]
    [Description("For example: mystery, epic fantasy, literary fiction.")]
    public string Genre {
        get => project.Genre;
        set => project.Genre = value;
    }

    [Display(Order = 3)]
    [DisplayName("Target word count")]
    [Description("How long the manuscript should be. The progress bar and Writing Progress count against it.")]
    [PropertyStep(5000)]
    public int TargetWordCount {
        get => project.TargetWordCount;
        set => project.TargetWordCount = Math.Clamp(value, 1000, 1000000);
    }

    [Display(Order = 4)]
    [Description("What the story is about, in a paragraph or two.")]
    [Editor(typeof(MultilineTextEditor), typeof(PropertyEditorBase))]
    public string Synopsis {
        get => project.Synopsis;
        set => project.Synopsis = value;
    }
}

/// <summary>
/// The Grammar Rules page: one on/off property for each rule, made at run time because the rules come from the
/// grammar engine and its plugins.
/// </summary>
public sealed class GrammarRulesPage(IEnumerable<GrammarRule> rules, NovelProject project) : CustomTypeDescriptor {
    private readonly PropertyDescriptorCollection _properties = new(
        [.. rules.Select((rule, index) => new RuleDescriptor(rule, project, index))], readOnly: true);

    public override PropertyDescriptorCollection GetProperties() {
        return _properties;
    }

    public override PropertyDescriptorCollection GetProperties(Attribute[]? attributes) {
        return _properties;
    }

    public override object GetPropertyOwner(PropertyDescriptor? pd) {
        return this;
    }

    private sealed class RuleDescriptor(GrammarRule rule, NovelProject project, int order) : PropertyDescriptor(rule.Id, [
        new DisplayNameAttribute($"{rule.Id}  {rule.Title}"),
        new DescriptionAttribute($"{rule.Category} · {rule.Severity}. {rule.Description}"),
        new DisplayAttribute { Order = order }
    ]) {
        public override Type ComponentType => typeof(GrammarRulesPage);

        public override bool IsReadOnly => false;

        public override Type PropertyType => typeof(bool);

        public override bool CanResetValue(object component) {
            return false;
        }

        public override object GetValue(object? component) {
            return !project.DisabledRules.Contains(rule.Id);
        }

        public override void ResetValue(object component) {
            SetValue(component, true);
        }

        public override void SetValue(object? component, object? value) {
            if (value is true) {
                project.DisabledRules.Remove(rule.Id);
            }
            else if (!project.DisabledRules.Contains(rule.Id)) {
                project.DisabledRules.Add(rule.Id);
            }
            OnValueChanged(component, EventArgs.Empty);
        }

        public override bool ShouldSerializeValue(object component) {
            return false;
        }
    }
}

/// <summary>The Dictionary page: the words the spell checker accepts in this project.</summary>
public sealed class DictionaryPage(NovelProject project) {
    [DisplayName("Accepted words")]
    [Description("Words the spell checker accepts in this project. Type a word and press Enter to add it; click the x on a word to remove it. "
        + "Story element names and aliases are accepted automatically.")]
    [Editor(typeof(WordListEditor), typeof(PropertyEditorBase))]
    public IList<string> Words {
        get => project.CustomDictionary;
        // The editor changes the project's own list in place; the setter is only here so the grid shows the row.
        set => _ = value;
    }
}

/// <summary>A text box of several lines, for a property grid row.</summary>
public sealed class MultilineTextEditor : PropertyEditorBase {
    public override FrameworkElement CreateElement(PropertyItem item) {
        return new TextBox {
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 120,
            MaxHeight = 220,
            VerticalContentAlignment = VerticalAlignment.Top,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
    }

    public override DependencyProperty? GetDependencyProperty() {
        return TextBox.TextProperty;
    }
}

/// <summary>Muzzle's tag input over a list of words, for a property grid row.</summary>
public sealed class WordListEditor : PropertyEditorBase {
    public override FrameworkElement CreateElement(PropertyItem item) {
        return new TagInput { Placeholder = "Word to accept, e.g. a made-up place name", MinHeight = 120, VerticalContentAlignment = VerticalAlignment.Top };
    }

    public override DependencyProperty? GetDependencyProperty() {
        return TagInput.TagsProperty;
    }
}