using System.Buffers.Binary;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using PhoneMirror.Localization;
using PhoneMirror.Services;

namespace PhoneMirror.Tests;

/// <summary>
/// El acceso web de verdad (HTTPS en loopback) con un canal de control contra un socket: quien
/// entra, que ve y que le llega al movil.
/// </summary>
public sealed class WebAccessTests : UiTest
{
    private const string Password = "una-clave-larga";
    private readonly TcpListener _phoneListener = new(IPAddress.Loopback, 0);
    private readonly TcpClient _toPhone = new();
    private readonly TcpClient _phone;
    private readonly ControlChannel _control;
    private readonly WebFrames _frames = new();
    private readonly WebMirrorServer _server;
    private readonly HttpClient _http;
    private WebPhone? _shown;

    public WebAccessTests()
    {
        _phoneListener.Start();
        _toPhone.Connect((IPEndPoint)_phoneListener.LocalEndpoint);
        _phone = _phoneListener.AcceptTcpClient();
        _control = new ControlChannel(_toPhone.GetStream());
        _shown = new WebPhone("Móvil de Ana", _control, 1000, 2000);
        _server = new WebMirrorServer(new WebAccessSettings(true, FreePort(), "ana", Password), _frames, () => _shown, IPAddress.Loopback);
        _http = Browser();
    }

    public override void Dispose()
    {
        _http.Dispose();
        _server.DisposeAsync().AsTask().Wait(5000);
        _control.Dispose();
        _toPhone.Dispose();
        _phone.Dispose();
        _phoneListener.Stop();
        base.Dispose();
    }

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return Math.Min(port, 64_000);
    }

    private HttpClient Browser() => new(new HttpClientHandler
    {
        ServerCertificateCustomValidationCallback = (_, c, _, _) => c!.Subject == "CN=sOC Phone Mirror",
    })
    { BaseAddress = new Uri($"https://127.0.0.1:{_server.Port}"), Timeout = TimeSpan.FromSeconds(20) };

    private static Task<HttpResponseMessage> Post(HttpClient http, string path, string json, bool ours = true)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        if (ours)
            request.Headers.Add("X-Phone-Mirror", "1");
        return http.SendAsync(request);
    }

    private Task<HttpResponseMessage> Login(string user = "ana", string password = Password) =>
        Post(_http, "/login", $$"""{"user":"{{user}}","password":"{{password}}"}""");

    private async Task<byte[]> PhoneGets(int count)
    {
        var buffer = new byte[count];
        using var limit = new CancellationTokenSource(5000);
        await _phone.GetStream().ReadExactlyAsync(buffer, limit.Token);
        return buffer;
    }

    private static VideoFrame Red(int width, int height)
    {
        var pixels = new byte[width * height * 4];
        for (var i = 0; i < pixels.Length; i += 4)
            (pixels[i + 2], pixels[i + 3]) = (255, 255);
        return new VideoFrame(width, height, pixels);
    }

    // ------------------------------------------------------------------ entrar

    [Fact]
    public async Task SinEntrar_SoloHayPaginaDeEntrada()
    {
        var page = await _http.GetStringAsync("/");
        Assert.Contains("id=\"password\"", page);
        Assert.DoesNotContain("{{", page);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _http.GetAsync("/frame?after=0")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post(_http, "/input", "[]")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync("/otra")).StatusCode);
        foreach (var file in new[] { "/web.css", "/login.js", "/mirror.js", "/logo.png" })
            Assert.True((await _http.GetByteArrayAsync(file)).Length > 100, file);
    }

    [Fact]
    public async Task Entrar_YSalir()
    {
        var login = await Login();
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var cookie = login.Headers.GetValues("Set-Cookie").Single();
        Assert.Contains("HttpOnly", cookie);
        Assert.Contains("Secure", cookie);
        Assert.Contains("SameSite=Strict", cookie);
        var page = await _http.GetStringAsync("/");
        Assert.Contains("id=\"screen\"", page);
        Assert.DoesNotContain("{{", page);

        Assert.Equal(HttpStatusCode.OK, (await Post(_http, "/logout", "")).StatusCode);
        Assert.Contains("id=\"password\"", await _http.GetStringAsync("/"));
    }

    [Theory]
    [InlineData("ana", "otra-clave-larga")]
    [InlineData("eva", Password)]
    [InlineData("", "")]
    public async Task UsuarioOContraseñaMal_NoEntra(string user, string password)
    {
        var answer = await Login(user, password);
        Assert.Equal(HttpStatusCode.Unauthorized, answer.StatusCode);
        Assert.False(answer.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task CincoFallos_BloqueanUnRato_AunqueLaSiguienteSeaBuena()
    {
        for (var i = 0; i < 4; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await Login(password: "mala")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post(_http, "/login", "esto no es json")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Login()).StatusCode);
    }

    [Fact]
    public async Task OtraWeb_NoPuedeEntrarNiMandar()
    {
        Assert.NotEqual(HttpStatusCode.OK, (await Post(_http, "/login", $$"""{"user":"ana","password":"{{Password}}"}""", ours: false)).StatusCode);
        await Login();
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await Post(_http, "/input", "[]", ours: false)).StatusCode);
    }

    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("192.168.1.20", true)]
    [InlineData("10.1.2.3", true)]
    [InlineData("172.16.0.1", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("8.8.8.8", false)]
    [InlineData("::ffff:192.168.1.20", true)]
    [InlineData("::ffff:8.8.8.8", false)]
    [InlineData("fe80::1", true)]
    [InlineData("2001:4860:4860::8888", false)]
    public void SoloRedLocal(string address, bool local) => Assert.Equal(local, WebMirrorServer.IsLocal(IPAddress.Parse(address)));

    [Theory]
    [InlineData("basura\r\n\r\n")]
    [InlineData("GET / HTTP/1.1\r\nsin dos puntos\r\n\r\n")]
    [InlineData("POST /login HTTP/1.1\r\nContent-Length: 99999999\r\n\r\n")]
    [InlineData("POST /login HTTP/1.1\r\nTransfer-Encoding: chunked\r\n\r\n")]
    public async Task PeticionesRotas_400(string raw)
    {
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, _server.Port);
        await using var ssl = new SslStream(tcp.GetStream(), false, (_, _, _, _) => true);
        await ssl.AuthenticateAsClientAsync("localhost");
        await ssl.WriteAsync(Encoding.ASCII.GetBytes(raw));
        using var reader = new StreamReader(ssl);
        Assert.StartsWith("HTTP/1.1 400", await reader.ReadLineAsync());
    }

    // ------------------------------------------------------------------ pantalla

    [Fact]
    public async Task Pantalla_LlegaEnJpeg_YElSiguienteEsperaAQueLoHaya()
    {
        await Login();
        _frames.Submit(Red(32, 64));
        var first = await _http.GetAsync("/frame?after=0");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal("Móvil de Ana", Uri.UnescapeDataString(first.Headers.GetValues("X-Phone").Single()));
        using (var image = new Bitmap(await first.Content.ReadAsStreamAsync()))
        {
            Assert.Equal((32, 64), (image.Width, image.Height));
            var c = image.GetPixel(16, 32);
            Assert.True(c is { R: > 240, G: < 20, B: < 20 }, c.ToString());
        }

        var version = first.Headers.GetValues("X-Version").Single();
        var next = _http.GetAsync("/frame?after=" + version);
        await Task.Delay(300);
        Assert.False(next.IsCompleted);
        _frames.Submit(Red(64, 32));
        using var turned = new Bitmap(await (await next).Content.ReadAsStreamAsync());
        Assert.Equal(64, turned.Width);
    }

    [Fact]
    public async Task SinMovil_LoDice_YNoAceptaOrdenes()
    {
        await Login();
        _frames.Submit(Red(8, 8));
        _frames.Clear();
        _shown = null;
        var answer = await _http.GetAsync("/frame?after=1");
        Assert.Equal(HttpStatusCode.NoContent, answer.StatusCode);
        Assert.Equal("", string.Concat(answer.Headers.TryGetValues("X-Phone", out var v) ? v : []));
        Assert.Equal(HttpStatusCode.Conflict, (await Post(_http, "/input", """[{"t":"key","k":"home"}]""")).StatusCode);
    }

    // ------------------------------------------------------------------ ordenes

    [Fact]
    public async Task Toque_CaeEnSuSitio()
    {
        await Login();
        var answer = await Post(_http, "/input", """[{"t":"down","x":0.5,"y":0.25},{"t":"move","x":0.6,"y":0.25},{"t":"up","x":2,"y":-1}]""");
        Assert.True(answer.IsSuccessStatusCode);
        var m = await PhoneGets(96);
        Assert.Equal((2, 0), (m[0], m[1]));
        Assert.Equal(500, BinaryPrimitives.ReadInt32BigEndian(m.AsSpan(10)));
        Assert.Equal(500, BinaryPrimitives.ReadInt32BigEndian(m.AsSpan(14)));
        Assert.Equal(2, m[33]);
        Assert.Equal(600, BinaryPrimitives.ReadInt32BigEndian(m.AsSpan(42)));
        Assert.Equal(1, m[65]);
        Assert.Equal(999, BinaryPrimitives.ReadInt32BigEndian(m.AsSpan(74)));   // no se sale de la pantalla
        Assert.Equal(0, BinaryPrimitives.ReadInt32BigEndian(m.AsSpan(78)));
    }

    [Theory]
    [InlineData("""{"t":"key","k":"back"}""", 4)]
    [InlineData("""{"t":"key","k":"home"}""", 0)]
    [InlineData("""{"t":"key","k":"recents"}""", 0)]
    [InlineData("""{"t":"key","k":"notifications"}""", 5)]
    [InlineData("""{"t":"key","k":"rotate"}""", 11)]
    [InlineData("""{"t":"key","k":"volup"}""", 0)]
    [InlineData("""{"t":"key","k":"voldown"}""", 0)]
    [InlineData("""{"t":"key","k":"enter"}""", 0)]
    [InlineData("""{"t":"key","k":"backspace"}""", 0)]
    [InlineData("""{"t":"key","k":"delete"}""", 0)]
    [InlineData("""{"t":"key","k":"tab"}""", 0)]
    [InlineData("""{"t":"key","k":"escape"}""", 0)]
    [InlineData("""{"t":"key","k":"left"}""", 0)]
    [InlineData("""{"t":"key","k":"right"}""", 0)]
    [InlineData("""{"t":"key","k":"up"}""", 0)]
    [InlineData("""{"t":"key","k":"down"}""", 0)]
    [InlineData("""{"t":"wheel","x":0.5,"y":0.5,"d":-1}""", 3)]
    [InlineData("""{"t":"text","s":"hola"}""", 1)]
    [InlineData("""{"t":"text","s":"año"}""", 9)]   // con acentos se pega
    public async Task CadaOrden_SuMensaje(string order, int type)
    {
        await Login();
        Assert.True((await Post(_http, "/input", $"[{order}]")).IsSuccessStatusCode);
        Assert.Equal(type, (await PhoneGets(1))[0]);
    }

    [Theory]
    [InlineData("no es json")]
    [InlineData("{}")]
    [InlineData("""[{"t":"otra"}]""")]
    [InlineData("""[{"t":"key","k":"otra"}]""")]
    [InlineData("""[{"t":"down","x":"a","y":0}]""")]
    [InlineData("""[{"t":"text","s":""}]""")]
    public async Task OrdenesRotas_400(string body)
    {
        await Login();
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(_http, "/input", body)).StatusCode);
    }

    // ------------------------------------------------------------------ ajustes

    [Fact]
    public void DeFabrica_Apagado_ConContraseñaPropia_YGuardadaCifrada()
    {
        var first = WebAccessSettings.Load();
        Assert.False(first.Enabled);
        Assert.Equal("phone", first.User);
        Assert.Equal(12, first.Password.Length);
        Assert.Equal(first, WebAccessSettings.Load());
        Assert.DoesNotContain(first.Password, File.ReadAllText(WebAccessSettings.FilePath));
        Assert.NotEqual(first.Password, WebAccessSettings.NewPassword());

        File.WriteAllText(WebAccessSettings.FilePath, "{ roto");
        Assert.False(WebAccessSettings.Load().Enabled);
    }

    [Fact]
    public void ElCertificado_SeReutiliza_YSiSeEstropeaSeHaceOtro()
    {
        using var a = WebCertificate.LoadOrCreate();
        using var b = WebCertificate.LoadOrCreate();
        Assert.Equal(a.Thumbprint, b.Thumbprint);
        File.WriteAllText(WebCertificate.FilePath, "roto");
        using var c = WebCertificate.LoadOrCreate();
        Assert.NotEqual(a.Thumbprint, c.Thumbprint);
    }

    [Fact]
    public async Task PuertoOcupado_PruebaElSiguiente()
    {
        await using var other = new WebMirrorServer(new WebAccessSettings(true, _server.Port, "a", Password), new WebFrames(), () => null, IPAddress.Loopback);
        Assert.True(other.Port > _server.Port);
        Assert.All(other.Urls(), u => Assert.EndsWith($":{other.Port}", u));
    }

    /// <summary>Todo lo que piden las paginas existe en los dos idiomas y los botones que tocan los guiones estan.</summary>
    [Fact]
    public void Paginas_TextosEIdentificadoresExisten()
    {
        static string Read(string name)
        {
            using var s = typeof(WebMirrorServer).Assembly.GetManifestResourceStream("Web/" + name)!;
            return new StreamReader(s).ReadToEnd();
        }

        foreach (var name in new[] { "login", "mirror" })
        {
            var html = Read(name + ".html");
            foreach (Match m in Regex.Matches(html, @"\{\{(\w+)\}\}"))
                Assert.True(m.Groups[1].Value == "Lang" || Loc.Get(m.Groups[1].Value) != m.Groups[1].Value, m.Value);
            foreach (Match m in Regex.Matches(Read(name + ".js"), @"\$\('(\w+)'\)"))
                Assert.Contains($"id=\"{m.Groups[1].Value}\"", html);
            Assert.DoesNotContain("style=", html);
            Assert.DoesNotContain("onclick", html);
        }
    }

    // ------------------------------------------------------------------ ventanas

    [Fact]
    public void Ventana_EnciendeYApaga_YSeVeElMovil()
    {
        Ui.Run(() =>
        {
            var w = new MainWindow();
            w.Show();
            Ui.WaitFor(() => Ui.Field<object?>(w, "_session") is not null);
            Assert.Null(Ui.Field<object?>(w, "_web"));   // de fabrica, apagado
            var port = FreePort();
            Ui.Expect<WebAccessWindow>(d =>
            {
                Ui.Find<ToggleButton>(d, "EnabledBox").IsChecked = true;
                Ui.Find<TextBox>(d, "PortBox").Text = "80";
                Ui.Click(Ui.Find<Button>(d, "SaveButton"));
                Assert.Equal(Loc.Format("WebInvalid", 8), Ui.Find<TextBlock>(d, "StatusText").Text);

                Ui.Click(Ui.Find<Button>(d, "NewPasswordButton"));
                var password = Ui.Find<TextBox>(d, "PasswordText");
                Assert.Equal(Visibility.Visible, password.Visibility);
                password.Text = Password;
                Ui.Click(Ui.Find<Button>(d, "EyeButton"));
                Assert.Equal(Password, Ui.Find<PasswordBox>(d, "PasswordBox").Password);
                Ui.Find<TextBox>(d, "PortBox").Text = port.ToString();
                Ui.Click(Ui.Find<Button>(d, "SaveButton"));
                Ui.WaitFor(() => Ui.Find<TextBlock>(d, "StatusText").Text == Loc.Get("WebOn"));
                Assert.Contains("https://", Ui.Find<TextBox>(d, "AddressText").Text);
                Ui.Click(Ui.Find<Button>(d, "CopyAddressButton"));
                Assert.StartsWith("https://", Fake.Clipboard);
                Ui.Click(Ui.Find<Button>(d, "CloseButton"));
            });
            Ui.Click(Ui.Find<ButtonBase>(w, "WebButton"));
            Assert.NotNull(Ui.Field<object?>(w, "_web"));
            Assert.Equal("Pixel de prueba", ((WebPhone)Ui.Call(w, "WebPhoneNow")!).Name);

            Fake.Server.Session(64, 64);
            Fake.Server.Packet(H264Sample.Config(64, 64), config: true);
            Fake.Server.Packet(H264Sample.Frame(64, 64, 81, 90, 240, 0));
            Fake.Server.Packet(H264Sample.Frame(64, 64, 81, 90, 240, 1), pts: 16_000);
            var frame = Ui.Field<WebFrames>(w, "_webFrames").NextAsync(0, TimeSpan.FromSeconds(10), default);
            Ui.WaitFor(() => frame.IsCompleted);
            Assert.NotNull(frame.Result);

            var off = w.ApplyWebAsync(WebAccessSettings.Load() with { Enabled = false });
            Ui.WaitFor(() => off.IsCompleted);
            Assert.Empty(off.Result);
            Assert.Null(Ui.Field<object?>(w, "_web"));
        });
    }

    [Fact]
    public void SiEstabaEncendido_ArrancaConLaVentana()
    {
        new WebAccessSettings(true, FreePort(), "ana", Password).Save();
        Ui.Run(() =>
        {
            var w = new MainWindow();
            w.Show();
            Ui.WaitFor(() => Ui.Field<object?>(w, "_web") is not null);
            Assert.Equal(Loc.Get("WebTooltipOn"), Ui.Find<ButtonBase>(w, "WebButton").ToolTip);
        });
    }
}
