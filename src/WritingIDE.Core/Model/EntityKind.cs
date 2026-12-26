namespace WritingIDE.Core.Model;

/// <summary>The kinds of story elements a project can contain (the "types" of a novel project).</summary>
public enum EntityKind {
    Character,
    Place,
    Item,
    Faction,
    Event,
    Lore,

    // Added for Novel Forge. New kinds go at the end: EntityKindInfo.All is indexed by the enum's value.
    Rule,
    Culture,
    Term
}

/// <summary>
/// Static metadata describing an <see cref="EntityKind"/>: names, icon, colour, IntelliSense trigger keywords and default
/// attributes. The default attributes are the fields Novel Forge gives an entry of that kind (see <see cref="ForgeFields"/>).
/// </summary>
public sealed record EntityKindInfo(
    EntityKind Kind,
    string DisplayName,
    string PluralName,
    string Glyph,
    string ColorHex,
    IReadOnlyList<string> TriggerKeywords,
    IReadOnlyList<string> DefaultAttributes,
    string Description) {
    public static IReadOnlyList<EntityKindInfo> All { get; } = [
        new(EntityKind.Character, "Character", "Characters", "\uE77B", "#267F99",
            ["person", "character", "char"],
            ForgeFields.Character,
            "A person in your story: protagonist, antagonist or supporting cast."),
        new(EntityKind.Place, "Place", "Places", "\uE707", "#098658",
            ["place", "location", "loc"],
            ForgeFields.Place,
            "A location: a city, a building, a room, a world."),
        new(EntityKind.Item, "Item", "Items", "\uE7B8", "#795E26",
            ["item", "object"],
            ForgeFields.Item,
            "An object that matters to the plot: an heirloom, a weapon, a letter."),
        new(EntityKind.Faction, "Faction", "Factions", "\uE716", "#0451A5",
            ["faction", "group", "org"],
            ForgeFields.Faction,
            "A group, family, organisation or nation."),
        // Novel Forge calls this kind History (HIS); the enum keeps its name so saved projects and extensions still read.
        new(EntityKind.Event, "History", "History", "\uE787", "#AF00DB",
            ["event", "history"],
            ForgeFields.History,
            "Something that happened, or will: a battle, a wedding, a storm, the founding of a city."),
        new(EntityKind.Lore, "Lore", "Lore", "\uE7BE", "#C25E00",
            ["lore", "concept"],
            ForgeFields.Lore,
            "Worldbuilding that is not a rule, a custom or a term: a creature type, an institution, anything else."),
        new(EntityKind.Rule, "Rule", "World Rules", "\uE945", "#B5489B",
            ["rule", "magic", "law"],
            ForgeFields.Rule,
            "How the world or its magic works: what it does, what it costs and what it can never do."),
        new(EntityKind.Culture, "Culture", "Culture", "\uE909", "#2E8B8B",
            ["culture", "practice"],
            ForgeFields.Culture,
            "A practice, belief or tradition: who observes it, what it means and what is taboo."),
        new(EntityKind.Term, "Term", "Terms", "\uE8D2", "#6B7A3A",
            ["term", "word"],
            ForgeFields.Term,
            "A word of the story's world: what it means, who says it and how.")
    ];

    /// <summary>The prefix of this kind's Novel Forge IDs, such as "CHR".</summary>
    public string IdPrefix => ForgeId.Prefix(Kind);

    public static EntityKindInfo Get(EntityKind kind) {
        return All[(int)kind];
    }

    /// <summary>Resolves an IntelliSense trigger keyword (e.g. "person") to an entity kind.</summary>
    public static bool TryGetKindForKeyword(string keyword, out EntityKind kind) {
        foreach (EntityKindInfo info in All) {
            foreach (string trigger in info.TriggerKeywords) {
                if (string.Equals(trigger, keyword, StringComparison.OrdinalIgnoreCase)) {
                    kind = info.Kind;
                    return true;
                }
            }
        }
        kind = default;
        return false;
    }
}