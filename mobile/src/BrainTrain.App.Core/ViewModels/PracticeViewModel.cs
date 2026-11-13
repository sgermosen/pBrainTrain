using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BrainTrain.App.Core.ViewModels;

public sealed partial class PracticeChoice(ChoiceDto dto) : ObservableObject
{
    public int Id => dto.Id;
    public string Text => dto.Text;
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private bool _showCorrect;
    [ObservableProperty] private bool _showWrong;
}

/// <summary>
/// Repaso sin conexión (A3/D3): las preguntas de las partidas que el jugador ya completó, CON su respuesta
/// (ya se le reveló al terminarlas), así que hay feedback instantáneo y funciona sin internet. No otorga XP.
/// El pack queda guardado en las preferencias y sus imágenes en disco (<see cref="PracticeImageCache"/>):
/// sin conexión se usan las guardadas y se omiten las preguntas cuya imagen no se llegó a guardar.
/// </summary>
public partial class PracticeViewModel(
    ApiClient api, IAppPreferences prefs, IHaptics? haptics = null, PracticeImageCache? images = null) : ObservableObject
{
    /// <summary>Preferencia con el último repaso descargado (con sus respuestas).</summary>
    public const string PackKey = "practice.review";

    /// <summary>
    /// Pack de antes del repaso: traía preguntas cualesquiera del banco con su respuesta (el hueco que cerró
    /// A3). Se descarta al abrir la pantalla.
    /// </summary>
    public const string LegacyPackKey = "practice.pack";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Tope para guardar las imágenes del pack antes de mostrar la primera pregunta.</summary>
    private static readonly TimeSpan ImageSyncTimeout = TimeSpan.FromSeconds(20);

    private List<PracticeQuestionDto> _pool = [];
    private PracticeQuestionDto? _current;
    private readonly Random _rng = Random.Shared;

    /// <summary>Preguntas que se pueden mostrar ahora (sin conexión, sin las que no tienen su imagen guardada).</summary>
    internal IReadOnlyList<PracticeQuestionDto> Pool => _pool;

    public ObservableCollection<PracticeChoice> Choices { get; } = [];

    [ObservableProperty] private string _questionText = "";
    [ObservableProperty] private string? _imageUrl;
    [ObservableProperty] private bool _answered;
    [ObservableProperty] private bool _wasCorrect;
    [ObservableProperty] private string _explanation = "";
    [ObservableProperty] private string? _funFact;
    [ObservableProperty] private int _correctCount;
    [ObservableProperty] private int _totalCount;
    [ObservableProperty] private bool _isOffline;
    [ObservableProperty] private string? _error;

    /// <summary>Todavía no hay repaso: el jugador no completó ninguna partida (o ya no queda ninguna pregunta activa).</summary>
    [ObservableProperty] private bool _isEmpty;

    /// <summary>Hay una pregunta a la vista.</summary>
    [ObservableProperty] private bool _hasQuestion;

    /// <summary>Preguntas que el jugador puede repasar (todas las vistas, no solo las de este pack).</summary>
    [ObservableProperty] private int _availableCount;

    public string? AvailableText => AvailableCount > 0 ? L.Practice_Available(AvailableCount) : null;

    partial void OnAvailableCountChanged(int value) => OnPropertyChanged(nameof(AvailableText));

    /// <summary>Descarga el repaso si hay conexión; si no (o si se pidió uno hace menos de 2 minutos), usa el guardado.</summary>
    public async Task LoadAsync()
    {
        Error = null;
        IsEmpty = false;
        if (prefs.Get(LegacyPackKey) is not null)
            prefs.Set(LegacyPackKey, null);
        PracticePackDto? pack;
        try
        {
            pack = await api.GetPracticePackAsync();
            IsOffline = false;
            if (pack.Questions.Count == 0)
            {
                // Nada para repasar: lo guardado (si había) ya no corresponde.
                Forget();
            }
            else
            {
                prefs.Set(PackKey, JsonSerializer.Serialize(pack, Json));
                await SyncImagesAsync(pack);
            }
        }
        catch (ApiException e) when (e.Code == "practice_rate_limited")
        {
            // Pidió otro repaso hace menos de 2 minutos: sigue con el guardado (no está sin conexión).
            pack = LoadCached();
            IsOffline = false;
            if (pack is null)
            {
                Error = ApiErrors.Message(e);
                ShowNothing();
                return;
            }
        }
        catch (Exception e) when (e is HttpRequestException or ApiException or TaskCanceledException)
        {
            pack = LoadCached();
            if (pack is null)
            {
                Error = L.Practice_NeedConnection;
                ShowNothing();
                return;
            }
            IsOffline = true;
        }

        AvailableCount = pack.AvailableCount;
        _pool = Playable(pack.Questions, IsOffline);
        CorrectCount = 0;
        TotalCount = 0;
        if (pack.Questions.Count == 0)
        {
            IsEmpty = true;
            ShowNothing();
            return;
        }
        if (_pool.Count == 0)
        {
            // Sin conexión y sin ninguna imagen guardada de las preguntas que la necesitan.
            Error = L.Practice_NeedConnection;
            ShowNothing();
            return;
        }
        Next();
    }

    /// <summary>
    /// Preguntas que se pueden mostrar: sin conexión, solo las que no llevan imagen o cuya imagen quedó
    /// guardada (una pregunta con imagen no se entiende sin ella).
    /// </summary>
    private List<PracticeQuestionDto> Playable(List<PracticeQuestionDto> questions, bool offline) =>
        offline
            ? questions.Where(q => q.ImageUrl is null || images?.TryGetLocalPath(q.ImageUrl) is not null).ToList()
            : questions;

    private async Task SyncImagesAsync(PracticePackDto pack)
    {
        if (images is null)
            return;
        using var timeout = new CancellationTokenSource(ImageSyncTimeout);
        await images.SyncAsync(api, pack.Questions.Select(q => q.ImageUrl), timeout.Token);
    }

    private PracticePackDto? LoadCached()
    {
        var cached = prefs.Get(PackKey);
        if (cached is null)
            return null;
        try
        {
            var pack = JsonSerializer.Deserialize<PracticePackDto>(cached, Json);
            return pack is null ? null : pack with { Questions = pack.Questions ?? [] };
        }
        catch (JsonException)
        {
            return null; // pack guardado ilegible (versión vieja): como si no hubiera
        }
    }

    private void Forget()
    {
        prefs.Set(PackKey, null);
        images?.Clear();
    }

    private void ShowNothing()
    {
        _pool = [];
        _current = null;
        HasQuestion = false;
        Choices.Clear();
        QuestionText = "";
        ImageUrl = null;
        Answered = false;
    }

    private void Next()
    {
        if (_pool.Count == 0) return;
        _current = _pool[_rng.Next(_pool.Count)];
        QuestionText = _current.Text;
        ImageUrl = ImageFor(_current.ImageUrl);
        Answered = false;
        Explanation = "";
        FunFact = null;
        Choices.Clear();
        foreach (var c in _current.Choices)
            Choices.Add(new PracticeChoice(c));
        HasQuestion = true;
    }

    /// <summary>La imagen guardada en disco si existe (sirve sin conexión); si no, la de la API.</summary>
    internal string? ImageFor(string? imageUrl)
    {
        if (imageUrl is null)
            return null;
        return images?.TryGetLocalPath(imageUrl) ?? api.BaseUrl + imageUrl;
    }

    [RelayCommand]
    private void Answer(PracticeChoice choice)
    {
        if (Answered || _current is null) return;
        Answered = true;
        TotalCount++;
        WasCorrect = choice.Id == _current.CorrectChoiceId;
        if (WasCorrect)
        {
            CorrectCount++;
            haptics?.Success(); // refuerzo táctil sutil en cada acierto
        }

        choice.IsSelected = true;
        foreach (var c in Choices)
        {
            if (c.Id == _current.CorrectChoiceId) c.ShowCorrect = true;
            else if (c.IsSelected) c.ShowWrong = true;
        }
        Explanation = _current.Explanation;
        FunFact = _current.FunFact;
    }

    [RelayCommand]
    private void NextQuestion() => Next();
}
