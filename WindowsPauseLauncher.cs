using System.Diagnostics;
using Microsoft.Extensions.Options;
using ReelsLiveApp.Models;

namespace ReelsLiveApp.Services;

public sealed class WindowsPauseLauncher
{
    private readonly LiveAppOptions _options;
    private readonly string _scriptPath;
    private readonly ILogger<WindowsPauseLauncher> _logger;

    public WindowsPauseLauncher(
        IOptions<LiveAppOptions> options,
        IWebHostEnvironment env,
        ILogger<WindowsPauseLauncher> logger)
    {
        _options = options.Value;
        _logger = logger;
        _scriptPath = Path.Combine(env.ContentRootPath, "scripts", "launch_pause_windows.ps1");
    }

    public bool TryLaunchPauseWindows(string? videoUrl = null, string? text = null)
    {
        if (!OperatingSystem.IsWindows())
        {
            _logger.LogInformation("Windows native pause launch skipped on non-Windows OS.");
            return false;
        }

        if (!File.Exists(_scriptPath))
        {
            _logger.LogWarning("Pause launcher script not found at {Path}", _scriptPath);
            return false;
        }

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-ExecutionPolicy");
            psi.ArgumentList.Add("Bypass");
            psi.ArgumentList.Add("-File");
            psi.ArgumentList.Add(_scriptPath);
            psi.ArgumentList.Add("-VideoUrl");
            psi.ArgumentList.Add(string.IsNullOrWhiteSpace(videoUrl) ? _options.PauseVideoUrl : videoUrl);
            psi.ArgumentList.Add("-Text");
            psi.ArgumentList.Add(string.IsNullOrWhiteSpace(text) ? _options.PauseText : text);

            Process.Start(psi);
            _logger.LogInformation("Launched native Windows YouTube + Paint pause windows.");
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to launch native Windows pause windows.");
            return false;
        }
    }
}
