using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BrainTrain.App.Core.ViewModels;

public sealed record ReviewItem(
    string Question, string CorrectAnswer, string? YourAnswer, bool WasCorrect,
    string Explanation, string? FunFact)
{
    public string Icon => WasCorrect ? "✅" : "💡";
}

/// <summary>
/// Cierre de partida: celebración proporcional al logro (refuerzo positivo,
/// no dopamina vacía) y repaso didáctico con la lógica de cada respuesta —
/// el momento de aprendizaje más importante de la app.
/// </summary>
public partial class ResultsViewModel(
    GameFlow flow, INavigationService nav, IShareService? share = null, ISfxPlayer? sfx = null,
    IAdService? ads = null, ShareLinks? links = null) : ObservableObject
{
    private bool _transitionAdHandled;

    [ObservableProperty] private string _headline = "";
    [ObservableProperty] private string _scoreLabel = "";
    [ObservableProperty] private string _xpLabel = "";
    [ObservableProperty] private string _coinsLabel = "";
    [ObservableProperty] private string _streakLabel = "";
    [ObservableProperty] private bool _isPerfect;
    [ObservableProperty] private bool _leveledUp;
    [ObservableProperty] private int _newLevel;

    public ObservableCollection<UnlockedAchievementDto> Unlocked { get; } = [];
    public ObservableCollection<ReviewItem> Review { get; } = [];

    public void Load()
    {
        var r = flow.LastResult;
        var game = flow.CurrentGame;
        if (r is null || game is null) return;

        IsPerfect = r.IsPerfect;
        LeveledUp = r.LevelUp;
        NewLevel = r.Level;
        var ratio = r.Total == 0 ? 0 : (double)r.Correct / r.Total;
        // Celebración sonora proporcional al logro.
        _ = sfx?.PlayAsync(r.IsPerfect ? Sfx.Perfect : ratio >= 0.4 ? Sfx.Success : Sfx.Soft);
        Headline = r.IsPerfect ? "¡PERFECTO! 🌟"
            : ratio >= 0.7 ? "¡Muy bien! 🎉"
            : ratio >= 0.4  ? "¡Buen intento! 💪"
            : "¡Cada error enseña! 🌱";
        ScoreLabel = $"{r.Correct}/{r.Total}";
        XpLabel = $"+{r.XpEarned} XP";
        CoinsLabel = $"+{r.CoinsEarned}";
        StreakLabel = r.Streak.Current > 1 ? $"🔥 Racha: {r.Streak.Current} días" : "";

        Unlocked.Clear();
        foreach (var a in r.UnlockedAchievements) Unlocked.Add(a);

        // Repaso didáctico: para cada pregunta, la respuesta correcta y su porqué.
        Review.Clear();
        var questionsById = game.Questions.ToDictionary(q => q.Id);
        foreach (var res in r.Results)
        {
            if (!questionsById.TryGetValue(res.QuestionId, out var q)) continue;
            var correctText = q.Choices.FirstOrDefault(c => c.Id == res.CorrectChoiceId)?.Text ?? "";
            Review.Add(new ReviewItem(q.Text, correctText, null, res.WasCorrect, res.Explanation, res.FunFact));
        }
    }

    [RelayCommand]
    private async Task PlayAgainAsync()
    {
        await ShowTransitionAdAsync();
        await nav.GoToAsync("//home");
    }

    [RelayCommand]
    private async Task GoHomeAsync()
    {
        await ShowTransitionAdAsync();
        await nav.GoToAsync("//home");
    }

    /// <summary>
    /// Al salir de Resultados (pausa natural, nunca durante el juego) cuenta la partida para el
    /// intersticial cada N partidas. Una sola vez por partida; nunca para Premium (ShowAds=false)
    /// ni después del test inicial de nivel.
    /// </summary>
    private async Task ShowTransitionAdAsync()
    {
        if (_transitionAdHandled || ads is null || flow.LastResult is not { } result)
            return;
        _transitionAdHandled = true;
        if (flow.Mode == GameModes.Calibration)
            return;
        await ads.ShowInterstitialIfDueAsync(result.Profile.ShowAds);
    }

    /// <summary>
    /// Comparte el resultado estilo Wordle (cuadrícula de emojis sin spoilers) con el enlace a la tienda
    /// si la app se compiló con StoreUrl.
    /// </summary>
    [RelayCommand]
    private Task ShareAsync()
    {
        if (share is null || flow.LastResult is null) return Task.CompletedTask;
        var r = flow.LastResult;
        var grid = string.Join("", r.Results.Select(x => x.WasCorrect ? "🟩" : "🟥"));
        var text = L.Results_ShareText(r.Correct, r.Total, flow.Mode == GameModes.Daily, grid, links?.StoreUrl);
        return share.ShareTextAsync(L.Results_ShareTitle, text);
    }
}
