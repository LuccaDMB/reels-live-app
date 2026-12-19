using ReelsLiveApp.Services;

namespace ReelsLiveApp;

public sealed class LiveBackgroundTicker(LiveStateService stateService) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            stateService.Tick();
        }
    }
}
