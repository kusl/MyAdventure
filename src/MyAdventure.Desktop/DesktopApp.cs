using Microsoft.Extensions.DependencyInjection;
using MyAdventure.Shared;
using MyAdventure.Shared.Feedback;
using MyAdventure.Shared.Services;

namespace MyAdventure.Desktop;

public sealed class DesktopApp : App
{
    protected override void ConfigurePlatformServices(IServiceCollection services)
    {
        services.AddSingleton<ISoundPlayer, DesktopSoundPlayer>();
        services.AddSingleton<IKeepAwake, DesktopKeepAwake>();
    }
}
