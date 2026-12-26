using System.Windows;
using System.Windows.Media;
using System.Windows.Media.TextFormatting;

using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;

using WritingIDE.Core.Model;

namespace WritingIDE.Editor;

/// <summary>Where the Novel Forge scene markers of a document are, found again only after the text changes.</summary>
public sealed class SceneMarkerMap {
    private readonly TextDocument _document;
    private IReadOnlyList<(int Offset, int Length, string Scene, bool IsClosing)>? _markers;

    public SceneMarkerMap(TextDocument document) {
        _document = document;
        document.Changed += (_, _) => _markers = null;
    }

    public IReadOnlyList<(int Offset, int Length, string Scene, bool IsClosing)> Markers => _markers ??= SceneMarker.Find(_document.Text);
}

/// <summary>
/// Hides the scene markers (<c>&lt;!-- scene:ch-07.s2 --&gt;</c>) in the editor: the opening one shows as a small quiet
/// "scene 2" label and the closing one as nothing. The markers stay in the text exactly as they are.
/// </summary>
public sealed class SceneMarkerGenerator(SceneMarkerMap map) : VisualLineElementGenerator {
    public bool IsEnabled { get; set; } = true;

    public override int GetFirstInterestedOffset(int startOffset) {
        if (!IsEnabled) {
            return -1;
        }
        int lineEnd = CurrentContext.VisualLine.LastDocumentLine.EndOffset;
        foreach ((int offset, int length, _, _) in map.Markers) {
            if ((offset >= startOffset) && ((offset + length) <= lineEnd)) {
                return offset;
            }
        }
        return -1;
    }

    public override VisualLineElement? ConstructElement(int offset) {
        foreach ((int markerOffset, int length, string scene, bool closing) in map.Markers) {
            if (markerOffset != offset) {
                continue;
            }
            int dot = scene.LastIndexOf(".s", StringComparison.OrdinalIgnoreCase);
            string label = closing ? " " : dot >= 0 ? $"scene {scene[(dot + 2)..]}" : "scene";
            Brush brush = Application.Current.TryFindResource("EditorLineNumberBrush") as Brush ?? Brushes.Gray;
            return new MarkerElement(label, length, brush);
        }
        return null;
    }

    /// <summary>The label that stands in for a marker: small and quiet, and one unit to the caret.</summary>
    private sealed class MarkerElement(string text, int documentLength, Brush brush) : FormattedTextElement(text, documentLength) {
        public override TextRun CreateTextRun(int startVisualColumn, ITextRunConstructionContext context) {
            TextRunProperties.SetForegroundBrush(brush);
            TextRunProperties.SetFontRenderingEmSize(context.GlobalTextRunProperties.FontRenderingEmSize * 0.7);
            return base.CreateTextRun(startVisualColumn, context);
        }
    }
}

/// <summary>While the scene markers are hidden they cannot be typed into or deleted, so one is never lost unseen.</summary>
public sealed class SceneMarkerGuard(SceneMarkerMap map) : IReadOnlySectionProvider {
    public bool IsEnabled { get; set; } = true;

    public bool CanInsert(int offset) {
        return !IsEnabled || !map.Markers.Any(marker => (offset > marker.Offset) && (offset < (marker.Offset + marker.Length)));
    }

    public IEnumerable<ISegment> GetDeletableSegments(ISegment segment) {
        if (!IsEnabled) {
            yield return segment;
            yield break;
        }
        int start = segment.Offset;
        foreach ((int offset, int length, _, _) in map.Markers) {
            if (((offset + length) <= start) || (offset >= segment.EndOffset)) {
                continue;
            }
            if (offset > start) {
                yield return new TextSegment { StartOffset = start, EndOffset = offset };
            }
            start = Math.Max(start, offset + length);
        }
        if (start < segment.EndOffset) {
            yield return new TextSegment { StartOffset = start, EndOffset = segment.EndOffset };
        }
    }
}