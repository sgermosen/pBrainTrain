using BrainTrain.App.Core;
using BrainTrain.App.Core.ViewModels;

namespace BrainTrain.App.Core.Tests;

/// <summary>
/// Código que estaba sin uso y ahora trabaja (D5): la vibración de éxito en los aciertos de la
/// práctica y los dobles nulos de audio para probar ViewModels sin dispositivo.
/// </summary>
public class CleanupTests
{
    [Fact]
    public async Task Practica_UnAciertoDaVibracionDeExito()
    {
        var server = new FakeApiServer();
        var haptics = new CountingHaptics();
        var vm = new PracticeViewModel(server.Client(), new InMemoryPreferences(), haptics);
        await vm.LoadAsync();

        vm.AnswerCommand.Execute(vm.Choices.First(c => c.Id == FakeApiServer.PracticeCorrectChoiceId));
        Assert.True(vm.WasCorrect);
        Assert.Equal(1, haptics.Successes);

        vm.NextQuestionCommand.Execute(null);
        vm.AnswerCommand.Execute(vm.Choices.First(c => c.Id != FakeApiServer.PracticeCorrectChoiceId));
        Assert.False(vm.WasCorrect);
        Assert.Equal(1, haptics.Successes); // el error no vibra como acierto
    }

    [Fact]
    public async Task Foco_CancelarDetieneElSonidoSinRegistrar()
    {
        var nav = new FakeNav();
        var deadApi = new ApiClient(new HttpClient { BaseAddress = new Uri("http://127.0.0.1:9") }, new InMemoryTokenStore());
        using var vm = new FocusTimerViewModel(deadApi, new NoopFocusAudioPlayer(), nav);

        await vm.StartCommand.ExecuteAsync(null);
        Assert.True(vm.IsRunning);
        await vm.CancelCommand.ExecuteAsync(null);

        Assert.False(vm.IsRunning);
        Assert.Null(vm.Result);
        Assert.Equal("<back>", Assert.Single(nav.Routes));
    }

    private sealed class CountingHaptics : IHaptics
    {
        public int Successes { get; private set; }
        public void Click() { }
        public void Success() => Successes++;
    }
}
