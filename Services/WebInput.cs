using System.Text.Json;

namespace PhoneMirror.Services;

/// <summary>El movil que se esta viendo: su canal de control y el tamaño del video.</summary>
public sealed record WebPhone(string Name, ControlChannel Control, int Width, int Height);

/// <summary>
/// Lo que manda el navegador (toques, rueda, teclas y texto), traducido al canal de control. Las posiciones llegan
/// de 0 a 1 sobre la imagen, y asi valen tenga el tamaño que tenga y aunque el movil gire.
/// </summary>
public static class WebInput
{
    public const int MaxEvents = 200;
    public const int MaxText = 5000;

    public static async Task ApplyAsync(WebPhone phone, JsonElement events)
    {
        if (events.ValueKind != JsonValueKind.Array || events.GetArrayLength() > MaxEvents)
            throw new FormatException("events");

        foreach (var e in events.EnumerateArray())
            await ApplyOneAsync(phone, e).ConfigureAwait(false);
    }

    private static async Task ApplyOneAsync(WebPhone phone, JsonElement e)
    {
        var control = phone.Control;
        switch (Text(e, "t"))
        {
            case "down":
                await Touch(ControlChannel.ActionDown, 1f, ControlChannel.ButtonPrimary, ControlChannel.ButtonPrimary).ConfigureAwait(false);
                break;
            case "move":
                await Touch(ControlChannel.ActionMove, 1f, 0, ControlChannel.ButtonPrimary).ConfigureAwait(false);
                break;
            case "up":
                await Touch(ControlChannel.ActionUp, 0f, ControlChannel.ButtonPrimary, 0).ConfigureAwait(false);
                break;
            case "wheel":
                await control.ScrollAsync(X(), Y(), phone.Width, phone.Height, 0f, (float)Math.Clamp(Number(e, "d"), -1, 1), 0).ConfigureAwait(false);
                break;
            case "key":
                await KeyAsync(control, Text(e, "k")).ConfigureAwait(false);
                break;
            case "text":
                await TextAsync(control, Text(e, "s")).ConfigureAwait(false);
                break;
            default:
                throw new FormatException("type");
        }

        int X() => Position(Number(e, "x"), phone.Width);
        int Y() => Position(Number(e, "y"), phone.Height);
        Task Touch(int action, float pressure, int button, int buttons) =>
            control.TouchAsync(action, ControlChannel.MousePointerId, X(), Y(), phone.Width, phone.Height, pressure, button, buttons);
    }

    internal static int Position(double fraction, int size) => (int)Math.Clamp(fraction * size, 0, Math.Max(0, size - 1));

    private static Task KeyAsync(ControlChannel control, string key) => key switch
    {
        "back" => control.BackOrScreenOnAsync(),
        "home" => control.PressKeyAsync(AndroidKeys.Home),
        "recents" => control.PressKeyAsync(AndroidKeys.AppSwitch),
        "notifications" => control.ExpandNotificationPanelAsync(),
        "rotate" => control.RotateDeviceAsync(),
        "volup" => control.PressKeyAsync(AndroidKeys.VolumeUp),
        "voldown" => control.PressKeyAsync(AndroidKeys.VolumeDown),
        "enter" => control.PressKeyAsync(AndroidKeys.Enter),
        "backspace" => control.PressKeyAsync(AndroidKeys.Del),
        "delete" => control.PressKeyAsync(AndroidKeys.ForwardDel),
        "tab" => control.PressKeyAsync(AndroidKeys.Tab),
        "escape" => control.PressKeyAsync(AndroidKeys.Escape),
        "left" => control.PressKeyAsync(AndroidKeys.DpadLeft),
        "right" => control.PressKeyAsync(AndroidKeys.DpadRight),
        "up" => control.PressKeyAsync(AndroidKeys.DpadUp),
        "down" => control.PressKeyAsync(AndroidKeys.DpadDown),
        _ => throw new FormatException("key"),
    };

    /// <summary>
    /// Lo corto y sin acentos se teclea; lo demas se pega: el movil no sabe teclear cualquier letra y tiene
    /// un tope de 300 bytes por mensaje.
    /// </summary>
    private static Task TextAsync(ControlChannel control, string text)
    {
        if (text.Length is 0 or > MaxText)
            throw new FormatException("text");
        return text.Length <= 300 && text.All(c => c is >= ' ' and <= '~')
            ? control.TextAsync(text)
            : control.SetClipboardAsync(text, paste: true);
    }

    private static string Text(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : string.Empty;

    private static double Number(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var n) && double.IsFinite(n) ? n : throw new FormatException(name);
}
