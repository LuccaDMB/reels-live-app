using System.Runtime.InteropServices;

namespace ReactionManager;

internal static class Program
{
    private const int AttachParentProcess = -1;

    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int dwProcessId);

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length > 0 && args[0].Equals("--generate", StringComparison.OrdinalIgnoreCase))
        {
            return RunGenerate(args.Skip(1).ToArray());
        }

        ApplicationConfiguration.Initialize();

        string? repo = null;
        var repoArgIdx = Array.FindIndex(args, a => a.Equals("--repo", StringComparison.OrdinalIgnoreCase));
        if (repoArgIdx >= 0 && repoArgIdx + 1 < args.Length)
        {
            repo = ConfigStore.FindRepoRoot(args[repoArgIdx + 1]);
        }
        repo ??= ConfigStore.FindRepoRoot(Environment.CurrentDirectory, AppContext.BaseDirectory);

        if (repo is null)
        {
            using var dlg = new FolderBrowserDialog
            {
                Description = "Selecione a pasta raiz do repositório Reels Live (a que contém extension-host e docs)",
                UseDescriptionForTitle = true
            };
            if (dlg.ShowDialog() == DialogResult.OK)
                repo = ConfigStore.FindRepoRoot(dlg.SelectedPath);
            if (repo is null)
            {
                MessageBox.Show(
                    "Não encontrei a pasta do projeto Reels Live (extension-host/reactions.json).\n\n" +
                    "Coloque o ReactionManager.exe dentro do repositório ou use --repo <pasta>.",
                    "ReactionManager", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        try
        {
            Application.Run(new MainForm(repo));
            return 0;
        }
        catch (Exception ex)
        {
            MessageBox.Show("Erro ao iniciar o gerenciador:\n\n" + ex.Message, "ReactionManager", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    private static int RunGenerate(string[] rest)
    {
        AttachConsole(AttachParentProcess);
        try
        {
            var repo = rest.Length > 0
                ? ConfigStore.FindRepoRoot(rest[0])
                : ConfigStore.FindRepoRoot(Environment.CurrentDirectory, AppContext.BaseDirectory);
            if (repo is null)
            {
                Console.Error.WriteLine("Repositório Reels Live não encontrado.");
                return 2;
            }
            var cfg = ConfigStore.Load(repo);
            ConfigStore.GenerateOutputs(repo, cfg, Console.WriteLine);
            Console.WriteLine($"OK: {cfg.Reactions.Count} reação(ões) geradas a partir de {repo}");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("ERRO: " + ex.Message);
            return 1;
        }
    }
}
