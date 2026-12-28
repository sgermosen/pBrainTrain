using BrainTrain.App.Core.Host;
using BrainTrain.App.Host;
using Microsoft.Extensions.Logging;
#if GAME_MONEY
using BrainTrain.App.Services;
#endif

namespace BrainTrain.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureMauiHandlers(handlers => handlers.AddHandler<GameWebView, GameWebViewHandler>());

#if DEBUG
        builder.Logging.AddDebug();
#endif

        // It starts to read the progress as soon as it exists, while the web view gets ready.
        builder.Services.AddSingleton(_ => new ProgressKeeper(
            new ProgressFiles(Path.Combine(FileSystem.AppDataDirectory, ProgressFiles.Folder)),
            e => System.Diagnostics.Debug.WriteLine($"[Game] Could not save the progress: {e.Message}")));
        builder.Services.AddTransient(sp => new GamePage(sp.GetRequiredService<ProgressKeeper>(), sp.GetService<GameBooth>()));
#if GAME_MONEY
        builder.UseGameMoney();
#endif

        return builder.Build();
    }
}
