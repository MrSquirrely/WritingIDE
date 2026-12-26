using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace WritingIDE.Core.Model;

/// <summary>
/// Novel Forge IDs for story bible entries: a three-letter prefix and a lowercase hyphenated slug, such as
/// <c>CHR-wren-ashby</c>. An ID is permanent: renaming an entry never changes it, and it is never given to another entry.
/// </summary>
public static partial class ForgeId {
    public const string Rule = "RUL";
    public const string Place = "LOC";
    public const string Character = "CHR";
    public const string Faction = "FAC";
    public const string History = "HIS";
    public const string Culture = "CUL";
    public const string Item = "ITM";
    public const string Term = "TRM";
    public const string Arc = "ARC";
    public const string Thread = "THR";

    /// <summary>The prefix entries of a kind get. Lore has no prefix of its own in Novel Forge, so it shares Term's.</summary>
    public static string Prefix(EntityKind kind) {
        return kind switch {
            EntityKind.Character => Character,
            EntityKind.Place => Place,
            EntityKind.Item => Item,
            EntityKind.Faction => Faction,
            EntityKind.Event => History,
            EntityKind.Rule => Rule,
            EntityKind.Culture => Culture,
            _ => Term
        };
    }

    /// <summary>The kind a prefix stands for. False for prefixes that are not story elements (<c>ARC</c>, <c>THR</c>).</summary>
    public static bool TryGetKind(string prefix, out EntityKind kind) {
        EntityKind? found = prefix.ToUpperInvariant() switch {
            Character => EntityKind.Character,
            Place => EntityKind.Place,
            Item => EntityKind.Item,
            Faction => EntityKind.Faction,
            History => EntityKind.Event,
            Rule => EntityKind.Rule,
            Culture => EntityKind.Culture,
            Term => EntityKind.Term,
            _ => null
        };
        kind = found ?? default;
        return found is not null;
    }

    /// <summary>"Wren Ashby" becomes "wren-ashby": lowercase letters and digits, accents removed, everything else a hyphen.</summary>
    public static string Slug(string name) {
        StringBuilder builder = new();
        foreach (char character in name.Normalize(NormalizationForm.FormD)) {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark) {
                continue;
            }
            char lower = char.ToLowerInvariant(character);
            if (((lower >= 'a') && (lower <= 'z')) || ((lower >= '0') && (lower <= '9'))) {
                builder.Append(lower);
            }
            else if ((character == '\'') || (character == '\u2019')) {
                // "O'Brien" reads better as "obrien" than "o-brien".
            }
            else if ((builder.Length > 0) && (builder[^1] != '-')) {
                builder.Append('-');
            }
        }
        string slug = builder.ToString().Trim('-');
        return slug.Length == 0 ? "unnamed" : slug;
    }

    /// <summary>An ID for a new entry; "-2", "-3" and so on are added while <paramref name="isTaken"/> says the ID is in use.</summary>
    public static string Create(string prefix, string name, Func<string, bool> isTaken) {
        string baseId = $"{prefix}-{Slug(name)}";
        string candidate = baseId;
        int counter = 2;
        while (isTaken(candidate)) {
            candidate = $"{baseId}-{counter++}";
        }
        return candidate;
    }

    public static bool IsValid(string id) {
        return IdPattern().IsMatch(id);
    }

    /// <summary>Splits "CHR-wren-ashby" into "CHR" and "wren-ashby".</summary>
    public static bool TryParse(string id, out string prefix, out string slug) {
        Match match = IdPattern().Match(id.Trim());
        prefix = match.Groups["prefix"].Value;
        slug = match.Groups["slug"].Value;
        return match.Success;
    }

    [GeneratedRegex(@"^(?<prefix>[A-Z]{3})-(?<slug>[a-z0-9]+(?:-[a-z0-9]+)*)$")]
    private static partial Regex IdPattern();
}

/// <summary>
/// A chapter ID: <c>ch-07</c>, or a special chapter such as <c>ch-00-prologue</c> and <c>ch-07a-interlude</c>. Two digits,
/// three only from chapter 100 on. Chapters sort by their number, then the letter, then the label.
/// </summary>
public readonly partial record struct ChapterRef(int Number, string Suffix = "", string Label = "") : IComparable<ChapterRef> {
    public bool IsSpecial => (Suffix.Length > 0) || (Label.Length > 0);

    /// <summary>Reads "ch-07", "7", "ch7", "chapter 7", "CH-07a-interlude" and a file name such as "ch-07.md".</summary>
    public static bool TryParse(string? text, out ChapterRef chapter) {
        Match match = Pattern().Match(text ?? "");
        if (!match.Success || !int.TryParse(match.Groups["number"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int number)) {
            chapter = default;
            return false;
        }
        chapter = new ChapterRef(number, match.Groups["suffix"].Value.ToLowerInvariant(), match.Groups["label"].Value.ToLowerInvariant());
        return true;
    }

    public int CompareTo(ChapterRef other) {
        int byNumber = Number.CompareTo(other.Number);
        if (byNumber != 0) {
            return byNumber;
        }
        int bySuffix = string.CompareOrdinal(Suffix, other.Suffix);
        return bySuffix != 0 ? bySuffix : string.CompareOrdinal(Label, other.Label);
    }

    public override string ToString() {
        return $"ch-{Number.ToString("D2", CultureInfo.InvariantCulture)}{Suffix}{(Label.Length > 0 ? "-" + Label : "")}";
    }

    [GeneratedRegex(@"^\s*(?:ch(?:apter)?[\s\-_.]*)?(?<number>\d{1,4})(?<suffix>[a-z])?(?:-(?<label>[a-z0-9]+(?:-[a-z0-9]+)*))?(?:\.md)?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex Pattern();
}

/// <summary>A scene ID: <c>ch-07.s2</c> is scene 2 of chapter 7.</summary>
public readonly partial record struct SceneRef(ChapterRef Chapter, int Scene) {
    public static bool TryParse(string? text, out SceneRef scene) {
        Match match = Pattern().Match(text ?? "");
        if (match.Success && ChapterRef.TryParse(match.Groups["chapter"].Value, out ChapterRef chapter)
            && int.TryParse(match.Groups["scene"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int number)) {
            scene = new SceneRef(chapter, number);
            return true;
        }
        scene = default;
        return false;
    }

    public override string ToString() {
        return $"{Chapter}.s{Scene.ToString(CultureInfo.InvariantCulture)}";
    }

    [GeneratedRegex(@"^\s*(?<chapter>[^.\s]+)\.s(?<scene>\d{1,3})\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex Pattern();
}

/// <summary>
/// The comment lines Novel Forge wraps each scene of a chapter in: <c>&lt;!-- scene:ch-07.s2 --&gt;</c> before it and
/// <c>&lt;!-- /scene:ch-07.s2 --&gt;</c> after it. They stay in the chapter text, and are not prose.
/// </summary>
public static class SceneMarker {
    /// <summary>True when a scene marker starts at <paramref name="index"/>; <paramref name="length"/> is how long it is.</summary>
    public static bool TryRead(string text, int index, out int length) {
        length = 0;
        if (string.CompareOrdinal(text, index, "<!--", 0, 4) != 0) {
            return false;
        }
        int end = text.IndexOf("-->", index + 4, StringComparison.Ordinal);
        if ((end < 0) || (text.IndexOf('\n', index, end - index) >= 0)) {
            return false;
        }
        ReadOnlySpan<char> inner = text.AsSpan(index + 4, end - index - 4).Trim();
        if (!inner.StartsWith("scene:", StringComparison.OrdinalIgnoreCase) && !inner.StartsWith("/scene:", StringComparison.OrdinalIgnoreCase)) {
            return false;
        }
        length = end + 3 - index;
        return true;
    }

    /// <summary>Every scene marker in a text, in order: where it is, how long, the scene it names and whether it closes the scene.</summary>
    public static IReadOnlyList<(int Offset, int Length, string Scene, bool IsClosing)> Find(string text) {
        List<(int Offset, int Length, string Scene, bool IsClosing)> markers = [];
        int index = text.IndexOf("<!--", StringComparison.Ordinal);
        while (index >= 0) {
            if (TryRead(text, index, out int length)) {
                string inner = text.Substring(index + 4, length - 7).Trim();
                bool closing = inner.StartsWith('/');
                markers.Add((index, length, inner[(inner.IndexOf(':') + 1)..].Trim(), closing));
                index += length;
            }
            else {
                index += 4;
            }
            index = index < text.Length ? text.IndexOf("<!--", index, StringComparison.Ordinal) : -1;
        }
        return markers;
    }

    /// <summary>
    /// The text with every scene marker replaced by spaces of the same length, so that checks of the prose do not see
    /// them and every offset stays where it was.
    /// </summary>
    public static string Mask(string text) {
        IReadOnlyList<(int Offset, int Length, string Scene, bool IsClosing)> markers = Find(text);
        if (markers.Count == 0) {
            return text;
        }
        char[] characters = text.ToCharArray();
        foreach ((int offset, int length, _, _) in markers) {
            Array.Fill(characters, ' ', offset, length);
        }
        return new string(characters);
    }
}