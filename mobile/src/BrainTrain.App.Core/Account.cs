namespace BrainTrain.App.Core;

/// <summary>
/// Salir de la cuenta en este teléfono: cerrar sesión y borrar la cuenta. Además de la API, limpia lo
/// que la cuenta dejó en el dispositivo (el repaso guardado con sus respuestas y sus imágenes) y, cuando
/// corresponde, rota el identificador del dispositivo para que «Jugar como invitado» cree un invitado nuevo.
/// </summary>
public sealed class AccountSession(
    ApiClient api, IAppPreferences prefs, IDeviceIdentity? device = null,
    PracticeImageCache? practiceImages = null, IReminderScheduler? reminders = null)
{
    private readonly IDeviceIdentity _device = device ?? new DeviceIdentity(prefs);

    /// <summary>
    /// Cierra la sesión en el servidor (revoca el refresh token de este teléfono; sin red se cierra igual)
    /// y en el teléfono. Si la cuenta tenía email, el identificador del dispositivo rota: así «Jugar como
    /// invitado» crea un invitado nuevo. Un invitado conserva el suyo y vuelve a su cuenta con «¡Jugar ya!»
    /// (no tiene contraseña con la que recuperarla).
    /// </summary>
    public async Task LogoutAsync(bool accountHadEmail, CancellationToken ct = default)
    {
        await api.LogoutAsync(ct: ct);
        ForgetPractice();
        if (accountHadEmail)
            await _device.RotateAsync();
    }

    /// <summary>
    /// Borra la cuenta y todo lo suyo en el servidor. Con email exige la contraseña
    /// (<see cref="ApiException"/> 400 invalid_password); si falla, la sesión sigue abierta. Al borrarla
    /// se olvida la sesión, el repaso guardado y el recordatorio diario, y rota el identificador del dispositivo.
    /// </summary>
    public async Task DeleteAccountAsync(string? password, CancellationToken ct = default)
    {
        await api.DeleteAccountAsync(string.IsNullOrEmpty(password) ? null : password, ct);
        ForgetPractice();
        await _device.RotateAsync();
        if (reminders is not null)
        {
            try { await reminders.CancelAllAsync(); }
            catch (Exception e) { System.Diagnostics.Debug.WriteLine($"[Cuenta] Recordatorio: {e.Message}"); }
        }
        prefs.Set(ViewModels.SettingsViewModel.ReminderEnabledKey, "0");
    }

    /// <summary>
    /// El repaso guardado trae las respuestas de las partidas de ESTA cuenta: no debe verlo quien entre
    /// después en el mismo teléfono.
    /// </summary>
    private void ForgetPractice()
    {
        prefs.Set(ViewModels.PracticeViewModel.PackKey, null);
        prefs.Set(ViewModels.PracticeViewModel.LegacyPackKey, null);
        practiceImages?.Clear();
    }
}

/// <summary>
/// Páginas web de BrainTrain que la app abre o muestra: el portal de compras (B2) y el borrado de cuenta
/// (B1) en el servidor, y la política de privacidad (propiedad MSBuild PrivacyUrl; vacía → se oculta).
/// </summary>
public sealed class AppLinks
{
    public AppLinks(Uri apiBaseUrl, string? privacyUrl = null, bool webStoreEnabled = true)
    {
        ApiBaseUrl = ApiEndpoint.NormalizeBaseUrl(apiBaseUrl.ToString());
        PrivacyUrl = Uri.TryCreate(privacyUrl?.Trim(), UriKind.Absolute, out var privacy)
                     && (privacy.Scheme == Uri.UriSchemeHttps || privacy.Scheme == Uri.UriSchemeHttp)
            ? privacy
            : null;
        WebStoreEnabled = webStoreEnabled;
    }

    /// <summary>URL base de la API (con "/" final).</summary>
    public Uri ApiBaseUrl { get; }

    /// <summary>Portal web de compras: <c>{ApiBaseUrl}portal</c>, donde se entra con el código de la app.</summary>
    public Uri PortalUrl => new(ApiBaseUrl, "portal");

    /// <summary>Página para borrar la cuenta desde la web (la URL que piden Google Play y App Store).</summary>
    public Uri AccountDeletionUrl => new(ApiBaseUrl, "account/delete");

    /// <summary>Política de privacidad; null si la app se compiló sin PrivacyUrl (el enlace se oculta).</summary>
    public Uri? PrivacyUrl { get; }

    /// <summary>
    /// «Comprar en la web» visible (propiedad MSBuild WebStoreLink, por defecto true). Se apaga en las
    /// compilaciones para tiendas cuyas reglas no permiten enlazar a otro medio de pago desde la app.
    /// </summary>
    public bool WebStoreEnabled { get; }
}

/// <summary>
/// Mensajes de la app para los errores del servidor que el jugador puede corregir, en el idioma de la
/// app (el servidor responde en español). Un código desconocido conserva el mensaje del servidor.
/// </summary>
public static class ApiErrors
{
    public static string Message(ApiException e) => e.Code switch
    {
        "name_not_allowed" => L.Error_NameNotAllowed,
        "bad_name" => L.Error_BadName,
        "invalid_password" => L.Account_InvalidPassword,
        "invalid_code" => L.Auth_InvalidCode,
        "code_expired" => L.Auth_CodeExpired,
        "too_many_attempts" => L.Auth_TooManyAttempts,
        "email_not_configured" => L.Auth_EmailNotConfigured,
        "weak_password" => L.Auth_WeakPassword,
        "bad_email" => L.Auth_BadEmail,
        "bad_credentials" => L.Auth_BadCredentials,
        "email_taken" => L.Auth_EmailTaken,
        "duel_expired" => L.Duel_Expired,
        "practice_rate_limited" => L.Practice_RateLimited,
        "rate_limited" => L.Error_RateLimited,
        _ => e.Message
    };
}
