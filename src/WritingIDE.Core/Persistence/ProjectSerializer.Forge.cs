using System.Text.Json.Serialization;

using WritingIDE.Core.Model;

namespace WritingIDE.Core.Persistence;

/// <summary>
/// The Novel Forge part of the project file (format version 3): bible sections, arcs, dynamic state, recap, style guide,
/// outlines and audits. Everything here is left out of the file while it is empty, so a project that uses none of it
/// reads much as it did in version 2.
/// </summary>
public static partial class ProjectSerializer {
    /// <summary>Reads what does not depend on chapters or story elements. Retired IDs come first, so no new ID reuses one.</summary>
    private static void ReadForge(ProjectFileDto dto, NovelProject project) {
        project.RetiredForgeIds.AddRange(dto.RetiredIds ?? []);
        project.ForgeSettings = dto.ForgeSettings ?? "";
        if (dto.Bible is BibleDto bible) {
            Fill(project.Bible.Header, bible.Header);
            Fill(project.Bible.Premise, bible.Premise);
            Fill(project.Bible.Setting, bible.Setting);
            Fill(project.Bible.PlotStructure, bible.PlotStructure);
            foreach (ChangelogDto entry in bible.Changelog ?? []) {
                project.Bible.Changelog.Add(new ChangelogEntry(entry.Date, entry.Command, entry.Change));
            }
        }
        foreach (ArcDto arcDto in dto.Arcs ?? []) {
            PlotArc arc = new(arcDto.Name) { ForgeId = arcDto.ForgeId ?? "" };
            foreach (BeatDto beat in arcDto.Beats) {
                arc.Beats.Add(ToBeat(beat));
            }
            project.Arcs.Add(arc);
        }
        foreach (RelationshipStateDto row in dto.RelationshipMatrix ?? []) {
            project.RelationshipMatrix.Add(new RelationshipState { Pair = row.Pair, Status = row.Status, Trend = row.Trend, LastShift = row.LastShift, AsOf = row.AsOf });
        }
        foreach (WorldStateDto row in dto.WorldState ?? []) {
            project.WorldState.Add(new WorldStateValue { Element = row.Element, State = row.State, AsOf = row.AsOf });
        }
        foreach (UnsortedDto unsorted in dto.Unsorted ?? []) {
            project.Unsorted.Add(new UnsortedText(unsorted.Source, unsorted.Text));
        }
        if (dto.Recap is RecapDto recap) {
            Fill(project.Recap.Header, recap.Header);
            project.Recap.StorySoFar = recap.StorySoFar;
            project.Recap.Unsorted = recap.Unsorted;
            foreach (DigestDto digest in recap.Digests ?? []) {
                project.Recap.Digests.Add(new ArcDigest { Title = digest.Title, Events = digest.Events, Turns = digest.Turns, StillLoadBearing = digest.StillLoadBearing });
            }
            foreach (ChapterRecapDto chapter in recap.Chapters ?? []) {
                ChapterRecap entry = new() { ChapterId = chapter.Chapter, Title = chapter.Title, FoldedInto = chapter.FoldedInto ?? "" };
                Fill(entry.Fields, chapter.Fields);
                project.Recap.Chapters.Add(entry);
            }
            foreach (TimelineRowDto row in recap.Timeline ?? []) {
                project.Recap.Timeline.Add(new TimelineRow { Chapter = row.Chapter, StoryDate = row.StoryDate, Elapsed = row.Elapsed, Locations = row.Locations, PointOfView = row.PointOfView });
            }
            foreach (FlagDto flag in recap.Flags ?? []) {
                project.Recap.Flags.Add(new ContinuityFlag(flag.Chapter, flag.Text));
            }
        }
        if (dto.StyleGuide is StyleGuideDto guideDto) {
            StyleGuide guide = new() { ExternalPath = guideDto.ExternalPath ?? "", Unsorted = guideDto.Unsorted };
            Fill(guide.Header, guideDto.Header);
            foreach (StyleSectionDto sectionDto in guideDto.Sections ?? []) {
                StyleSection section = new() { Number = sectionDto.Number, Title = sectionDto.Title, Body = sectionDto.Body };
                foreach (StyleRuleDto rule in sectionDto.Rules ?? []) {
                    section.Rules.Add(new StyleRule(rule.Id, rule.Text));
                }
                guide.Sections.Add(section);
            }
            project.StyleGuide = guide;
        }
    }

    private static void WriteForge(NovelProject project, ProjectFileDto dto) {
        dto.RetiredIds = NullIfEmpty(project.RetiredForgeIds.ToList());
        dto.ForgeSettings = NullIfEmpty(project.ForgeSettings);
        dto.Bible = project.Bible.IsEmpty ? null : new BibleDto {
            Header = ToDto(project.Bible.Header),
            Premise = ToDto(project.Bible.Premise),
            Setting = ToDto(project.Bible.Setting),
            PlotStructure = ToDto(project.Bible.PlotStructure),
            Changelog = NullIfEmpty(project.Bible.Changelog.Select(static entry => new ChangelogDto { Date = entry.Date, Command = entry.Command, Change = entry.Change }).ToList())
        };
        dto.Arcs = NullIfEmpty(project.Arcs.Select(static arc => new ArcDto { ForgeId = arc.ForgeId, Name = arc.Name, Beats = arc.Beats.Select(static beat => ToDto(beat)).ToList() }).ToList());
        dto.RelationshipMatrix = NullIfEmpty(project.RelationshipMatrix
            .Select(static row => new RelationshipStateDto { Pair = row.Pair, Status = row.Status, Trend = row.Trend, LastShift = row.LastShift, AsOf = row.AsOf }).ToList());
        dto.WorldState = NullIfEmpty(project.WorldState.Select(static row => new WorldStateDto { Element = row.Element, State = row.State, AsOf = row.AsOf }).ToList());
        dto.Unsorted = NullIfEmpty(project.Unsorted.Select(static unsorted => new UnsortedDto { Source = unsorted.Source, Text = unsorted.Text }).ToList());
        StoryRecap recap = project.Recap;
        dto.Recap = recap.IsEmpty ? null : new RecapDto {
            Header = ToDto(recap.Header),
            StorySoFar = recap.StorySoFar,
            Unsorted = recap.Unsorted,
            Digests = NullIfEmpty(recap.Digests.Select(static digest => new DigestDto { Title = digest.Title, Events = digest.Events, Turns = digest.Turns, StillLoadBearing = digest.StillLoadBearing }).ToList()),
            Chapters = NullIfEmpty(recap.Chapters.Select(static chapter => new ChapterRecapDto {
                Chapter = chapter.ChapterId,
                Title = chapter.Title,
                FoldedInto = NullIfEmpty(chapter.FoldedInto),
                Fields = ToDto(chapter.Fields)
            }).ToList()),
            Timeline = NullIfEmpty(recap.Timeline
                .Select(static row => new TimelineRowDto { Chapter = row.Chapter, StoryDate = row.StoryDate, Elapsed = row.Elapsed, Locations = row.Locations, PointOfView = row.PointOfView }).ToList()),
            Flags = NullIfEmpty(recap.Flags.Select(static flag => new FlagDto { Chapter = flag.Chapter, Text = flag.Text }).ToList())
        };
        dto.StyleGuide = project.StyleGuide is not StyleGuide guide ? null : new StyleGuideDto {
            ExternalPath = NullIfEmpty(guide.ExternalPath),
            Unsorted = guide.Unsorted,
            Header = ToDto(guide.Header),
            Sections = NullIfEmpty(guide.Sections.Select(static section => new StyleSectionDto {
                Number = section.Number,
                Title = section.Title,
                Body = section.Body,
                Rules = NullIfEmpty(section.Rules.Select(static rule => new StyleRuleDto { Id = rule.Id, Text = rule.Text }).ToList())
            }).ToList())
        };
    }

    private static ChapterOutline? ToOutline(OutlineDto? dto) {
        if (dto is null) {
            return null;
        }
        ChapterOutline outline = new() { Status = dto.Status, EndsOn = dto.EndsOn, OpenQuestion = dto.OpenQuestion, DraftingNotes = dto.DraftingNotes, Unsorted = dto.Unsorted };
        Fill(outline.Header, dto.Header);
        foreach (OutlineSceneDto sceneDto in dto.Scenes ?? []) {
            OutlineScene scene = new() { Number = sceneDto.Number, Title = sceneDto.Title };
            Fill(scene.Fields, sceneDto.Fields);
            foreach (string beat in sceneDto.Beats ?? []) {
                scene.Beats.Add(new OutlineBeat(beat));
            }
            outline.Scenes.Add(scene);
        }
        return outline;
    }

    private static OutlineDto? ToDto(ChapterOutline? outline) {
        return outline is null ? null : new OutlineDto {
            Status = outline.Status,
            EndsOn = outline.EndsOn,
            OpenQuestion = outline.OpenQuestion,
            DraftingNotes = outline.DraftingNotes,
            Unsorted = outline.Unsorted,
            Header = ToDto(outline.Header),
            Scenes = NullIfEmpty(outline.Scenes.Select(static scene => new OutlineSceneDto {
                Number = scene.Number,
                Title = scene.Title,
                Fields = ToDto(scene.Fields),
                Beats = NullIfEmpty(scene.Beats.Select(static beat => beat.Text).ToList())
            }).ToList())
        };
    }

    private static ChapterAudit? ToAudit(AuditDto? dto) {
        if (dto is null) {
            return null;
        }
        ChapterAudit audit = new() {
            Verdict = dto.Verdict,
            OutlineAdherence = dto.OutlineAdherence,
            VoiceProfile = dto.VoiceProfile,
            StyleMetrics = dto.StyleMetrics,
            SuggestedRevisions = dto.SuggestedRevisions,
            Unsorted = dto.Unsorted
        };
        Fill(audit.Header, dto.Header);
        foreach (FindingDto finding in dto.Findings ?? []) {
            audit.Findings.Add(new AuditFinding {
                Number = finding.Number,
                Severity = finding.Severity,
                Category = finding.Category,
                Location = finding.Location,
                Issue = finding.Issue,
                Source = finding.Source,
                SuggestedFix = finding.SuggestedFix
            });
        }
        return audit;
    }

    private static AuditDto? ToDto(ChapterAudit? audit) {
        return audit is null ? null : new AuditDto {
            Verdict = audit.Verdict,
            OutlineAdherence = audit.OutlineAdherence,
            VoiceProfile = audit.VoiceProfile,
            StyleMetrics = audit.StyleMetrics,
            SuggestedRevisions = audit.SuggestedRevisions,
            Unsorted = audit.Unsorted,
            Header = ToDto(audit.Header),
            Findings = NullIfEmpty(audit.Findings.Select(static finding => new FindingDto {
                Number = finding.Number,
                Severity = finding.Severity,
                Category = finding.Category,
                Location = finding.Location,
                Issue = finding.Issue,
                Source = finding.Source,
                SuggestedFix = finding.SuggestedFix
            }).ToList())
        };
    }

    private static Beat ToBeat(BeatDto beat) {
        return new Beat {
            Name = beat.Name,
            Description = beat.Description,
            ExpectedPercent = Math.Clamp(beat.Percent, 0, 100),
            ChapterId = beat.Chapter,
            Notes = beat.Notes,
            TargetChapter = beat.TargetChapter ?? "",
            Status = beat.Status ?? ""
        };
    }

    private static BeatDto ToDto(Beat beat) {
        return new BeatDto {
            Name = beat.Name,
            Description = beat.Description,
            Percent = beat.ExpectedPercent,
            Chapter = beat.ChapterId,
            Notes = beat.Notes,
            TargetChapter = NullIfEmpty(beat.TargetChapter),
            Status = NullIfEmpty(beat.Status)
        };
    }

    private static void Fill(FieldList fields, List<AttributeDto>? source) {
        foreach (AttributeDto field in source ?? []) {
            fields.Add(new EntityAttribute(field.Key, field.Value));
        }
    }

    private static List<AttributeDto>? ToDto(FieldList fields) {
        return NullIfEmpty(fields.Select(static field => new AttributeDto { Key = field.Key, Value = field.Value }).ToList());
    }

    private static List<T>? NullIfEmpty<T>(List<T> list) {
        return list.Count == 0 ? null : list;
    }

    internal sealed class StateDto {
        public string Field { get; set; } = "";
        public string Value { get; set; } = "";
        public string AsOf { get; set; } = "";
    }

    internal sealed class BibleDto {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<AttributeDto>? Header { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<AttributeDto>? Premise { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<AttributeDto>? Setting { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<AttributeDto>? PlotStructure { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<ChangelogDto>? Changelog { get; set; }
    }

    internal sealed class ChangelogDto {
        public string Date { get; set; } = "";
        public string Command { get; set; } = "";
        public string Change { get; set; } = "";
    }

    internal sealed class ArcDto {
        public string? ForgeId { get; set; }
        public string Name { get; set; } = "";
        public List<BeatDto> Beats { get; set; } = [];
    }

    internal sealed class RelationshipStateDto {
        public string Pair { get; set; } = "";
        public string Status { get; set; } = "";
        public string Trend { get; set; } = "";
        public string LastShift { get; set; } = "";
        public string AsOf { get; set; } = "";
    }

    internal sealed class WorldStateDto {
        public string Element { get; set; } = "";
        public string State { get; set; } = "";
        public string AsOf { get; set; } = "";
    }

    internal sealed class UnsortedDto {
        public string Source { get; set; } = "";
        public string Text { get; set; } = "";
    }

    internal sealed class RecapDto {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<AttributeDto>? Header { get; set; }

        public string StorySoFar { get; set; } = "";

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<DigestDto>? Digests { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<ChapterRecapDto>? Chapters { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<TimelineRowDto>? Timeline { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<FlagDto>? Flags { get; set; }

        public string Unsorted { get; set; } = "";
    }

    internal sealed class DigestDto {
        public string Title { get; set; } = "";
        public string Events { get; set; } = "";
        public string Turns { get; set; } = "";
        public string StillLoadBearing { get; set; } = "";
    }

    internal sealed class ChapterRecapDto {
        public string Chapter { get; set; } = "";
        public string Title { get; set; } = "";

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? FoldedInto { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<AttributeDto>? Fields { get; set; }
    }

    internal sealed class TimelineRowDto {
        public string Chapter { get; set; } = "";
        public string StoryDate { get; set; } = "";
        public string Elapsed { get; set; } = "";
        public string Locations { get; set; } = "";
        public string PointOfView { get; set; } = "";
    }

    internal sealed class FlagDto {
        public string Chapter { get; set; } = "";
        public string Text { get; set; } = "";
    }

    internal sealed class StyleGuideDto {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? ExternalPath { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<AttributeDto>? Header { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<StyleSectionDto>? Sections { get; set; }

        public string Unsorted { get; set; } = "";
    }

    internal sealed class StyleSectionDto {
        public int Number { get; set; }
        public string Title { get; set; } = "";

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<StyleRuleDto>? Rules { get; set; }

        public string Body { get; set; } = "";
    }

    internal sealed class StyleRuleDto {
        public string Id { get; set; } = "";
        public string Text { get; set; } = "";
    }

    internal sealed class OutlineDto {
        public OutlineStatus Status { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<AttributeDto>? Header { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<OutlineSceneDto>? Scenes { get; set; }

        public string EndsOn { get; set; } = "";
        public string OpenQuestion { get; set; } = "";
        public string DraftingNotes { get; set; } = "";
        public string Unsorted { get; set; } = "";
    }

    internal sealed class OutlineSceneDto {
        public int Number { get; set; }
        public string Title { get; set; } = "";

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<AttributeDto>? Fields { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<string>? Beats { get; set; }
    }

    internal sealed class AuditDto {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<AttributeDto>? Header { get; set; }

        public string Verdict { get; set; } = "";

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<FindingDto>? Findings { get; set; }

        public string OutlineAdherence { get; set; } = "";
        public string VoiceProfile { get; set; } = "";
        public string StyleMetrics { get; set; } = "";
        public string SuggestedRevisions { get; set; } = "";
        public string Unsorted { get; set; } = "";
    }

    internal sealed class FindingDto {
        public int Number { get; set; }
        public AuditSeverity Severity { get; set; }
        public string Category { get; set; } = "";
        public string Location { get; set; } = "";
        public string Issue { get; set; } = "";
        public string Source { get; set; } = "";
        public string SuggestedFix { get; set; } = "";
    }
}