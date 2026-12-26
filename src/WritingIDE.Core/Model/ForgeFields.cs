using System.Collections.ObjectModel;
using System.Text;
using System.Text.RegularExpressions;

namespace WritingIDE.Core.Model;

/// <summary>
/// The fields Novel Forge gives each kind of entry, and loose matching of labels. Real files vary ("Want" for
/// "Want (external)", "Appearance" for "Species / appearance"), so a label matches a field when they are the same
/// once case, punctuation and bracketed qualifiers are ignored, or when it names one side of an "a / b" field.
/// </summary>
public static class ForgeFields {
    public static IReadOnlyList<string> Character { get; } = [
        "Role", "Species / appearance", "Pronouns", "Age", "Want (external)", "Need (internal)", "Wound / lie believed", "Arc", "Voice",
        "Skills / limits", "Key relationships", "Secrets", "Do-not-break", "Story use"
    ];

    public static IReadOnlyList<string> Place { get; } = [
        "Type", "Sensory signature", "Who controls it", "Who goes there and why", "Dangers / rules of the place", "Connected to", "Significance", "Story use"
    ];

    public static IReadOnlyList<string> Faction { get; } = [
        "Purpose / ideology", "Leader(s)", "Members of note", "Resources", "Methods", "Public reputation vs reality", "Stance toward protagonists",
        "Internal fractures", "Story use"
    ];

    public static IReadOnlyList<string> Rule { get; } = [
        "Statement", "Mechanism", "Cost / limit", "Who can / can't", "Failure modes & drawbacks", "Known exceptions", "How characters exploit it",
        "What it can never do", "Story implications", "First shown"
    ];

    public static IReadOnlyList<string> Item { get; } = [
        "Description", "Origin", "Current holder", "Powers / function", "Limits / cost", "Who wants it", "Story use"
    ];

    public static IReadOnlyList<string> History { get; } = [
        "When", "What happened", "Who caused it", "Who remembers it how", "Physical traces today", "Relevance now", "Story use"
    ];

    public static IReadOnlyList<string> Culture { get; } = [
        "Practice", "Who observes it", "Meaning", "Taboos", "Sensory details", "How outsiders see it", "Story use"
    ];

    public static IReadOnlyList<string> Term { get; } = [
        "Definition", "Who uses it", "Register", "Example usage", "Do-not-confuse-with"
    ];

    /// <summary>What a legacy Lore entry starts with: it is a catch-all, so it keeps the fields it always had.</summary>
    public static IReadOnlyList<string> Lore { get; } = ["Category", "Rules"];

    /// <summary>The fields of a character's state block in the bible's Dynamic State section.</summary>
    public static IReadOnlyList<string> State { get; } = [
        "Location", "Physical condition", "Emotional state", "Inventory / carried", "Appearance changes", "Knows", "Doesn't know (yet)", "Goal right now"
    ];

    public static IReadOnlyList<string> BibleHeader { get; } = [
        "Series / Book", "Genre / Subgenre", "Target length", "Audience & content notes", "Last updated", "State as of"
    ];

    public static IReadOnlyList<string> Premise { get; } = [
        "Logline", "Hook / promise of the premise", "Central question", "Themes", "Tone & comps", "Romance spine"
    ];

    public static IReadOnlyList<string> Setting { get; } = [
        "Era / technology level", "Geography overview", "Calendar & timekeeping", "Travel times"
    ];

    public static IReadOnlyList<string> PlotStructure { get; } = ["Structure model", "POV plan"];

    public static IReadOnlyList<string> OutlineHeader { get; } = [
        "Chapter POV(s)", "Story date / time", "Picks up from", "Chapter purpose", "Arc beats served", "Threads", "Target length", "Characters present", "Last updated"
    ];

    public static IReadOnlyList<string> OutlineScene { get; } = [
        "POV", "Location / time", "Present", "Entering state", "Scene goal", "Conflict / obstacle", "Turning point", "Outcome", "Exit state",
        "Continuity anchors", "Must include", "Target words"
    ];

    public static IReadOnlyList<string> RecapHeader { get; } = ["Last synced chapter", "Total drafted words", "Last updated"];

    public static IReadOnlyList<string> RecapChapter { get; } = [
        "POV", "When / where", "Duration", "Summary", "Character changes", "Reveals / info gained", "Threads", "Notable lines & images", "Ends on", "Words"
    ];

    public static IReadOnlyList<string> StyleHeader { get; } = ["Guide name", "Version", "Derived from", "Last updated", "Portability check"];

    /// <summary>Labels WritingIDE projects used before Novel Forge, and the field each one means.</summary>
    private static readonly Dictionary<EntityKind, (string Label, string Field)[]> Synonyms = new() {
        [EntityKind.Character] = [("Goal", "Want (external)"), ("Relationships", "Key relationships")],
        [EntityKind.Item] = [("Owner", "Current holder"), ("Belongs to", "Current holder"), ("Owned by", "Current holder"), ("Holder", "Current holder")],
        [EntityKind.Event] = [("Date", "When")]
    };

    /// <summary>The Novel Forge fields of a kind, in the order Novel Forge writes them.</summary>
    public static IReadOnlyList<string> For(EntityKind kind) {
        return kind switch {
            EntityKind.Character => Character,
            EntityKind.Place => Place,
            EntityKind.Item => Item,
            EntityKind.Faction => Faction,
            EntityKind.Event => History,
            EntityKind.Rule => Rule,
            EntityKind.Culture => Culture,
            EntityKind.Term => Term,
            _ => Lore
        };
    }

    /// <summary>A label reduced for comparison: lowercase, bracketed qualifiers and punctuation removed ("Leader(s)" and "Leader" are equal).</summary>
    public static string Normalize(string label) {
        StringBuilder builder = new();
        int depth = 0;
        foreach (char character in label) {
            if (character == '(') {
                depth++;
            }
            else if (character == ')') {
                depth = Math.Max(0, depth - 1);
            }
            else if (depth > 0) {
                continue;
            }
            else if (char.IsLetterOrDigit(character)) {
                builder.Append(char.ToLowerInvariant(character));
            }
            else if (character == '/') {
                builder.Append('/');
            }
            else if ((character != '\'') && (character != '\u2019') && (builder.Length > 0) && (builder[^1] != ' ')) {
                builder.Append(' ');
            }
        }
        return string.Join("/", builder.ToString().Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>True when <paramref name="label"/> names <paramref name="field"/>, loosely.</summary>
    public static bool Matches(string label, string field) {
        string left = Normalize(label);
        string right = Normalize(field);
        if (left.Length == 0) {
            return false;
        }
        if (SameWord(left, right)) {
            return true;
        }
        // "Appearance" names "Species / appearance"; a two-sided label only matches a field with both sides.
        return !left.Contains('/') && right.Split('/').Any(part => SameWord(left, part));
    }

    /// <summary>The Novel Forge field of this kind that a label means, or null when it is a custom field.</summary>
    public static string? Canonical(EntityKind kind, string label) {
        IReadOnlyList<string> fields = For(kind);
        string? direct = fields.FirstOrDefault(field => Matches(label, field));
        if (direct is not null) {
            return direct;
        }
        if (Synonyms.TryGetValue(kind, out (string Label, string Field)[]? synonyms)) {
            foreach ((string synonym, string field) in synonyms) {
                if (Matches(label, synonym) && fields.Contains(field)) {
                    return field;
                }
            }
        }
        return null;
    }

    /// <summary>The attribute of an entity that holds a field, under whatever label the writer or a file gave it.</summary>
    public static EntityAttribute? Find(StoryEntity entity, string field) {
        string canonical = Canonical(entity.Kind, field) ?? field;
        return entity.Attributes.FirstOrDefault(attribute => attribute.Key.Equals(field, StringComparison.OrdinalIgnoreCase))
            ?? entity.Attributes.FirstOrDefault(attribute => Matches(attribute.Key, canonical) || (Canonical(entity.Kind, attribute.Key) == canonical));
    }

    private static bool SameWord(string left, string right) {
        return (left == right) || ((left.Length > 3) && (right.Length > 3) && (left.TrimEnd('s') == right.TrimEnd('s')));
    }
}

/// <summary>
/// An ordered list of labelled values, as in a Novel Forge header or entry (<c>- **Field name:** value</c>). Fields
/// may be missing, extra or labelled slightly differently, so lookups match labels loosely.
/// </summary>
public sealed class FieldList : ObservableCollection<EntityAttribute> {
    public EntityAttribute? Find(string label) {
        return this.FirstOrDefault(field => field.Key.Equals(label, StringComparison.OrdinalIgnoreCase))
            ?? this.FirstOrDefault(field => ForgeFields.Matches(field.Key, label) || ForgeFields.Matches(label, field.Key));
    }

    /// <summary>The value of a field, or "" when it is missing.</summary>
    public string Get(string label) {
        return Find(label)?.Value ?? "";
    }

    /// <summary>Sets a field, adding it at the end when it is missing.</summary>
    public void Set(string label, string value) {
        EntityAttribute? field = Find(label);
        if (field is null) {
            Add(new EntityAttribute(label, value));
        }
        else {
            field.Value = value;
        }
    }
}

/// <summary>
/// Tags Novel Forge puts on a value: <c>(proposed)</c> for something the author has not confirmed, and
/// <c>(stub from ch-NN)</c> for an entry created because a name appeared in a chapter. They stay in the value, and are
/// shown as badges.
/// </summary>
public static partial class ForgeTags {
    public const string Proposed = "proposed";

    /// <summary>The value without its tags, and the tags ("proposed", "stub from ch-03").</summary>
    public static (string Text, IReadOnlyList<string> Tags) Split(string value) {
        List<string> tags = [];
        string text = TagPattern().Replace(value, match => {
            tags.Add(WhiteSpace().Replace(match.Groups["tag"].Value.ToLowerInvariant(), " "));
            return "";
        });
        return (WhiteSpace().Replace(text, " ").Trim(), tags);
    }

    /// <summary>The value as plain text: no tags, and "" for a comment placeholder.</summary>
    public static string Strip(string value) {
        return IsPlaceholder(value) ? "" : Split(value).Text;
    }

    /// <summary>True for a value that is only an HTML comment, which a template uses for "nothing here yet".</summary>
    public static bool IsPlaceholder(string value) {
        return CommentPattern().Replace(value, "").Trim().Length == 0;
    }

    public static string AddTag(string value, string tag) {
        return Split(value).Tags.Contains(tag, StringComparer.OrdinalIgnoreCase) ? value : $"{value.TrimEnd()} ({tag})".TrimStart();
    }

    [GeneratedRegex(@"\s*\((?<tag>proposed|stub\s+from\s+ch-[0-9a-z\-]+)\)", RegexOptions.IgnoreCase)]
    private static partial Regex TagPattern();

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex CommentPattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhiteSpace();
}