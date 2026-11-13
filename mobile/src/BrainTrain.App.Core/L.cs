namespace BrainTrain.App.Core;

/// <summary>
/// Localización ligera ES/EN/PT por diccionario (sin toolchain resx).
/// Las páginas usan {x:Static core:L.Clave}: el idioma se aplica a cada página
/// nueva; tras cambiarlo en Ajustes, un reinicio lo aplica en todas partes.
/// El contenido del juego (preguntas) permanece en español por ahora.
/// </summary>
public static class L
{
    public const string PrefKey = "app.lang";
    public static string Language { get; private set; } = "es";

    public static readonly (string Code, string Name)[] Languages =
        [("es", "Español"), ("en", "English"), ("pt", "Português")];

    public static void SetLanguage(string lang) =>
        Language = lang is "en" or "pt" ? lang : "es";

    private static string T(string es, string en, string pt) =>
        Language switch { "en" => en, "pt" => pt, _ => es };

    /// <summary>Formato de los números enteros que llevan algunos textos (igual en los tres idiomas).</summary>
    private static System.Globalization.CultureInfo Culture => System.Globalization.CultureInfo.InvariantCulture;

    // ---------- Onboarding ----------
    public static string App_Slogan => T(
        "Acertijos, lógica y preguntas capciosas.\nEntrena tu ingenio jugando.",
        "Riddles, logic and trick questions.\nTrain your wit by playing.",
        "Enigmas, lógica e perguntas capciosas.\nTreine sua mente jogando.");
    public static string Onboarding_NameQuestion => T("¿Cómo te llamamos?", "What should we call you?", "Como podemos te chamar?");
    public static string Onboarding_NamePlaceholder => T("Tu nombre o apodo (opcional)", "Your name or nickname (optional)", "Seu nome ou apelido (opcional)");
    public static string Onboarding_PickAvatar => T("Elige tu avatar", "Pick your avatar", "Escolha seu avatar");
    public static string Onboarding_PlayNow => T("¡Jugar ya!", "Play now!", "Jogar agora!");
    public static string Onboarding_HaveAccount => T("Ya tengo cuenta", "I have an account", "Já tenho conta");

    // ---------- Home ----------
    public static string Home_DailyTitle => T("⚡ Reto del día", "⚡ Daily challenge", "⚡ Desafio do dia");
    public static string Home_DailyDesc => T(
        "7 preguntas, gratis (no gasta vidas) y con bonus de XP. ¡Mantén tu racha!",
        "7 questions, free (no lives spent) with bonus XP. Keep your streak!",
        "7 perguntas, grátis (não gasta vidas) e com bônus de XP. Mantenha sua sequência!");
    public static string Home_QuickGame => T("🎲 Partida rápida", "🎲 Quick game", "🎲 Partida rápida");
    public static string Home_Training => T("🧠 Entrenamiento", "🧠 Training", "🧠 Treino");
    public static string Home_Focus => T("🧘 Enfoque", "🧘 Focus", "🧘 Foco");
    public static string Home_Duels => T("⚔️ Duelos 1v1", "⚔️ 1v1 Duels", "⚔️ Duelos 1v1");
    public static string Home_Categories => T("Categorías", "Categories", "Categorias");
    public static string Home_QuestsTitle => T("🎁 Misiones de hoy", "🎁 Today's quests", "🎁 Missões de hoje");
    public static string Home_CalibTitle => T("🧪 Descubre tu nivel", "🧪 Find your level", "🧪 Descubra seu nível");
    public static string Home_CalibDesc => T(
        "10 preguntas rápidas (gratis) para calibrar tu dificultad y armar tu radar de habilidades.",
        "10 quick questions (free) to calibrate your difficulty and build your skills radar.",
        "10 perguntas rápidas (grátis) para calibrar sua dificuldade e montar seu radar de habilidades.");
    public static string Home_CalibButton => T("Hacer mi test", "Take my test", "Fazer meu teste");
    public static string Daily_Play => T("Jugar el reto", "Play the challenge", "Jogar o desafio");
    public static string Daily_Done => T("✅ Completado por hoy", "✅ Done for today", "✅ Concluído por hoje");

    // ---------- Quiz / Resultados ----------
    public static string Quiz_Confirm => T("Confirmar respuesta", "Confirm answer", "Confirmar resposta");
    public static string Results_Learn => T("Aprende de cada pregunta", "Learn from every question", "Aprenda com cada pergunta");
    public static string Results_Share => T("📤 Compartir mi resultado", "📤 Share my result", "📤 Compartilhar meu resultado");
    public static string Results_KeepPlaying => T("Seguir jugando", "Keep playing", "Continuar jogando");

    // ---------- Tienda ----------
    public static string Store_Title => T("🛒 Tienda", "🛒 Store", "🛒 Loja");
    public static string Store_FreeLife => T("📺 Vida gratis", "📺 Free life", "📺 Vida grátis");
    public static string Store_FreeLifeDesc => T(
        "Mira un anuncio corto y recibe ❤️ +1 (hasta 5 al día).",
        "Watch a short ad and get ❤️ +1 (up to 5 a day).",
        "Assista a um anúncio curto e ganhe ❤️ +1 (até 5 por dia).");
    public static string Store_WatchAd => T("Ver anuncio", "Watch ad", "Ver anúncio");
    public static string Store_RefillTitle => T("Recarga con monedas", "Refill with coins", "Recarregue com moedas");
    public static string Store_Refill => T("Recargar vidas", "Refill lives", "Recarregar vidas");
    public static string Store_RefillDone => T("⚡ ¡Vidas recargadas con tus monedas!", "⚡ Lives refilled with your coins!", "⚡ Vidas recarregadas com suas moedas!");
    public static string Store_LivesGranted(int lives) => string.Format(Culture,
        T("⚡ +{0} vidas. ¡A jugar!", "⚡ +{0} lives. Let's play!", "⚡ +{0} vidas. Bora jogar!"), lives);
    public static string Store_CoinsGranted(int coins) => string.Format(Culture,
        T("🪙 +{0} monedas.", "🪙 +{0} coins.", "🪙 +{0} moedas."), coins);
    public static string Store_PremiumGranted => T(
        "⭐ ¡Ya eres Premium! Sin anuncios, 8 vidas y regeneración rápida.",
        "⭐ You're Premium! No ads, 8 lives and faster refills.",
        "⭐ Agora você é Premium! Sem anúncios, 8 vidas e recarga mais rápida.");
    public static string Store_AlreadyCredited => T(
        "✅ Esa compra ya estaba acreditada en tu cuenta.",
        "✅ That purchase was already credited to your account.",
        "✅ Essa compra já estava creditada na sua conta.");
    public static string Store_PurchasePending => T(
        "⏳ Tu pago está pendiente. Lo acreditaremos apenas la tienda lo confirme.",
        "⏳ Your payment is pending. We'll credit it as soon as the store confirms it.",
        "⏳ Seu pagamento está pendente. Vamos creditar assim que a loja confirmar.");
    public static string Store_PurchaseSavedOffline => T(
        "Sin conexión con el servidor. Tu compra quedó guardada y se acreditará al volver a abrir la tienda.",
        "Couldn't reach the server. Your purchase is saved and will be credited the next time you open the store.",
        "Sem conexão com o servidor. Sua compra ficou salva e será creditada quando você abrir a loja de novo.");
    public static string Store_PurchasesRecovered(int count) => string.Format(Culture, T(
        "🎁 Recuperamos {0} compra(s) que habían quedado pendientes. ¡Ya están en tu cuenta!",
        "🎁 We recovered {0} purchase(s) that were left pending. They're in your account now!",
        "🎁 Recuperamos {0} compra(s) que tinham ficado pendentes. Já estão na sua conta!"), count);
    public static string Store_StoreUnavailable => T(
        "La tienda de tu plataforma no está disponible ahora. Inténtalo más tarde.",
        "Your platform's store isn't available right now. Please try again later.",
        "A loja da sua plataforma não está disponível agora. Tente mais tarde.");
    public static string Store_ProductUnavailable => T(
        "Este paquete no está disponible en tu tienda.",
        "This pack isn't available in your store.",
        "Este pacote não está disponível na sua loja.");
    public static string Store_NotAllowed => T(
        "Este dispositivo no permite compras (revisa el control parental).",
        "This device doesn't allow purchases (check parental controls).",
        "Este dispositivo não permite compras (verifique o controle parental).");
    public static string Store_PurchaseFailed => T(
        "No se pudo completar la compra. Inténtalo de nuevo.",
        "The purchase couldn't be completed. Please try again.",
        "Não foi possível concluir a compra. Tente novamente.");
    public static string Store_AdUnavailable => T(
        "No hay anuncios disponibles ahora. Prueba en un rato.",
        "No ads available right now. Try again in a bit.",
        "Não há anúncios disponíveis agora. Tente daqui a pouco.");
    public static string Store_AdDismissed => T(
        "Mira el anuncio hasta el final para ganar la vida.",
        "Watch the ad to the end to earn the life.",
        "Assista ao anúncio até o fim para ganhar a vida.");
    public static string Store_AdVerifying => T("⏳ Verificando tu anuncio…", "⏳ Verifying your ad…", "⏳ Verificando seu anúncio…");
    public static string Store_AdPendingReward => T(
        "Tu anuncio se está verificando. Toca «Reclamar mi vida» en unos segundos.",
        "Your ad is still being verified. Tap “Claim my life” in a few seconds.",
        "Seu anúncio ainda está sendo verificado. Toque em “Resgatar minha vida” em alguns segundos.");
    public static string Store_ClaimPendingReward => T("❤️ Reclamar mi vida", "❤️ Claim my life", "❤️ Resgatar minha vida");
    public static string Store_AdLifeGranted(int remainingToday) => string.Format(Culture, T(
        "❤️ ¡+1 vida! Te quedan {0} anuncios hoy.",
        "❤️ +1 life! {0} ads left today.",
        "❤️ +1 vida! Restam {0} anúncios hoje."), remainingToday);
    public static string Store_LivesFull => T(
        "❤️ Ya tienes las vidas completas: guarda el anuncio para cuando lo necesites.",
        "❤️ Your lives are already full: save the ad for when you need it.",
        "❤️ Suas vidas já estão completas: guarde o anúncio para quando precisar.");
    public static string Store_PremiumNoAds => T(
        "⭐ Eres Premium: no necesitas anuncios.",
        "⭐ You're Premium: no ads needed.",
        "⭐ Você é Premium: não precisa de anúncios.");

    // ---------- Compartir (con enlace) ----------
    public static string Results_ShareTitle => T("Mi resultado en BrainTrain", "My BrainTrain result", "Meu resultado no BrainTrain");

    /// <summary>Resultado estilo Wordle (cuadrícula sin spoilers); <paramref name="storeUrl"/> va en su propia línea.</summary>
    public static string Results_ShareText(int correct, int total, bool daily, string grid, Uri? storeUrl)
    {
        var text = string.Format(Culture, daily
                ? T("🧠 BrainTrain — saqué {0}/{1} en el reto diario\n{2}\n¿Me ganas?",
                    "🧠 BrainTrain — I scored {0}/{1} in the daily challenge\n{2}\nCan you beat me?",
                    "🧠 BrainTrain — fiz {0}/{1} no desafio diário\n{2}\nConsegue me vencer?")
                : T("🧠 BrainTrain — saqué {0}/{1} en una partida\n{2}\n¿Me ganas?",
                    "🧠 BrainTrain — I scored {0}/{1} in a game\n{2}\nCan you beat me?",
                    "🧠 BrainTrain — fiz {0}/{1} em uma partida\n{2}\nConsegue me vencer?"),
            correct, total, grid);
        return storeUrl is null ? text : $"{text}\n{storeUrl.AbsoluteUri}";
    }

    public static string Duels_ShareTitle => T("Duelo BrainTrain", "BrainTrain duel", "Duelo BrainTrain");

    /// <summary>Invitación a un duelo: el código y, en su propia línea, la página del duelo (abre la app o la tienda).</summary>
    public static string Duels_ShareText(string code, Uri duelPage) => string.Format(Culture, T(
        "🧠⚔️ ¡Te reto a un duelo en BrainTrain! Entra con el código {0} y demuestra tu ingenio:\n{1}",
        "🧠⚔️ I challenge you to a BrainTrain duel! Join with the code {0} and show your wits:\n{1}",
        "🧠⚔️ Te desafio para um duelo no BrainTrain! Entre com o código {0} e mostre sua esperteza:\n{1}"),
        code, duelPage.AbsoluteUri);

    /// <summary>Se abrió la app con un enlace de duelo: el código ya está en la casilla.</summary>
    public static string Duels_InviteLoaded(string code) => string.Format(Culture, T(
        "🎯 ¡Te retaron a un duelo! El código {0} ya está cargado: únete cuando quieras.",
        "🎯 You've been challenged to a duel! The code {0} is ready: join whenever you want.",
        "🎯 Você foi desafiado para um duelo! O código {0} já está carregado: entre quando quiser."), code);

    // ---------- Notificaciones (canales de Android) ----------
    public static string Notif_DailyChannel => T("Reto diario", "Daily challenge", "Desafio diário");
    public static string Notif_DailyChannelDesc => T(
        "Recordatorio del reto diario de BrainTrain",
        "BrainTrain daily challenge reminder",
        "Lembrete do desafio diário do BrainTrain");
    public static string Notif_PushChannel => T("Avisos de BrainTrain", "BrainTrain alerts", "Avisos do BrainTrain");
    public static string Notif_PushChannelDesc => T(
        "Avisos de tu racha y de tus duelos",
        "Alerts about your streak and your duels",
        "Avisos da sua sequência e dos seus duelos");

    // ---------- Comunes ----------
    public static string Common_Offline => T("Sin conexión. Revisa tu internet.", "No connection. Check your internet.", "Sem conexão. Verifique sua internet.");

    // ---------- Práctica offline ----------
    public static string Practice_Title => T("📴 Práctica", "📴 Practice", "📴 Prática");
    public static string Practice_Desc => T(
        "Sin internet, sin vidas y sin XP: solo tú, las preguntas y sus explicaciones. Feedback al instante.",
        "No internet, no lives, no XP: just you, the questions and their explanations. Instant feedback.",
        "Sem internet, sem vidas e sem XP: só você, as perguntas e suas explicações. Feedback na hora.");
    public static string Practice_Offline => T("Modo sin conexión (pack guardado)", "Offline mode (cached pack)", "Modo offline (pacote salvo)");
    public static string Practice_Next => T("Siguiente ➡️", "Next ➡️", "Próxima ➡️");
    public static string Practice_Correct => T("¡Correcto! 🎉", "Correct! 🎉", "Correto! 🎉");
    public static string Practice_Wrong => T("Casi… mira por qué 👇", "Almost… here's why 👇", "Quase… veja o porquê 👇");
    public static string Home_Practice => T("📴 Práctica (sin conexión)", "📴 Practice (offline)", "📴 Prática (offline)");

    // ---------- Ajustes ----------
    public static string Settings_Title => T("⚙️ Ajustes", "⚙️ Settings", "⚙️ Configurações");
    public static string Settings_Reminder => T("Recordatorio del reto diario", "Daily challenge reminder", "Lembrete do desafio diário");
    public static string Settings_ReminderDesc => T(
        "Una notificación al día para no perder tu racha.",
        "One notification a day so you don't lose your streak.",
        "Uma notificação por dia para não perder sua sequência.");
    public static string Settings_Hour => T("Hora", "Time", "Hora");
    public static string Settings_SaveReminder => T("Guardar recordatorio", "Save reminder", "Salvar lembrete");
    public static string Settings_Account => T("Cuenta", "Account", "Conta");
    public static string Settings_SaveProgress => T("Guardar mi progreso (crear cuenta)", "Save my progress (create account)", "Salvar meu progresso (criar conta)");
    public static string Settings_Logout => T("Cerrar sesión", "Log out", "Sair");
    public static string Settings_Language => T("Idioma", "Language", "Idioma");
    public static string Settings_LanguageNote => T(
        "El cambio completo se aplica al reiniciar la app. El contenido del juego está en español.",
        "Full change applies after restarting the app. Game content is in Spanish.",
        "A mudança completa é aplicada ao reiniciar o app. O conteúdo do jogo está em espanhol.");
}
