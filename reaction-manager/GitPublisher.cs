using System.Diagnostics;
using System.Text;

namespace ReactionManager;

public sealed record GitResult(bool Ok, string Message);

/// <summary>
/// Commits only the managed paths and publishes to origin, fetching and rebasing
/// over any auto-commits (e.g. docs/melhores.json) that landed in the meantime.
/// </summary>
public static class GitPublisher
{
    private sealed record CmdResult(int Code, string Out, string Err)
    {
        public bool Ok => Code == 0;
    }

    private static CmdResult Git(string cwd, IReadOnlyList<string> args, int timeoutMs = 180000)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "git",
            WorkingDirectory = cwd,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        try
        {
            using var p = new Process { StartInfo = psi };
            p.Start();
            var outTask = p.StandardOutput.ReadToEndAsync();
            var errTask = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(timeoutMs))
            {
                try { p.Kill(entireProcessTree: true); } catch { }
                return new CmdResult(-1, "", "tempo esgotado ao executar git " + string.Join(" ", args));
            }
            Task.WaitAll(outTask, errTask);
            return new CmdResult(p.ExitCode, outTask.Result ?? "", errTask.Result ?? "");
        }
        catch (Exception ex)
        {
            return new CmdResult(-1, "", ex.Message);
        }
    }

    private static string FirstError(CmdResult r)
    {
        var text = !string.IsNullOrWhiteSpace(r.Err) ? r.Err : r.Out;
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        if (lines.Count == 0) return "código de saída " + r.Code;
        return string.Join(" | ", lines.Take(4));
    }

    private static string? StashTop(string repoRoot)
    {
        var r = Git(repoRoot, new[] { "rev-parse", "--verify", "--quiet", "refs/stash" });
        var sha = r.Out.Trim();
        return r.Ok && sha.Length > 0 ? sha : null;
    }

    // Rebase/merge refuse to run while the index has staged changes. Stash only
    // tracked changes (untracked files stay put) and restore them with --index,
    // so unrelated work keeps its staged/unstaged state exactly as it was.
    private static bool StashTrackedChanges(string repoRoot)
    {
        var before = StashTop(repoRoot);
        var push = Git(repoRoot, new[] { "stash", "push", "--quiet", "-m", "reaction-manager autostash" });
        if (!push.Ok) return false;
        var after = StashTop(repoRoot);
        return after is not null && after != before;
    }

    private static bool RestoreStashedChanges(string repoRoot, Action<string> log)
    {
        var pop = Git(repoRoot, new[] { "stash", "pop", "--index", "--quiet" });
        if (pop.Ok) return true;
        log("Aviso: as alterações não relacionadas foram guardadas no stash, mas não puderam ser reaplicadas: " + FirstError(pop));
        return false;
    }

    public static GitResult Publish(string repoRoot, IReadOnlyList<string> relPaths, string commitMessage, Action<string> log)
    {
        var inside = Git(repoRoot, new[] { "rev-parse", "--is-inside-work-tree" });
        if (!inside.Ok || inside.Out.Trim() != "true")
            return new GitResult(false, "A pasta do projeto não é um repositório Git: " + FirstError(inside));

        var br = Git(repoRoot, new[] { "rev-parse", "--abbrev-ref", "HEAD" });
        var branch = br.Out.Trim();
        if (!br.Ok || string.IsNullOrEmpty(branch) || branch == "HEAD")
            return new GitResult(false, "Não foi possível determinar a branch Git atual (HEAD destacado?).");

        var paths = relPaths.Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var remoteRef = "origin/" + branch;

        // 1) Stage + commit ONLY the managed paths (leaves unrelated changes alone).
        var committed = false;
        if (paths.Count > 0)
        {
            var statusArgs = new List<string> { "status", "--porcelain", "--" };
            statusArgs.AddRange(paths);
            var st = Git(repoRoot, statusArgs);
            if (!st.Ok) return new GitResult(false, "git status falhou: " + FirstError(st));

            if (!string.IsNullOrWhiteSpace(st.Out))
            {
                var addArgs = new List<string> { "add", "-A", "--" };
                addArgs.AddRange(paths);
                var add = Git(repoRoot, addArgs);
                if (!add.Ok) return new GitResult(false, "git add falhou: " + FirstError(add));
                log("Arquivos adicionados ao Git (" + paths.Count + " caminho(s)).");

                var commitArgs = new List<string> { "commit", "-m", commitMessage, "--" };
                commitArgs.AddRange(paths);
                var commit = Git(repoRoot, commitArgs);
                if (!commit.Ok) return new GitResult(false, "git commit falhou: " + FirstError(commit));
                committed = true;
                var firstLine = (commit.Out + "\n" + commit.Err).Split('\n', StringSplitOptions.RemoveEmptyEntries)
                    .Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "";
                log("Commit criado: " + firstLine);
            }
            else
            {
                log("Nenhuma alteração local nos arquivos gerenciados.");
            }
        }

        // Nothing committed and nothing ahead of the last known remote ref: skip the network.
        if (!committed)
        {
            var localRef = Git(repoRoot, new[] { "rev-parse", "--verify", "--quiet", "refs/remotes/" + remoteRef });
            if (localRef.Ok)
            {
                var aheadLocal = Git(repoRoot, new[] { "rev-list", "--count", remoteRef + "..HEAD" });
                if (aheadLocal.Ok && int.TryParse(aheadLocal.Out.Trim(), out var n) && n == 0)
                {
                    log("Nada mudou desde o último salvamento — nada para publicar.");
                    return new GitResult(true, "Nada mudou.");
                }
            }
        }

        // 2) Fetch, rebase/ff over remote auto-commits and push; retry if push races.
        var lastError = "";
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            log(attempt == 1
                ? "Buscando alterações do remoto (git fetch origin)..."
                : $"Tentativa {attempt}/3: sincronizando com {remoteRef}...");
            var fetch = Git(repoRoot, new[] { "fetch", "origin" });
            if (!fetch.Ok) return new GitResult(false, "git fetch falhou: " + FirstError(fetch));

            var hasRemote = Git(repoRoot, new[] { "rev-parse", "--verify", "--quiet", "refs/remotes/" + remoteRef }).Ok;
            if (hasRemote)
            {
                var b = Git(repoRoot, new[] { "rev-list", "--count", "HEAD.." + remoteRef });
                var a = Git(repoRoot, new[] { "rev-list", "--count", remoteRef + "..HEAD" });
                if (!b.Ok || !a.Ok) return new GitResult(false, "Não foi possível comparar com " + remoteRef + ".");
                int.TryParse(b.Out.Trim(), out var behind);
                int.TryParse(a.Out.Trim(), out var ahead);

                if (behind > 0)
                {
                    if (ahead > 0)
                    {
                        log($"Remoto tem {behind} commit(s) novo(s); aplicando rebase dos {ahead} commit(s) locais...");
                        var stashed = StashTrackedChanges(repoRoot);
                        var rebase = Git(repoRoot, new[] { "rebase", remoteRef });
                        if (!rebase.Ok)
                        {
                            Git(repoRoot, new[] { "rebase", "--abort" });
                            if (stashed) RestoreStashedChanges(repoRoot, log);
                            return new GitResult(false,
                                "Rebase com " + remoteRef + " falhou (conflito?). Resolva manualmente e tente de novo. Detalhe: " + FirstError(rebase));
                        }
                        if (stashed && !RestoreStashedChanges(repoRoot, log))
                        {
                            return new GitResult(false,
                                "Rebase concluído, mas as alterações não relacionadas ficaram guardadas no stash (git stash list). " +
                                "Reaplique-as antes de publicar de novo.");
                        }
                        log("Rebase concluído sem conflitos.");
                    }
                    else
                    {
                        log($"Repositório local atrasado em {behind} commit(s); atualizando (fast-forward)...");
                        var stashed = StashTrackedChanges(repoRoot);
                        var ff = Git(repoRoot, new[] { "merge", "--ff-only", remoteRef });
                        if (!ff.Ok) log("Aviso: não foi possível avançar a branch local automaticamente: " + FirstError(ff));
                        if (stashed && !RestoreStashedChanges(repoRoot, log))
                        {
                            return new GitResult(false,
                                "Atualização concluída, mas as alterações não relacionadas ficaram guardadas no stash (git stash list). " +
                                "Reaplique-as antes de publicar de novo.");
                        }
                    }
                }

                var aheadRes = Git(repoRoot, new[] { "rev-list", "--count", remoteRef + "..HEAD" });
                if (aheadRes.Ok && int.TryParse(aheadRes.Out.Trim(), out var aheadNow) && aheadNow == 0)
                {
                    log("Tudo sincronizado com " + remoteRef + ".");
                    return new GitResult(true, "Tudo sincronizado.");
                }
            }
            else
            {
                log("Branch ainda não existe no remoto; o push vai criá-la.");
            }

            log("Enviando commits para " + remoteRef + " (git push)...");
            var push = Git(repoRoot, new[] { "push", "-u", "origin", "HEAD:refs/heads/" + branch });
            if (push.Ok)
            {
                var summary = (push.Err ?? "").Trim();
                if (summary.Length > 0) log("git: " + summary.Split('\n').Last().Trim());
                log("Push concluído com sucesso.");
                return new GitResult(true, "Publicado em " + remoteRef + ".");
            }
            lastError = FirstError(push);
            log($"Push rejeitado/falhou (tentativa {attempt}/3): {lastError}");
            if (attempt < 3) Thread.Sleep(1200 * attempt);
        }
        return new GitResult(false, "git push falhou após 3 tentativas: " + lastError);
    }
}
