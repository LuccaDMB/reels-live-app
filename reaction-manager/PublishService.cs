using System.Text;

namespace ReactionManager;

public sealed class FileSaveResult
{
    public List<string> RelPathsToPublish { get; } = new();
    public HashSet<string> NewReferencedAssets { get; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Writes reactions.json, reactions-data.js, the spectator menus and copies/removes
/// reaction assets. Pure filesystem work (safe to call from a background task).
/// </summary>
public static class PublishService
{
    public static readonly string[] ManagedTextPaths =
    {
        ConfigStore.ReactionsRelPath,
        ConfigStore.ReactionsDataRelPath,
        "docs/index.html",
        "docs/host/index.html",
        "extension-viewer/viewer-widget.js"
    };

    public static string ToRepoRelPath(string repoRoot, string fullPath) =>
        Path.GetRelativePath(repoRoot, fullPath).Replace('\\', '/');

    public static HashSet<string> CollectReferencedAssetPaths(string repoRoot, ReactionsConfig cfg)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string? extensionRel)
        {
            if (string.IsNullOrWhiteSpace(extensionRel)) return;
            try { set.Add(ConfigStore.ResolveExtensionPath(repoRoot, extensionRel)); }
            catch { /* ignore malformed path */ }
        }
        if (cfg.Overlay is not null) Add(cfg.Overlay.Image?.Path);
        if (cfg.ProMax is not null)
        {
            Add(cfg.ProMax.Alarm?.Path);
            Add(cfg.ProMax.Alert?.Path);
            Add(cfg.ProMax.Art?.Path);
        }
        if (cfg.Gustavo is not null)
        {
            Add(cfg.Gustavo.Vid1?.Path);
            Add(cfg.Gustavo.Vid2?.Path);
            Add(cfg.Gustavo.Art?.Path);
        }
        foreach (var r in cfg.Reactions)
        {
            foreach (var m in r.Media ?? new List<MediaItem>()) Add(m?.Path);
            Add(r.Audio?.Path);
        }
        return set;
    }

    public static void ValidatePendingCopies(IEnumerable<PendingCopy> copies)
    {
        foreach (var copy in copies)
        {
            if (!File.Exists(copy.SourceFullPath))
                throw new FileNotFoundException("Arquivo de origem não encontrado: " + copy.SourceFullPath, copy.SourceFullPath);
            var len = new FileInfo(copy.SourceFullPath).Length;
            if (len > ReactionTypes.MaxFileBytes)
                throw new InvalidOperationException(
                    $"Arquivo muito grande ({len / (1024.0 * 1024.0):0.0} MB): {Path.GetFileName(copy.SourceFullPath)}. " +
                    $"O limite é {ReactionTypes.MaxFileBytes / (1024 * 1024)} MB por arquivo.");
        }
    }

    public static FileSaveResult SaveFiles(
        string repoRoot,
        ReactionsConfig cfg,
        IReadOnlyList<PendingCopy> copies,
        ISet<string> knownAssets,
        Action<string> log)
    {
        ConfigStore.Normalize(cfg);

        // 1) Precompute every generated text BEFORE touching the disk, so missing
        //    markers/files abort the save without leaving a half-written config.
        var jsonText = ConfigStore.SerializeConfigJson(cfg);
        var dataText = ConfigStore.BuildDataJs(cfg);
        var menuTexts = new List<(string FullPath, string RelPath, string Text)>();
        foreach (var target in MenuGenerator.Targets)
        {
            var full = Path.Combine(repoRoot, target.RelPath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(full))
                throw new FileNotFoundException($"Arquivo de menu não encontrado: {target.RelPath}", full);
            var current = File.ReadAllText(full, Encoding.UTF8);
            var updated = MenuGenerator.BuildUpdatedFile(current, cfg, target.CssClass, target.RelPath);
            menuTexts.Add((full, target.RelPath, updated));
        }

        // 2) Validate pending sources (existence + size limit).
        ValidatePendingCopies(copies);

        // 3) Copy pending assets into extension-host/assets/reactions/.
        foreach (var copy in copies)
        {
            // Choosing the file that already lives in the repo as the new asset
            // is a no-op copy (File.Copy would fail on identical source/destination).
            if (string.Equals(Path.GetFullPath(copy.SourceFullPath), Path.GetFullPath(copy.DestinationFullPath), StringComparison.OrdinalIgnoreCase))
            {
                log("Asset já está no repositório: " + ToRepoRelPath(repoRoot, copy.DestinationFullPath));
                continue;
            }
            var dir = Path.GetDirectoryName(copy.DestinationFullPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.Copy(copy.SourceFullPath, copy.DestinationFullPath, overwrite: true);
            log("Asset copiado: " + ToRepoRelPath(repoRoot, copy.DestinationFullPath));
        }

        // 4) Write reactions.json, reactions-data.js and the spectator menus.
        ConfigStore.WriteText(Path.Combine(repoRoot, "extension-host", "reactions.json"), jsonText);
        log("Gerado extension-host/reactions.json (" + cfg.Reactions.Count + " reação(ões)" + (cfg.Overlay is not null ? " + overlay" : "") + ")");
        ConfigStore.WriteText(Path.Combine(repoRoot, "extension-host", "reactions-data.js"), dataText);
        log("Gerado extension-host/reactions-data.js");
        foreach (var (fullPath, relPath, text) in menuTexts)
        {
            ConfigStore.WriteText(fullPath, text);
            log("Menu atualizado: " + relPath + " (" + cfg.Reactions.Count + " reação(ões))");
        }

        // 5) Remove old managed assets that are no longer referenced anywhere.
        var result = new FileSaveResult();
        var newAssets = CollectReferencedAssetPaths(repoRoot, cfg);
        result.NewReferencedAssets.UnionWith(newAssets);

        var assetsDir = Path.GetFullPath(Path.Combine(ConfigStore.HostDir(repoRoot), "assets", "reactions"))
                        + Path.DirectorySeparatorChar;
        foreach (var oldAsset in knownAssets)
        {
            if (newAssets.Contains(oldAsset)) continue;
            if (!oldAsset.StartsWith(assetsDir, StringComparison.OrdinalIgnoreCase)) continue;
            if (!File.Exists(oldAsset)) continue;
            File.Delete(oldAsset);
            var rel = ToRepoRelPath(repoRoot, oldAsset);
            result.RelPathsToPublish.Add(rel);
            log("Asset antigo removido: " + rel);
        }

        // 6) Paths that the Git commit should include (only what this app manages).
        foreach (var rel in ManagedTextPaths) result.RelPathsToPublish.Add(rel);
        foreach (var copy in copies) result.RelPathsToPublish.Add(ToRepoRelPath(repoRoot, copy.DestinationFullPath));
        return result;
    }
}
