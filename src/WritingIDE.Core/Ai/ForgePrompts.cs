using System.Text;

using WritingIDE.Core.Export;
using WritingIDE.Core.Model;
using WritingIDE.Core.Workflow;

namespace WritingIDE.Core.Ai;

/// <summary>
/// The prompts behind the Novel Forge workflow steps. Each sends only what its chapter needs
/// (<see cref="ForgeContext"/>): the entries it names, their state, the recap up to it, and the core of the style
/// guide. None sends the whole bible or the whole manuscript.
/// </summary>
public static class ForgePrompts {
    private const string Persona = "You are an experienced fiction editor helping a novelist keep a story bible, outlines and a recap. "
        + "Use only the material provided. Never invent facts about the story that the material does not support, and say so in the place provided when you are unsure.";

    /// <summary>Bible: suggestions for the gaps, one per number. The writer edits them before anything is saved.</summary>
    public static IReadOnlyList<AiMessage> BibleGaps(NovelProject project, IReadOnlyList<BibleGap> gaps) {
        StringBuilder known = new();
        foreach (EntityAttribute field in project.Bible.Header.Concat(project.Bible.Premise).Concat(project.Bible.Setting).Concat(project.Bible.PlotStructure)
            .Where(static field => (field.Value.Trim().Length > 0) && !ForgeTags.IsPlaceholder(field.Value))) {
            known.Append($"- {field.Key}: {field.Value.Trim()}\n");
        }
        foreach (StoryEntity entity in project.Entities.Where(static entity => entity.Summary.Trim().Length > 0)) {
            known.Append($"- {entity.ForgeId} ({entity.Name}): {entity.Summary.Trim()}\n");
        }
        StringBuilder questions = new();
        for (int index = 0; index < gaps.Count; index++) {
            questions.Append($"{index + 1}. {gaps[index].Target} \u2014 {gaps[index].Field}\n");
        }
        return [
            AiMessage.System(Persona),
            AiMessage.User("My story bible has gaps. Suggest a short answer for each numbered gap below, consistent with what the bible already says. "
                + "Leave a gap out when the material gives you nothing to go on. "
                + "Reply with a JSON array only: [{\"n\": 1, \"answer\": \"...\"}].\n\n"
                + $"What the bible says so far:\n{known.ToString().TrimEnd()}\n\nGaps:\n{questions.ToString().TrimEnd()}")
        ];
    }

    /// <summary>Lore: the standard fields of one entry, from a short idea and the entries it may relate to.</summary>
    public static IReadOnlyList<AiMessage> Lore(NovelProject project, StoryEntity entity, string idea) {
        StringBuilder known = new();
        foreach (EntityAttribute field in project.Bible.Premise.Concat(project.Bible.Setting).Where(static field => (field.Value.Trim().Length > 0) && !ForgeTags.IsPlaceholder(field.Value))) {
            known.Append($"- {field.Key}: {field.Value.Trim()}\n");
        }
        string index = string.Join("\n", project.Entities.Where(other => !ReferenceEquals(other, entity))
            .Select(static other => $"- {other.ForgeId}: {other.Name}{(other.Summary.Trim().Length > 0 ? $" \u2014 {other.Summary.Trim()}" : "")}"));
        string current = string.Join("\n", entity.Attributes.Where(static field => (field.Value.Trim().Length > 0) && !ForgeTags.IsPlaceholder(field.Value)).Select(static field => $"- **{field.Key}:** {field.Value.Trim()}"));
        string fields = string.Join(", ", ForgeFields.For(entity.Kind).Prepend("One-line hook"));
        return [
            AiMessage.System(Persona),
            AiMessage.User($"Write one story-bible entry: a {entity.KindInfo.DisplayName.ToLowerInvariant()} called \"{entity.Name}\".\n"
                + (idea.Trim().Length > 0 ? $"The idea: {idea.Trim()}\n" : "")
                + $"Fill these fields, one per line, as `- **Field:** value`: {fields}. Refer to other entries by their ID. Leave out a field you have nothing for. Reply with the field lines only.\n\n"
                + (known.Length > 0 ? $"The book:\n{known.ToString().TrimEnd()}\n\n" : "")
                + (index.Length > 0 ? $"Entries that exist (index only):\n{index}\n\n" : "")
                + (current.Length > 0 ? $"What this entry says now (keep it unless the idea changes it):\n{current}" : ""))
        ];
    }

    /// <summary>Outline: scenes for a chapter, planned from state, threads and the previous chapter's "Ends on".</summary>
    public static IReadOnlyList<AiMessage> Outline(NovelProject project, Chapter chapter, string text, string direction) {
        string id = chapter.ForgeId;
        string existing = ForgeExporter.OutlineText(chapter);
        return [
            AiMessage.System(Persona),
            AiMessage.User($"Plan chapter {id} (\"{chapter.Title}\") as a beat sheet of scenes. Start from how the previous chapter ends, use the characters' current state, and move the open threads and arc beats that belong here.\n"
                + (direction.Trim().Length > 0 ? $"What I want from this chapter: {direction.Trim()}\n" : "")
                + "Reply in exactly this Markdown shape and nothing else:\n\n"
                + $"# {id} \u2014 {chapter.Title} \u00B7 Beat Sheet\n\n- **Status:** draft-outline\n"
                + string.Join("\n", ForgeFields.OutlineHeader.Select(static label => $"- **{label}:** ...")) + "\n\n"
                + "## Scene 1 \u2014 Title\n\n"
                + string.Join("\n", ForgeFields.OutlineScene.Take(6).Select(static label => $"- **{label}:** ...")) + "\n- **Beats:**\n  1. ...\n  2. ...\n"
                + string.Join("\n", ForgeFields.OutlineScene.Skip(6).Select(static label => $"- **{label}:** ...")) + "\n\n"
                + "## Chapter Turn\n\n- **Ends on:** ...\n- **Open question:** ...\n\n"
                + "Name entries and threads by their ID. Outcome is one of yes, yes-but, no, no-and.\n\n"
                + ForgeContext.Build(project, chapter, text, withStyle: false)
                + (existing.Length > 0 ? $"\n\n## The outline so far (improve it; keep what I filled in)\n{existing}" : ""))
        ];
    }

    /// <summary>Draft: the prose of one scene, from its outline and the style guide.</summary>
    public static IReadOnlyList<AiMessage> Draft(NovelProject project, Chapter chapter, string text, OutlineScene scene) {
        string id = chapter.ForgeId;
        StringBuilder plan = new();
        plan.Append($"Scene {scene.Number}{(scene.Title.Length > 0 ? $" \u2014 {scene.Title}" : "")}\n");
        foreach (EntityAttribute field in scene.Fields.Where(static field => field.Value.Trim().Length > 0)) {
            plan.Append($"- {field.Key}: {field.Value.Trim()}\n");
        }
        if (scene.Beats.Count > 0) {
            plan.Append("Beats:\n");
            for (int index = 0; index < scene.Beats.Count; index++) {
                plan.Append($"  {index + 1}. {scene.Beats[index].Text}\n");
            }
        }
        string before = scene.Number > 1 ? DraftStep.SceneText(text, id, scene.Number - 1) : "";
        string tail = before.Length > 1500 ? before[^1500..] : before;
        return [
            AiMessage.System(Persona + " When asked to draft, reply with the prose of the scene only: no heading, no scene markers, no notes."),
            AiMessage.User($"Draft scene {scene.Number} of chapter {id} (\"{chapter.Title}\"). Follow the scene plan beat by beat, obey every style rule, and contradict nothing in the entries or their current state. "
                + "Do not write past the scene's outcome.\n\n"
                + $"## Scene plan\n{plan.ToString().TrimEnd()}\n\n"
                + (tail.Length > 0 ? $"## The end of the scene before it (for the join; do not repeat it)\n{tail}\n\n" : "")
                + ForgeContext.Build(project, chapter, text + "\n" + plan, withStyle: true))
        ];
    }

    /// <summary>Sync: what happened in a finished chapter, read from its prose, as a JSON record.</summary>
    public static IReadOnlyList<AiMessage> Sync(NovelProject project, Chapter chapter, string text) {
        string id = chapter.ForgeId;
        return [
            AiMessage.System(Persona),
            AiMessage.User($"Chapter {id} (\"{chapter.Title}\") is finished. Record what happened in it, working only from the prose below (not from any plan).\n"
                + "Reply with one JSON object only, in this shape; leave out what the chapter does not change:\n"
                + "{\n"
                + $"  \"recap\": {{{string.Join(", ", ForgeFields.RecapChapter.Where(static label => label != "Words").Select(static label => $"\"{label}\": \"...\""))}}},\n"
                + "  \"timeline\": {\"story_date\": \"...\", \"elapsed\": \"...\", \"locations\": \"...\", \"pov\": \"...\"},\n"
                + $"  \"state\": [{{\"entry\": \"CHR-id\", \"field\": \"one of: {string.Join(" | ", ForgeFields.State)}\", \"value\": \"what is true at the end of the chapter\"}}],\n"
                + "  \"relationships\": [{\"pair\": \"CHR-a \u2194 CHR-b\", \"status\": \"...\", \"trend\": \"\u2191 or \u2192 or \u2193\", \"last_shift\": \"...\"}],\n"
                + "  \"world\": [{\"element\": \"...\", \"state\": \"...\"}],\n"
                + "  \"threads\": [{\"thread\": \"THR-id, or the setup in a sentence for a new thread\", \"status\": \"open | advanced | paid off | abandoned\"}],\n"
                + "  \"beats\": [{\"beat\": \"the beat's name\", \"status\": \"done\"}],\n"
                + "  \"new_names\": [{\"name\": \"...\", \"kind\": \"Character | Place | Item | Faction | History | Rule | Culture | Term\", \"hook\": \"one line\"}],\n"
                + "  \"flags\": [\"anything a later chapter must keep straight\"],\n"
                + "  \"conflicts\": [\"where the prose contradicts a fixed fact of an entry: quote the prose, name the entry's ID and the fact\"],\n"
                + $"  \"story_so_far\": \"the whole story so far including this chapter, at most {StoryRecap.StorySoFarWordLimit} words\"\n"
                + "}\n"
                + "The fixed facts of an entry (the lines directly under its name) never change: if the prose disagrees with one, put it under conflicts and nowhere else. "
                + "Only list a name under new_names when no entry below has it.\n\n"
                + ForgeContext.Build(project, chapter, text, withStyle: false)
                + $"\n\n## Chapter {id}\n{SceneMarker.Mask(text).Trim()}")
        ];
    }

    /// <summary>Audit: findings on a chapter against the entries, state, recap, outline and core style rules.</summary>
    public static IReadOnlyList<AiMessage> Audit(NovelProject project, Chapter chapter, string text) {
        string id = chapter.ForgeId;
        string outline = ForgeExporter.OutlineText(chapter);
        return [
            AiMessage.System(Persona + " You report problems; you do not rewrite."),
            AiMessage.User($"Audit chapter {id} (\"{chapter.Title}\") against the material below: continuity with the entries, their state and the recap; point of view and tense; the style rules; whether it follows its outline; whether characters act and speak in character.\n"
                + "Reply in exactly this Markdown shape and nothing else:\n\n"
                + $"# Audit \u2014 {id} \u2014 {chapter.Title}\n\n## Verdict\n\nOne or two sentences.\n\n## Findings\n\n"
                + "| # | Sev | Category | Location | Issue | Rule / Source | Suggested fix |\n|---|---|---|---|---|---|---|\n"
                + $"| 1 | Critical, Major or Minor | Continuity, Style, POV, Dialogue, Pacing or Outline | {id}.s1 \u00B7 \"a few exact words from the chapter\" | ... | an entry ID or a style rule ID | ... |\n\n"
                + "## Outline Adherence\n\n...\n\n## Voice Profile\n\n...\n\n## Suggested /revise Commands\n\n- ...\n\n"
                + "Report only real problems, each with the exact words it is about. If there are none, leave the table with its header only.\n\n"
                + ForgeContext.Build(project, chapter, text, withStyle: true)
                + (outline.Length > 0 ? $"\n\n## The chapter's outline\n{outline}" : "")
                + $"\n\n## Chapter {id}\n{text.Trim()}")
        ];
    }

    /// <summary>Revise: one passage rewritten to an instruction, with the entries it names and the core style rules.</summary>
    public static IReadOnlyList<AiMessage> Revise(NovelProject project, Chapter chapter, string passage, string instruction, string surrounding) {
        return [
            AiMessage.System(Persona + " When asked to rewrite, reply with the rewritten passage only: no preamble, no quotes, no notes. Keep any <!-- scene --> marker lines exactly as they are."),
            AiMessage.User($"Rewrite this passage of chapter {chapter.ForgeId}. {instruction.Trim()}\n"
                + "Change nothing the instruction does not ask for, keep the voice, obey the style rules, and contradict nothing in the entries or their state.\n\n"
                + (surrounding.Length > 0 ? $"## Around it (do not rewrite this)\n{surrounding}\n\n" : "")
                + $"## Passage\n{passage}\n\n"
                + ForgeContext.Build(project, chapter, passage, withStyle: true, withRecap: false))
        ];
    }

    /// <summary>Style: a style guide's rules drawn from sample prose, with nothing of the plot in it.</summary>
    public static IReadOnlyList<AiMessage> Style(string name, string sample) {
        StringBuilder shape = new();
        foreach (StyleSectionInfo section in StyleGuide.StandardSections) {
            shape.Append($"## {section.Number}. {section.Title}\n\n{(section.HasRules ? $"- **{section.RulePrefix}-1** ...\n" : "...\n")}\n");
        }
        return [
            AiMessage.System(Persona),
            AiMessage.User("Describe the prose style of the sample below as a reusable style guide: rules another writer could follow to sound like it. "
                + "It must be portable: no character names, place names or plot from the sample.\n"
                + "Reply in exactly this Markdown shape and nothing else:\n\n"
                + $"# Style Guide \u2014 {name}\n\n- **Guide name:** {name}\n- **Version:** 1.0\n- **Derived from:** sample chapters\n\n{shape.ToString().TrimEnd()}\n\n"
                + $"## Sample\n{sample.Trim()}")
        ];
    }
}