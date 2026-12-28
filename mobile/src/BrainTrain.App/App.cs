using BrainTrain.App.Core.Host;
using BrainTrain.App.Host;

namespace BrainTrain.App;

/// <summary>One window, and the game in it.</summary>
public sealed class App(ProgressKeeper progress, IServiceProvider services) : Application
{
    protected override Window CreateWindow(IActivationState? activationState)
    {
        var game = services.GetRequiredService<GamePage>();
        var window = new Window(game);
        window.Activated += (_, _) => game.Pause(false);
        window.Deactivated += (_, _) => game.Pause(true);
        // From here on the system may end the process without a word. The page sent its last save when it was paused.
        window.Stopped += (_, _) => progress.Flush(TimeSpan.FromSeconds(1));
        window.Destroying += (_, _) => game.Close();
        return window;
    }
}
