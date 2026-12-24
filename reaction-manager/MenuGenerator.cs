using System.Text;

namespace ReactionManager;

public static class MenuGenerator
{
    public const string StartMarker = "<!-- REACTIONS_MENU_START -->";
    public const string EndMarker = "<!-- REACTIONS_MENU_END -->";

    public sealed record MenuTarget(string RelPath, string CssClass);

    // Spectator versions that render their own reaction menu (regenerated from reactions.json).
    public static readonly MenuTarget[] Targets =
    {
        new("docs/index.html", "react-opt"),
        new("docs/host/index.html", "react-opt"),
        new("extension-viewer/viewer-widget.js", "react-item")
    };

    public static string EscapeHtml(string? value) => (value ?? "")
        .Replace("&", "&amp;")
        .Replace("<", "&lt;")
        .Replace(">", "&gt;")
        .Replace("\"", "&quot;")
        .Replace("'", "&#39;");

    public static string RenderButton(ReactionDef def, int index, string cssClass) =>
        $"<button type=\"button\" class=\"{cssClass}\" data-reaction=\"{EscapeHtml(def.Id)}\">{index + 1} - {EscapeHtml(def.Label)}</button>";

    /// <summary>
    /// Replaces everything between the REACTIONS_MENU markers, preserving the marker
    /// lines, indentation and line endings of the target file.
    /// </summary>
    public static string BuildUpdatedFile(string content, ReactionsConfig cfg, string cssClass, string fileLabel)
    {
        var startIdx = content.IndexOf(StartMarker, StringComparison.Ordinal);
        var endIdx = content.IndexOf(EndMarker, StringComparison.Ordinal);
        if (startIdx < 0 || endIdx < 0 || endIdx < startIdx)
            throw new InvalidOperationException(
                $"Marcadores {StartMarker} / {EndMarker} não encontrados em {fileLabel}. " +
                "Restaure os marcadores no arquivo para o app conseguir atualizar o menu.");

        var lineStart = startIdx == 0 ? 0 : content.LastIndexOf('\n', startIdx - 1) + 1;
        var indent = content.Substring(lineStart, startIdx - lineStart);
        if (indent.Trim().Length != 0) indent = ""; // marker not at line start: no indentation to reuse

        var newline = content.Contains("\r\n") ? "\r\n" : "\n";
        var sb = new StringBuilder();
        sb.Append(StartMarker).Append(newline);
        for (var i = 0; i < cfg.Reactions.Count; i++)
        {
            sb.Append(indent).Append(RenderButton(cfg.Reactions[i], i, cssClass)).Append(newline);
        }
        sb.Append(indent).Append(EndMarker);

        return content[..startIdx] + sb + content[(endIdx + EndMarker.Length)..];
    }
}
