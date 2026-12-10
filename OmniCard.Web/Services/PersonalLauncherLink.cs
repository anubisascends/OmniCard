namespace OmniCard.Web.Services;

/// <summary>
/// OmniCard Personal run by its tray launcher (<c>OmniCard.Personal.exe</c>, which passes
/// <c>--Personal:Launcher=true</c>): the launcher has no console to send Ctrl+C to, so it asks the app to stop
/// by writing <c>stop</c> to, or closing, our standard input. A launcher that crashes closes it too (and its
/// job object ends this process anyway). Reads on its own background thread so it never holds up shutdown.
/// </summary>
public sealed class PersonalLauncherLink(IHostApplicationLifetime lifetime, ILogger<PersonalLauncherLink> logger)
    : IHostedService
{
    public const string ConfigKey = "Personal:Launcher";

    public Task StartAsync(CancellationToken cancellationToken)
    {
        new Thread(Watch) { IsBackground = true, Name = "Launcher link" }.Start();
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private void Watch()
    {
        try
        {
            string? line;
            while ((line = Console.In.ReadLine()) is not null)
                if (string.Equals(line.Trim(), "stop", StringComparison.OrdinalIgnoreCase))
                    break;
            logger.LogInformation("The launcher asked OmniCard to stop.");
        }
        catch (IOException ex)
        {
            logger.LogInformation(ex, "Lost the launcher's input; stopping.");
        }
        lifetime.StopApplication();
    }
}
