using System.Globalization;
using System.Net.Sockets;
using System.Windows;
using PhoneMirror.Localization;
using PhoneMirror.Services;

namespace PhoneMirror;

/// <summary>
/// Ajustes del acceso web. Al guardar se aplica en el momento: encender, apagar o cambiar la
/// contraseña echa a quien estuviera dentro.
/// </summary>
public partial class WebAccessWindow : Window
{
    private readonly Func<WebAccessSettings, Task<IReadOnlyList<string>>> _apply;

    /// <param name="urls">Las direcciones de ahora (vacio = apagado).</param>
    /// <param name="apply">Guarda y aplica; devuelve las direcciones nuevas.</param>
    public WebAccessWindow(WebAccessSettings settings, IReadOnlyList<string> urls, Func<WebAccessSettings, Task<IReadOnlyList<string>>> apply)
    {
        InitializeComponent();
        _apply = apply;
        SourceInitialized += (_, _) => ThemeManager.ApplyToWindow(this);

        EnabledBox.IsChecked = settings.Enabled;
        UserBox.Text = settings.User;
        Password = settings.Password;
        PortBox.Text = settings.Port.ToString(CultureInfo.InvariantCulture);

        EyeButton.ToolTip = Loc.Get("WebShowPassword");
        NewPasswordButton.ToolTip = Loc.Get("WebNewPassword");
        CopyAddressButton.ToolTip = Loc.Get("WebCopyAddress");
        SaveButton.ToolTip = Loc.Get("WebSave");
        CloseButton.ToolTip = Loc.Get("Close");
        ShowUrls(urls);
    }

    private bool PasswordVisible => PasswordText.Visibility == Visibility.Visible;

    private string Password
    {
        get => PasswordVisible ? PasswordText.Text : PasswordBox.Password;
        set => (PasswordText.Text, PasswordBox.Password) = (value, value);
    }

    private void ShowUrls(IReadOnlyList<string> urls)
    {
        AddressText.Text = string.Join(Environment.NewLine, urls);
        AddressCard.Visibility = urls.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnEyeClick(object sender, RoutedEventArgs e)
    {
        Password = Password;   // lo escrito en un cuadro, tambien en el otro
        var show = !PasswordVisible;
        PasswordText.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        PasswordBox.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        EyeButton.Content = show ? "\uED1A" : "\uE7B3";
        EyeButton.ToolTip = Loc.Get(show ? "WebHidePassword" : "WebShowPassword");
    }

    private void OnNewPasswordClick(object sender, RoutedEventArgs e)
    {
        Password = WebAccessSettings.NewPassword();
        if (!PasswordVisible)
            OnEyeClick(sender, e);
    }

    private void OnCopyAddressClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Desktop.Current.SetClipboardText(AddressText.Text.Split(Environment.NewLine)[0]);
            StatusText.Text = Loc.Get("WebAddressCopied");
        }
        catch (Exception)
        {
            StatusText.Text = Loc.Get("ClipboardBusy");
        }
    }

    private async void OnSaveClick(object sender, RoutedEventArgs e) => await SaveAsync();

    internal async Task SaveAsync()
    {
        _ = int.TryParse(PortBox.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var port);
        var settings = new WebAccessSettings(EnabledBox.IsChecked == true, port, UserBox.Text.Trim(), Password);
        if (!settings.IsValid)
        {
            StatusText.Text = Loc.Format("WebInvalid", WebAccessSettings.MinPasswordLength);
            return;
        }

        SaveButton.IsEnabled = false;
        try
        {
            ShowUrls(await _apply(settings));
            StatusText.Text = Loc.Get(settings.Enabled ? "WebOn" : "WebOff");
        }
        catch (SocketException)
        {
            ShowUrls([]);
            StatusText.Text = Loc.Format("WebPortBusy", port);
        }
        catch (Exception ex)
        {
            ShowUrls([]);
            StatusText.Text = Loc.Format("WebFailed", ex.Message);
        }
        finally
        {
            SaveButton.IsEnabled = true;
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
