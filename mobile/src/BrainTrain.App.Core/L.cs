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

    // ---------- The game, when the phone cannot show it ----------
    public static string Game_OldEngineTitle => T("Tu teléfono necesita una actualización", "Your phone needs an update", "Seu celular precisa de uma atualização");
    public static string Game_OldEngineText => T(
        "El juego se dibuja con una pieza de Android («Android System WebView» o Chrome), y la de este teléfono es muy vieja o está apagada.\n\nActualízala en la tienda y vuelve: tu progreso te espera.",
        "The game is drawn by a part of Android (“Android System WebView” or Chrome), and the one on this phone is too old or turned off.\n\nUpdate it in the store and come back: your progress is waiting for you.",
        "O jogo é desenhado por uma parte do Android (“Android System WebView” ou Chrome), e a deste celular é muito antiga ou está desligada.\n\nAtualize na loja e volte: seu progresso espera por você.");
    public static string Game_OldEngineButton => T("Actualizar en la tienda", "Update it in the store", "Atualizar na loja");
    public static string Game_StoppedTitle => T("El juego se detuvo", "The game stopped", "O jogo parou");
    public static string Game_StoppedText => T(
        "Tu progreso está guardado. Si vuelve a pasar, cierra otras apps: al teléfono le falta memoria.",
        "Your progress is saved. If it happens again, close other apps: the phone is short of memory.",
        "Seu progresso está salvo. Se acontecer de novo, feche outros apps: falta memória no celular.");
    public static string Game_StoppedButton => T("Volver a abrirlo", "Open it again", "Abrir de novo");
    public static string Classic_BackToGame => T("← Volver al juego", "← Back to the game", "← Voltar ao jogo");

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
    public static string Common_Cancel => T("Cancelar", "Cancel", "Cancelar");
    public static string Common_GotIt => T("Entendido", "Got it", "Entendi");

    // ---------- Errores del servidor con mensaje propio de la app ----------
    public static string Error_NameNotAllowed => T(
        "Ese nombre no está permitido. Elige otro sin groserías, insultos, enlaces ni datos de contacto.",
        "That name isn't allowed. Pick one without swear words, insults, links or contact details.",
        "Esse nome não é permitido. Escolha outro sem palavrões, insultos, links ou dados de contato.");
    public static string Error_BadName => T(
        "El nombre debe tener entre 2 y 40 caracteres.",
        "Your name must be 2 to 40 characters long.",
        "O nome deve ter entre 2 e 40 caracteres.");
    public static string Error_RateLimited => T(
        "Demasiados intentos seguidos. Espera un momento y vuelve a probar.",
        "Too many attempts in a row. Wait a moment and try again.",
        "Muitas tentativas seguidas. Espere um pouco e tente de novo.");
    public static string Session_Expired => T(
        "Tu sesión se cerró (cambiaste la contraseña o se cerró en otro dispositivo). Vuelve a entrar.",
        "Your session ended (your password changed or you logged out on another device). Please log in again.",
        "Sua sessão foi encerrada (a senha mudou ou você saiu em outro dispositivo). Entre de novo.");

    // ---------- Práctica offline = repaso ----------
    public static string Practice_Title => T("📴 Repaso", "📴 Review", "📴 Revisão");
    public static string Practice_Desc => T(
        "Repasa las preguntas de tus partidas terminadas: sin internet, sin vidas y sin XP, con su explicación al instante.",
        "Review the questions from your finished games: no internet, no lives, no XP, with instant explanations.",
        "Revise as perguntas das suas partidas terminadas: sem internet, sem vidas e sem XP, com a explicação na hora.");
    public static string Practice_Offline => T("Modo sin conexión (repaso guardado)", "Offline mode (saved review)", "Modo offline (revisão salva)");
    public static string Practice_Next => T("Siguiente ➡️", "Next ➡️", "Próxima ➡️");
    public static string Practice_Correct => T("¡Correcto! 🎉", "Correct! 🎉", "Correto! 🎉");
    public static string Practice_Wrong => T("Casi… mira por qué 👇", "Almost… here's why 👇", "Quase… veja o porquê 👇");
    public static string Home_Practice => T("📴 Repaso (sin conexión)", "📴 Review (offline)", "📴 Revisão (offline)");
    public static string Practice_EmptyTitle => T(
        "Juega partidas para desbloquear el repaso",
        "Play games to unlock your review",
        "Jogue partidas para desbloquear a revisão");
    public static string Practice_EmptyDesc => T(
        "Cada partida que terminas suma aquí sus preguntas, con la respuesta y su explicación, para repasarlas cuando quieras, incluso sin internet.",
        "Every game you finish adds its questions here, with the answer and its explanation, so you can review them anytime, even offline.",
        "Cada partida que você termina adiciona aqui as perguntas, com a resposta e a explicação, para revisar quando quiser, mesmo sem internet.");
    public static string Practice_NeedConnection => T(
        "Necesitas conexión la primera vez para descargar tu repaso.",
        "You need a connection the first time to download your review.",
        "Você precisa de conexão na primeira vez para baixar sua revisão.");
    public static string Practice_RateLimited => T(
        "Ya descargaste un repaso hace poco. Inténtalo de nuevo en un par de minutos.",
        "You downloaded a review a moment ago. Try again in a couple of minutes.",
        "Você baixou uma revisão há pouco. Tente de novo em alguns minutos.");
    public static string Practice_Available(int count) => string.Format(Culture, T(
        "{0} preguntas para repasar",
        "{0} questions to review",
        "{0} perguntas para revisar"), count);

    // ---------- Iniciar sesión, crear cuenta y recuperar la contraseña ----------
    public static string Auth_TitleLogin => T("Iniciar sesión", "Log in", "Entrar");
    public static string Auth_TitleRegister => T("Crear cuenta", "Create account", "Criar conta");
    public static string Auth_TitleUpgrade => T("Guarda tu progreso", "Save your progress", "Salve seu progresso");
    public static string Auth_TitleForgot => T("Recuperar contraseña", "Reset your password", "Recuperar senha");
    public static string Auth_TitleReset => T("Nueva contraseña", "New password", "Nova senha");
    public static string Auth_UpgradeDesc => T(
        "Tu progreso se guarda en la nube y podrás entrar desde cualquier dispositivo.",
        "Your progress is saved in the cloud and you can log in from any device.",
        "Seu progresso fica salvo na nuvem e você pode entrar de qualquer dispositivo.");
    public static string Auth_ForgotDesc => T(
        "Escribe el correo de tu cuenta y te enviaremos un código de 6 dígitos.",
        "Enter your account's email and we'll send you a 6-digit code.",
        "Digite o e-mail da sua conta e enviaremos um código de 6 dígitos.");
    public static string Auth_CodeSent(string email) => string.Format(Culture, T(
        "Si {0} es de una cuenta de BrainTrain, te llegó un código de 6 dígitos (vale 15 minutos). Revisa también el correo no deseado.",
        "If {0} belongs to a BrainTrain account, a 6-digit code is on its way (valid for 15 minutes). Check your spam folder too.",
        "Se {0} for de uma conta do BrainTrain, você recebeu um código de 6 dígitos (vale 15 minutos). Confira também a caixa de spam."), email);
    public static string Auth_NamePlaceholder => T("Nombre", "Name", "Nome");
    public static string Auth_EmailPlaceholder => T("Correo electrónico", "Email", "E-mail");
    public static string Auth_PasswordPlaceholder => T("Contraseña (mínimo 8 caracteres)", "Password (at least 8 characters)", "Senha (mínimo de 8 caracteres)");
    public static string Auth_CodePlaceholder => T("Código de 6 dígitos", "6-digit code", "Código de 6 dígitos");
    public static string Auth_NewPasswordPlaceholder => T("Contraseña nueva (mínimo 8 caracteres)", "New password (at least 8 characters)", "Nova senha (mínimo de 8 caracteres)");
    public static string Auth_Continue => T("Continuar", "Continue", "Continuar");
    public static string Auth_SendCode => T("Enviarme el código", "Send me the code", "Enviar o código");
    public static string Auth_ResendCode => T("Enviar otro código", "Send another code", "Enviar outro código");
    public static string Auth_ChangePassword => T("Cambiar contraseña y entrar", "Change password and log in", "Trocar a senha e entrar");
    public static string Auth_ForgotLink => T("¿Olvidaste tu contraseña?", "Forgot your password?", "Esqueceu sua senha?");
    public static string Auth_CreateAccount => T("Crear cuenta nueva", "Create a new account", "Criar uma conta nova");
    public static string Auth_BackToLogin => T("Volver a iniciar sesión", "Back to log in", "Voltar para entrar");
    public static string Auth_Back => T("Volver", "Back", "Voltar");
    public static string Auth_InvalidCode => T(
        "El código no es correcto. Revísalo o pide uno nuevo.",
        "That code isn't right. Check it or ask for a new one.",
        "O código não está correto. Confira ou peça um novo.");
    public static string Auth_CodeExpired => T("El código venció. Pide uno nuevo.", "The code has expired. Ask for a new one.", "O código venceu. Peça um novo.");
    public static string Auth_TooManyAttempts => T(
        "Demasiados intentos con este código. Pide uno nuevo.",
        "Too many attempts with this code. Ask for a new one.",
        "Muitas tentativas com este código. Peça um novo.");
    public static string Auth_EmailNotConfigured => T(
        "La recuperación de contraseña por correo no está disponible por ahora. Inténtalo más tarde.",
        "Password recovery by email isn't available right now. Please try again later.",
        "A recuperação de senha por e-mail não está disponível agora. Tente mais tarde.");
    public static string Auth_WeakPassword => T(
        "La contraseña debe tener al menos 8 caracteres.",
        "Your password must be at least 8 characters long.",
        "A senha deve ter pelo menos 8 caracteres.");
    public static string Auth_BadEmail => T("Revisa el correo: no parece válido.", "Check your email: it doesn't look valid.", "Confira o e-mail: ele não parece válido.");
    public static string Auth_BadCredentials => T("Correo o contraseña incorrectos.", "Wrong email or password.", "E-mail ou senha incorretos.");
    public static string Auth_EmailTaken => T(
        "Ese correo ya está registrado. Inicia sesión o recupera tu contraseña.",
        "That email is already registered. Log in or reset your password.",
        "Esse e-mail já está cadastrado. Entre ou recupere sua senha.");
    public static string Auth_UpgradeNameNotAllowed => T(
        "Tu nombre actual no está permitido. Cámbialo en tu perfil y vuelve a intentarlo.",
        "Your current name isn't allowed. Change it in your profile and try again.",
        "Seu nome atual não é permitido. Troque-o no seu perfil e tente de novo.");

    // ---------- Cuenta (Ajustes) ----------
    public static string Settings_Guest => T("Jugando como invitado", "Playing as a guest", "Jogando como convidado");
    public static string Settings_GuestLogoutHint => T(
        "Como invitado, tu progreso queda en este teléfono: vuelve a él con «¡Jugar ya!». Crea una cuenta para no perderlo nunca.",
        "As a guest, your progress stays on this phone: get it back with “Play now!”. Create an account so you never lose it.",
        "Como convidado, seu progresso fica neste celular: volte a ele com “Jogar agora!”. Crie uma conta para nunca perdê-lo.");
    public static string Settings_Privacy => T("🔒 Política de privacidad", "🔒 Privacy policy", "🔒 Política de privacidade");
    public static string Settings_DeleteAccount => T("Borrar mi cuenta", "Delete my account", "Excluir minha conta");
    public static string Settings_DeleteWarning => T(
        "Se borrarán para siempre tu progreso, nivel, racha, monedas, vidas, logros y lo que hayas comprado. No se puede deshacer.",
        "Your progress, level, streak, coins, lives, achievements and anything you bought will be deleted forever. This can't be undone.",
        "Seu progresso, nível, sequência, moedas, vidas, conquistas e tudo o que você comprou serão excluídos para sempre. Não dá para desfazer.");
    public static string Settings_DeletePasswordHint => T("Escribe tu contraseña para confirmar.", "Enter your password to confirm.", "Digite sua senha para confirmar.");
    public static string Settings_DeletePasswordPlaceholder => T("Contraseña", "Password", "Senha");
    public static string Settings_DeleteConfirm => T("Sí, borrar mi cuenta para siempre", "Yes, delete my account forever", "Sim, excluir minha conta para sempre");
    public static string Settings_DeletePasswordRequired => T(
        "Escribe tu contraseña para borrar la cuenta.",
        "Enter your password to delete the account.",
        "Digite sua senha para excluir a conta.");
    public static string Account_InvalidPassword => T("La contraseña no es correcta.", "That password isn't right.", "A senha não está correta.");

    // ---------- Comprar en la web (portal con código de la app) ----------
    public static string WebStore_Button => T("🌐 Comprar en la web", "🌐 Buy on the web", "🌐 Comprar na web");
    public static string WebStore_ButtonDesc => T(
        "¿Prefieres PayPal? Compra desde el navegador con un código de la app, también como invitado.",
        "Prefer PayPal? Buy in your browser with an app code, even as a guest.",
        "Prefere PayPal? Compre pelo navegador com um código do app, mesmo como convidado.");
    public static string WebStore_GetCode => T("Obtener mi código", "Get my code", "Obter meu código");
    public static string WebStore_Title => T("🌐 Comprar en la web", "🌐 Buy on the web", "🌐 Comprar na web");
    public static string WebStore_Desc => T(
        "Paga con PayPal desde el navegador. Lo que compres llega a esta cuenta.",
        "Pay with PayPal in your browser. Whatever you buy goes to this account.",
        "Pague com PayPal pelo navegador. O que você comprar chega a esta conta.");
    public static string WebStore_Step1 => T(
        "1. Abre el portal en el navegador (aquí o en una computadora):",
        "1. Open the portal in a browser (here or on a computer):",
        "1. Abra o portal no navegador (aqui ou em um computador):");
    public static string WebStore_Step2 => T("2. Entra con este código de la app:", "2. Log in with this app code:", "2. Entre com este código do app:");
    public static string WebStore_OpenPortal => T("Abrir el portal", "Open the portal", "Abrir o portal");
    public static string WebStore_Copy => T("📋 Copiar código", "📋 Copy code", "📋 Copiar código");
    public static string WebStore_Copied => T("📋 Código copiado.", "📋 Code copied.", "📋 Código copiado.");
    public static string WebStore_NewCode => T("🔄 Otro código", "🔄 New code", "🔄 Outro código");
    public static string WebStore_ExpiresAt(string time) => string.Format(Culture, T(
        "Vence a las {0} y sirve una sola vez.",
        "Expires at {0} and works only once.",
        "Vence às {0} e só pode ser usado uma vez."), time);
    public static string WebStore_Expired => T(
        "Este código ya venció. Toca «Otro código».",
        "This code has expired. Tap “New code”.",
        "Este código já venceu. Toque em “Outro código”.");
    public static string WebStore_Warning => T(
        "No compartas el código: da acceso a tu cuenta durante unos minutos.",
        "Don't share this code: it gives access to your account for a few minutes.",
        "Não compartilhe o código: ele dá acesso à sua conta por alguns minutos.");
    public static string WebStore_OpenFailed => T(
        "No se pudo abrir el navegador. Escribe la dirección a mano.",
        "Couldn't open the browser. Type the address yourself.",
        "Não foi possível abrir o navegador. Digite o endereço.");

    // ---------- Ligas y leaderboard ----------
    /// <summary>Nombre de la liga por su nivel (0 Bronce … 4 Leyenda); null si el servidor manda uno desconocido.</summary>
    public static string? League_Name(int tier) => tier switch
    {
        0 => T("Bronce", "Bronze", "Bronze"),
        1 => T("Plata", "Silver", "Prata"),
        2 => T("Oro", "Gold", "Ouro"),
        3 => T("Diamante", "Diamond", "Diamante"),
        4 => T("Leyenda", "Legend", "Lenda"),
        _ => null
    };
    public static string League_Label(string name) => string.Format(Culture, T("🛡️ Liga {0}", "🛡️ {0} League", "🛡️ Liga {0}"), name);
    public static string League_GoalTitle => T("🎯 Meta de la semana", "🎯 This week's goal", "🎯 Meta da semana");
    public static string League_GoalPromote(int xp, string nextName) => string.Format(Culture, T(
        "Gana {0} XP más para subir a {1}",
        "Earn {0} more XP to move up to {1}",
        "Ganhe mais {0} XP para subir para {1}"), xp, nextName);
    public static string League_GoalPromoted(string nextName) => string.Format(Culture, T(
        "¡Ascenso asegurado! Subes a {0} al cerrar la semana",
        "Promotion locked in! You move up to {0} when the week ends",
        "Promoção garantida! Você sobe para {0} quando a semana fechar"), nextName);
    public static string League_GoalStay(int stayXp, int missing) => string.Format(Culture, T(
        "Mantén {0} XP para no bajar: te faltan {1}",
        "Keep {0} XP to avoid moving down: {1} to go",
        "Mantenha {0} XP para não cair: faltam {1}"), stayXp, missing);
    public static string League_GoalSafe => T(
        "Ya aseguraste quedarte en tu liga",
        "You've secured your spot in this league",
        "Você já garantiu sua vaga nesta liga");
    public static string League_GoalTop => T("¡Estás en la liga más alta!", "You're in the top league!", "Você está na liga mais alta!");
    public static string League_Rank(int rank, int players) => string.Format(Culture, T(
        "Puesto #{0} de {1} en tu división",
        "#{0} of {1} in your division",
        "#{0} de {1} na sua divisão"), rank, players);
    public static string League_EndsIn(string duration) => string.Format(Culture, T(
        "La semana cierra en {0}",
        "The week ends in {0}",
        "A semana fecha em {0}"), duration);
    public static string Leaderboard_Title => T("🏆 Liga semanal", "🏆 Weekly league", "🏆 Liga semanal");
    public static string Leaderboard_Global => T("🌍 Global", "🌍 Global", "🌍 Global");
    public static string Leaderboard_Division => T("🛡️ Mi división", "🛡️ My division", "🛡️ Minha divisão");
    public static string Leaderboard_MyRank(int rank) => string.Format(Culture, T("Tu posición: #{0}", "Your position: #{0}", "Sua posição: #{0}"), rank);
    public static string Leaderboard_EmptyGlobal => T(
        "Aún no hay jugadores esta semana. ¡Sé la primera persona del podio!",
        "No players yet this week. Be the first on the podium!",
        "Ainda não há jogadores nesta semana. Seja a primeira pessoa no pódio!");
    public static string Leaderboard_EmptyDivision => T(
        "Nadie de tu división suma XP esta semana. ¡Juega una partida y toma la delantera!",
        "No one in your division has XP this week yet. Play a game and take the lead!",
        "Ninguém da sua divisão somou XP nesta semana. Jogue uma partida e saia na frente!");

    // ---------- Duelos: estado de cada duelo ----------
    public static string Duel_StatusWaiting(string code) => string.Format(Culture, T(
        "Código {0} — esperando rival. ¡Compártelo!",
        "Code {0} — waiting for a rival. Share it!",
        "Código {0} — esperando um rival. Compartilhe!"), code);
    public static string Duel_StatusNotPlayedYet => T(
        "El código llega cuando termines tu partida.",
        "You get the code when you finish your game.",
        "O código chega quando você terminar sua partida.");
    public static string Duel_StatusYourTurn => T("¡Te toca jugar!", "Your turn to play!", "Sua vez de jogar!");
    public static string Duel_StatusWaitingRival => T("Esperando que tu rival termine…", "Waiting for your rival to finish…", "Esperando seu rival terminar…");
    public static string Duel_StatusWon(int mine, int theirs) => string.Format(Culture, T(
        "🏆 ¡Ganaste {0}-{1}! (+20 XP)", "🏆 You won {0}-{1}! (+20 XP)", "🏆 Você ganhou de {0} a {1}! (+20 XP)"), mine, theirs);
    public static string Duel_StatusLost(int mine, int theirs) => string.Format(Culture, T(
        "😅 Perdiste {0}-{1}. ¡Revancha!", "😅 You lost {0}-{1}. Rematch!", "😅 Você perdeu de {0} a {1}. Revanche!"), mine, theirs);
    public static string Duel_StatusTie(int mine, int theirs) => string.Format(Culture, T(
        "🤝 Empate {0}-{1}", "🤝 Tie {0}-{1}", "🤝 Empate {0}-{1}"), mine, theirs);
    public static string Duel_StatusExpiredNoRival => T(
        "⌛ Expiró: nadie aceptó el reto a tiempo.",
        "⌛ Expired: no one accepted the challenge in time.",
        "⌛ Expirou: ninguém aceitou o desafio a tempo.");
    public static string Duel_StatusExpired => T(
        "⌛ Expiró: el duelo no se jugó a tiempo.",
        "⌛ Expired: the duel wasn't played in time.",
        "⌛ Expirou: o duelo não foi jogado a tempo.");
    public static string Duel_WaitingRivalName => T("(esperando rival)", "(waiting for a rival)", "(esperando um rival)");
    public static string Duel_NoRivalName => T("(sin rival)", "(no rival)", "(sem rival)");
    public static string Duel_Expired => T("Ese duelo ya expiró. ¡Crea uno nuevo!", "That duel has expired. Create a new one!", "Esse duelo já expirou. Crie um novo!");

    // ---------- Perfil: nombre visible ----------
    public static string Profile_EditName => T("✏️ Cambiar nombre", "✏️ Change name", "✏️ Mudar nome");
    public static string Profile_SaveName => T("Guardar", "Save", "Salvar");
    public static string Profile_NameSaved => T("✅ Nombre actualizado.", "✅ Name updated.", "✅ Nome atualizado.");
    public static string Profile_NamePlaceholder => T("Tu nombre o apodo", "Your name or nickname", "Seu nome ou apelido");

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
