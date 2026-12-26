using System.Text.RegularExpressions;

namespace WritingIDE.Core.Import;

/// <summary>A heading and the lines under it, up to the next heading.</summary>
internal sealed record MarkdownBlock(int Level, string Heading, List<string> Lines);

/// <summary>A Markdown table: the header cells and one list of cells per row.</summary>
internal sealed record MarkdownTable(IReadOnlyList<string> Header, List<IReadOnlyList<string>> Rows) {
    /// <summary>The index of the first column whose header is one of the names, or -1.</summary>
    public int Column(params string[] names) {
        for (int index = 0; index < Header.Count; index++) {
            string header = Model.ForgeFields.Normalize(Header[index]);
            if (names.Any(name => header.Equals(Model.ForgeFields.Normalize(name), StringComparison.Ordinal))) {
                return index;
            }
        }
        return -1;
    }

    public bool HasColumns(params string[] names) {
        return names.All(name => Column(name) >= 0);
    }

    public static string Cell(IReadOnlyList<string> row, int column) {
        return (column >= 0) && (column < row.Count) ? row[column] : "";
    }
}

/// <summary>
/// The small part of Markdown that Novel Forge files use: headings, <c>- **Field:** value</c> lines and tables. Anything
/// these helpers do not recognise is handed back to the caller, which keeps it as unsorted text.
/// </summary>
internal static partial class ForgeMarkdown {
    public static string[] Lines(string text) {
        return text.Replace("\r\n", "\n").Replace('\r', '\n').TrimStart('\uFEFF').Split('\n');
    }

    /// <summary>
    /// Cuts a file into blocks, one per heading. The text before the first heading is a block with level 0. Headings
    /// inside a code fence are not headings.
    /// </summary>
    public static List<MarkdownBlock> Blocks(IEnumerable<string> lines) {
        List<MarkdownBlock> blocks = [new MarkdownBlock(0, "", [])];
        bool fenced = false;
        foreach (string line in lines) {
            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal)) {
                fenced = !fenced;
            }
            Match heading = fenced ? Match.Empty : HeadingPattern().Match(line);
            if (heading.Success) {
                blocks.Add(new MarkdownBlock(heading.Groups["marks"].Length, heading.Groups["text"].Value.Trim(), []));
            }
            else {
                blocks[^1].Lines.Add(line);
            }
        }
        return blocks;
    }

    /// <summary>
    /// Reads the <c>- **Field:** value</c> lines of a block. Indented lines under a field belong to its value. Every
    /// other line is returned in <paramref name="rest"/>.
    /// </summary>
    public static List<KeyValuePair<string, string>> Fields(IReadOnlyList<string> lines, out List<string> rest) {
        List<KeyValuePair<string, string>> fields = [];
        rest = [];
        bool inField = false;
        foreach (string line in lines) {
            Match match = FieldPattern().Match(line);
            if (match.Success && !RulePattern().IsMatch(line)) {
                fields.Add(new KeyValuePair<string, string>(match.Groups["label"].Value.Trim().TrimEnd(':').Trim(), match.Groups["value"].Value.Trim()));
                inField = true;
            }
            else if (inField && (line.Length > 0) && char.IsWhiteSpace(line[0]) && (line.Trim().Length > 0)) {
                KeyValuePair<string, string> last = fields[^1];
                fields[^1] = new KeyValuePair<string, string>(last.Key, last.Value.Length == 0 ? line.Trim() : $"{last.Value}\n{line.Trim()}");
            }
            else {
                inField = false;
                rest.Add(line);
            }
        }
        return fields;
    }

    /// <summary>Takes the tables out of a block. Every line that is not part of a table is returned in <paramref name="rest"/>.</summary>
    public static List<MarkdownTable> Tables(IReadOnlyList<string> lines, out List<string> rest) {
        List<MarkdownTable> tables = [];
        rest = [];
        int index = 0;
        while (index < lines.Count) {
            if (IsRow(lines[index]) && ((index + 1) < lines.Count) && SeparatorPattern().IsMatch(lines[index + 1])) {
                MarkdownTable table = new(Cells(lines[index]), []);
                index += 2;
                while ((index < lines.Count) && IsRow(lines[index])) {
                    table.Rows.Add(Cells(lines[index]));
                    index++;
                }
                tables.Add(table);
            }
            else {
                rest.Add(lines[index]);
                index++;
            }
        }
        return tables;
    }

    /// <summary>The lines as one text, without blank lines at either end.</summary>
    public static string Join(IEnumerable<string> lines) {
        return string.Join("\n", lines).Trim('\n', ' ', '\t');
    }

    public static bool IsBlank(IEnumerable<string> lines) {
        return lines.All(static line => line.Trim().Length == 0);
    }

    /// <summary>A value without the code ticks Novel Forge puts round an ID: <c>`ch-02`</c> is <c>ch-02</c>.</summary>
    public static string Unwrap(string value) {
        string text = value.Trim();
        return (text.Length >= 2) && (text[0] == '`') && (text[^1] == '`') ? text[1..^1].Trim() : text;
    }

    /// <summary>A heading without its section number or letter: "4. Characters" and "A. Story So Far".</summary>
    public static string Unnumbered(string heading) {
        return NumberPattern().Replace(heading, "").Trim();
    }

    /// <summary>The number a heading starts with ("4. Characters" is 4), or 0.</summary>
    public static int Number(string heading) {
        Match match = LeadingDigits().Match(heading);
        return match.Success && int.TryParse(match.Groups["number"].Value, out int number) ? number : 0;
    }

    /// <summary>Splits "CHR-wren-ashby — Wren Ashby" into the part before the dash and the part after it.</summary>
    public static (string Id, string Name) SplitHeading(string heading) {
        Match match = DashPattern().Match(heading);
        return match.Success ? (heading[..match.Index].Trim(), heading[(match.Index + match.Length)..].Trim()) : (heading.Trim(), "");
    }

    private static bool IsRow(string line) {
        string text = line.Trim();
        return (text.Length > 1) && (text[0] == '|');
    }

    private static List<string> Cells(string line) {
        string text = line.Trim();
        text = text[1..];
        if (text.EndsWith('|') && !text.EndsWith("\\|", StringComparison.Ordinal)) {
            text = text[..^1];
        }
        return CellSeparator().Split(text).Select(static cell => cell.Replace("\\|", "|").Trim()).ToList();
    }

    [GeneratedRegex(@"^(?<marks>#{1,6})\s+(?<text>.+?)\s*#*\s*$")]
    private static partial Regex HeadingPattern();

    [GeneratedRegex(@"^\s*[-*+]\s+\*\*(?<label>[^*]+?)\*\*:?\s*(?<value>.*)$")]
    private static partial Regex FieldPattern();

    [GeneratedRegex(@"^\s*[-*+]\s+\*\*S-[A-Za-z]+-\d+\*\*")]
    private static partial Regex RulePattern();

    [GeneratedRegex(@"^\s*\|?\s*:?-{2,}:?\s*(\|\s*:?-{2,}:?\s*)*\|?\s*$")]
    private static partial Regex SeparatorPattern();

    [GeneratedRegex(@"(?<!\\)\|")]
    private static partial Regex CellSeparator();

    [GeneratedRegex(@"^\s*(?:\d+|[A-Za-z])[.)]\s+")]
    private static partial Regex NumberPattern();

    [GeneratedRegex(@"^\s*(?<number>\d+)[.)]\s+")]
    private static partial Regex LeadingDigits();

    [GeneratedRegex(@"\s+[\u2014\u2013]\s*|\s+-\s+")]
    private static partial Regex DashPattern();
}