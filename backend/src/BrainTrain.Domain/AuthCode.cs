namespace BrainTrain.Domain;

/// <summary>Para qué sirve un código de un solo uso.</summary>
public enum AuthCodePurpose
{
    /// <summary>6 dígitos enviados por correo para restablecer la contraseña (15 min, 5 intentos).</summary>
    PasswordReset = 0,

    /// <summary>8 caracteres que muestra la app para entrar al portal web sin contraseña (10 min, un uso).</summary>
    PortalLogin = 1
}

/// <summary>
/// Código de un solo uso ligado a un usuario (recuperar la contraseña, entrar al portal web).
/// Solo se guarda su hash (HMAC con una clave del servidor): ni la base ni sus respaldos bastan
/// para recuperarlo. Un código nuevo reemplaza a los anteriores del mismo propósito.
/// </summary>
public class AuthCode
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public User? User { get; set; }

    public AuthCodePurpose Purpose { get; set; }

    /// <summary>HMAC-SHA256 en Base64 del código; el código en claro nunca se persiste.</summary>
    public string CodeHash { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }

    /// <summary>Intentos de canje (correctos o no); al llegar al máximo el código deja de servir.</summary>
    public int Attempts { get; set; }

    /// <summary>Momento en que se usó o en que lo reemplazó uno más nuevo: desde ahí ya no vale.</summary>
    public DateTime? UsedAtUtc { get; set; }
}
