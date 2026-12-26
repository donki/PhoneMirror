using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PhoneMirror.Services;

/// <summary>
/// Ajustes del acceso web: apagado de fabrica, con usuario y contraseña ya puestos.
/// </summary>
/// <remarks>
/// La contraseña de fabrica se genera en cada equipo la primera vez y no es la misma para todos: el
/// codigo es publico y una contraseña fija la sabria cualquiera que este en la misma red, y con ella se
/// maneja el movil entero. Se guarda cifrada con la cuenta de Windows (DPAPI), porque la ventana la enseña.
/// </remarks>
public sealed record WebAccessSettings(bool Enabled, int Port, string User, string Password)
{
    public const int DefaultPort = 8443;
    public const string DefaultUser = "phone";
    public const int MinPasswordLength = 8;

    // Sin 0/O ni 1/l/I: se lee en una pantalla y se escribe en otra.
    private const string PasswordAlphabet = "abcdefghijkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    internal static string FilePath { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "sOCPhoneMirror", "web.json");

    private sealed record Stored(bool Enabled, int Port, string User, string Password);

    public static string NewPassword() => RandomNumberGenerator.GetString(PasswordAlphabet, 12);

    public bool IsValid => Port is >= 1024 and <= 65000 && User.Trim().Length > 0 && Password.Length >= MinPasswordLength;

    /// <summary>Lo guardado; la primera vez (o si no se puede leer), los de fabrica, que quedan guardados.</summary>
    public static WebAccessSettings Load()
    {
        try
        {
            if (File.Exists(FilePath) && JsonSerializer.Deserialize<Stored>(File.ReadAllText(FilePath)) is { } s)
            {
                var password = Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(s.Password), null, DataProtectionScope.CurrentUser));
                var loaded = new WebAccessSettings(s.Enabled, s.Port, s.User, password);
                if (loaded.IsValid)
                    return loaded;
            }
        }
        catch (Exception ex)
        {
            AppLog.Write($"acceso web: ajustes ilegibles, vuelven los de fabrica ({ex.GetType().Name})");
        }

        var created = new WebAccessSettings(false, DefaultPort, DefaultUser, NewPassword());
        try
        {
            created.Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Sin sitio donde guardar: valen mientras la ventana este abierta.
        }

        return created;
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var secret = Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(Password), null, DataProtectionScope.CurrentUser));
        File.WriteAllText(FilePath, JsonSerializer.Serialize(new Stored(Enabled, Port, User, secret)));
    }
}
