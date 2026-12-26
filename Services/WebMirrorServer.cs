using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using PhoneMirror.Localization;

namespace PhoneMirror.Services;

/// <summary>
/// El acceso web: una pagina para ver y manejar desde un navegador de la misma red el movil que
/// enseña esta ventana. Solo existe mientras esta encendido.
/// </summary>
/// <remarks>
/// <para>Es un servidor HTTPS pequeño sobre un socket: el de Windows (http.sys) pide permisos de
/// administrador para escuchar en la red y el de ASP.NET engordaria la aplicacion entera.</para>
/// <para><b>Que lo protege.</b> Cifrado (<see cref="WebCertificate"/>); usuario y contraseña; cinco fallos
/// seguidos desde una direccion la dejan fuera un minuto; solo contesta a direcciones de red local; la sesion es
/// una cookie que la pagina no puede leer y que no viaja desde otras webs; y las ordenes llevan
/// ademas una cabecera propia.</para>
/// </remarks>
public sealed class WebMirrorServer : IAsyncDisposable
{
    private const int MaxHeaderBytes = 16 * 1024;
    private const int MaxBodyBytes = 64 * 1024;
    private const int MaxConnections = 64;
    private const int MaxFailures = 5;
    private const int PortsToTry = 10;
    private const string CookieName = "pm_session";
    private static readonly TimeSpan SessionLife = TimeSpan.FromHours(12);
    private static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(60);

    internal static TimeSpan LockTime { get; set; } = TimeSpan.FromMinutes(1);
    internal static TimeSpan FrameWait { get; set; } = TimeSpan.FromSeconds(15);

    private readonly WebAccessSettings _settings;
    private readonly WebFrames _frames;
    private readonly Func<WebPhone?> _phone;
    private readonly X509Certificate2 _certificate;
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _slots = new(MaxConnections, MaxConnections);
    private readonly ConcurrentDictionary<string, DateTime> _sessions = new();
    private readonly ConcurrentDictionary<IPAddress, (int Count, DateTime Until)> _failures = new();
    private readonly SemaphoreSlim _input = new(1, 1);
    private readonly Task _accepting;

    /// <summary>Empieza a escuchar. Si el puerto esta ocupado (otra ventana), prueba los siguientes.</summary>
    /// <exception cref="SocketException">No hay ningun puerto libre de los probados.</exception>
    public WebMirrorServer(WebAccessSettings settings, WebFrames frames, Func<WebPhone?> phone, IPAddress? address = null)
    {
        _settings = settings;
        _frames = frames;
        _phone = phone;
        _listener = Listen(address ?? IPAddress.Any, settings.Port);
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        try
        {
            _certificate = WebCertificate.LoadOrCreate();
        }
        catch
        {
            _listener.Stop();
            throw;
        }

        _accepting = Task.Run(AcceptAsync);
    }

    public int Port { get; }

    private static TcpListener Listen(IPAddress address, int port)
    {
        for (var i = 0; ; i++)
        {
            var listener = new TcpListener(address, port + i) { ExclusiveAddressUse = true };
            try
            {
                listener.Start();
                return listener;
            }
            catch (SocketException) when (i < PortsToTry - 1)
            {
                listener.Stop();
            }
        }
    }

    /// <summary>Las direcciones para escribir en el navegador, primero las de la red con salida.</summary>
    public IReadOnlyList<string> Urls() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
        .Select(n => n.GetIPProperties())
        .OrderByDescending(p => p.GatewayAddresses.Count > 0)
        .SelectMany(p => p.UnicastAddresses)
        .Select(a => a.Address)
        .Where(a => a.AddressFamily == AddressFamily.InterNetwork && IsLocal(a))
        .Distinct()
        .Select(a => $"https://{a}:{Port}")
        .DefaultIfEmpty($"https://localhost:{Port}")
        .ToList();

    /// <summary>De este equipo o de una red privada: lo que venga de internet no se contesta.</summary>
    internal static bool IsLocal(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address))
            return true;
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
            return address.IsIPv6LinkLocal || address.IsIPv6UniqueLocal;
        var b = address.GetAddressBytes();
        return b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254);
    }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
            catch (SocketException)
            {
                continue;   // el que llamaba ya ha colgado
            }

            if (!IsLocal(((IPEndPoint)client.Client.RemoteEndPoint!).Address) || !_slots.Wait(0))
            {
                client.Dispose();
                continue;
            }

            _ = Task.Run(async () =>
            {
                try
                {
                    await ServeAsync(client).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is IOException or OperationCanceledException or AuthenticationException or ObjectDisposedException or SocketException)
                {
                    // El navegador se ha ido, o aun no se fia del certificado.
                }
                catch (Exception ex)
                {
                    AppLog.Write($"acceso web: {ex}");
                }
                finally
                {
                    client.Dispose();
                    _slots.Release();
                }
            });
        }
    }

    // =====================================================================
    //  HTTP
    // =====================================================================

    private sealed record Request(string Method, string Path, string Query, Dictionary<string, string> Headers, byte[] Body);

    private async Task ServeAsync(TcpClient client)
    {
        client.NoDelay = true;
        var from = ((IPEndPoint)client.Client.RemoteEndPoint!).Address;
        await using var stream = new SslStream(client.GetStream());
        using (var limit = Limit(TimeSpan.FromSeconds(10)))
        {
            await stream.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
            {
                ServerCertificate = _certificate,
                EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
            }, limit.Token).ConfigureAwait(false);
        }

        var reader = new BufferedStream(stream, 8192);
        while (true)
        {
            Request? request;
            try
            {
                using var limit = Limit(IdleTimeout);
                request = await ReadAsync(reader, limit.Token).ConfigureAwait(false);
            }
            catch (FormatException)
            {
                await ReplyAsync(stream, 400, "text/plain", []).ConfigureAwait(false);
                return;
            }

            if (request is null)
                return;
            await HandleAsync(stream, request, from).ConfigureAwait(false);
        }
    }

    private CancellationTokenSource Limit(TimeSpan time)
    {
        var limit = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        limit.CancelAfter(time);
        return limit;
    }

    private static async Task<Request?> ReadAsync(Stream reader, CancellationToken token)
    {
        var bytes = new List<byte>(1024);
        var one = new byte[1];
        while (true)
        {
            if (await reader.ReadAsync(one, token).ConfigureAwait(false) == 0)
                return null;
            bytes.Add(one[0]);
            if (bytes.Count > MaxHeaderBytes)
                throw new FormatException("headers");
            if (bytes.Count >= 4 && bytes[^1] == '\n' && bytes[^2] == '\r' && bytes[^3] == '\n' && bytes[^4] == '\r')
                break;
        }

        var lines = Encoding.ASCII.GetString([.. bytes]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        var first = lines.Length > 0 ? lines[0].Split(' ') : [];
        if (first.Length != 3 || !first[1].StartsWith('/'))
            throw new FormatException("request line");

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines.Skip(1))
        {
            var colon = line.IndexOf(':');
            if (colon <= 0)
                throw new FormatException("header");
            headers[line[..colon].Trim()] = line[(colon + 1)..].Trim();
        }

        // Sin Content-Length no hay cuerpo; troceado no se admite (los navegadores no lo mandan asi).
        if (headers.ContainsKey("Transfer-Encoding"))
            throw new FormatException("transfer");
        var length = 0;
        if (headers.TryGetValue("Content-Length", out var text)
            && (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out length) || length > MaxBodyBytes))
            throw new FormatException("length");
        var body = new byte[length];
        await reader.ReadExactlyAsync(body, token).ConfigureAwait(false);

        var question = first[1].IndexOf('?');
        return question < 0
            ? new Request(first[0], first[1], string.Empty, headers, body)
            : new Request(first[0], first[1][..question], first[1][(question + 1)..], headers, body);
    }

    private async Task ReplyAsync(Stream stream, int status, string type, byte[] body, params string[] extra)
    {
        var head = new StringBuilder()
            .Append(CultureInfo.InvariantCulture, $"HTTP/1.1 {status} {(HttpStatusCode)status}\r\n")
            .Append(CultureInfo.InvariantCulture, $"Content-Type: {type}\r\nContent-Length: {body.Length}\r\n")
            .Append("Cache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY\r\nReferrer-Policy: no-referrer\r\n")
            .Append("Content-Security-Policy: default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self' blob:; connect-src 'self'; form-action 'none'; frame-ancestors 'none'; base-uri 'none'\r\n");
        foreach (var line in extra)
            head.Append(line).Append("\r\n");
        head.Append("\r\n");
        using var limit = Limit(TimeSpan.FromSeconds(30));
        await stream.WriteAsync((byte[])[.. Encoding.ASCII.GetBytes(head.ToString()), .. body], limit.Token).ConfigureAwait(false);
        await stream.FlushAsync(limit.Token).ConfigureAwait(false);
    }

    private Task JsonAsync(Stream stream, int status, object value, params string[] extra) =>
        ReplyAsync(stream, status, "application/json; charset=utf-8", JsonSerializer.SerializeToUtf8Bytes(value), extra);

    // =====================================================================
    //  Que se contesta
    // =====================================================================

    private async Task HandleAsync(Stream stream, Request request, IPAddress from)
    {
        var token = SessionOf(request);
        switch (request.Method, request.Path)
        {
            case ("GET", "/"):
                await ReplyAsync(stream, 200, "text/html; charset=utf-8", Page(token is null ? "login.html" : "mirror.html")).ConfigureAwait(false);
                return;
            case ("GET", "/web.css"):
                await ReplyAsync(stream, 200, "text/css; charset=utf-8", Resource("web.css")).ConfigureAwait(false);
                return;
            case ("GET", "/login.js" or "/mirror.js"):
                await ReplyAsync(stream, 200, "text/javascript; charset=utf-8", Resource(request.Path[1..])).ConfigureAwait(false);
                return;
            case ("GET", "/logo.png"):
                await ReplyAsync(stream, 200, "image/png", Resource("logo.png")).ConfigureAwait(false);
                return;
            case ("POST", "/login") when Ours(request):
                await LoginAsync(stream, request, from).ConfigureAwait(false);
                return;
        }

        if (request.Path is not ("/frame" or "/input" or "/logout"))
        {
            await ReplyAsync(stream, 404, "text/plain", []).ConfigureAwait(false);
            return;
        }

        if (token is null)
        {
            await ReplyAsync(stream, 401, "text/plain", []).ConfigureAwait(false);
            return;
        }

        if (request is { Method: "GET", Path: "/frame" })
            await FrameAsync(stream, request).ConfigureAwait(false);
        else if (request is { Method: "POST", Path: "/input" } && Ours(request))
            await InputAsync(stream, request).ConfigureAwait(false);
        else if (request is { Method: "POST", Path: "/logout" } && Ours(request))
        {
            _sessions.TryRemove(token, out _);
            await JsonAsync(stream, 200, new { ok = true }, $"Set-Cookie: {CookieName}=; Path=/; Max-Age=0; Secure; HttpOnly; SameSite=Strict").ConfigureAwait(false);
        }
        else
            await ReplyAsync(stream, 405, "text/plain", []).ConfigureAwait(false);
    }

    /// <summary>La manda nuestra pagina: otra web no puede poner esta cabecera.</summary>
    private static bool Ours(Request request) => request.Headers.ContainsKey("X-Phone-Mirror");

    private string? SessionOf(Request request)
    {
        if (!request.Headers.TryGetValue("Cookie", out var cookies))
            return null;
        foreach (var cookie in cookies.Split(';', StringSplitOptions.TrimEntries))
        {
            if (!cookie.StartsWith(CookieName + "=", StringComparison.Ordinal))
                continue;
            var token = cookie[(CookieName.Length + 1)..];
            if (_sessions.TryGetValue(token, out var until) && until > DateTime.UtcNow)
                return token;
            _sessions.TryRemove(token, out _);
        }

        return null;
    }

    private async Task LoginAsync(Stream stream, Request request, IPAddress from)
    {
        if (_failures.TryGetValue(from, out var failed) && failed.Count >= MaxFailures)
        {
            if (failed.Until > DateTime.UtcNow)
            {
                await JsonAsync(stream, 429, new { error = Loc.Get("WebLocked") }).ConfigureAwait(false);
                return;
            }

            _failures.TryRemove(from, out _);
        }

        string user = string.Empty, password = string.Empty;
        try
        {
            using var json = JsonDocument.Parse(request.Body);
            user = json.RootElement.GetProperty("user").GetString() ?? string.Empty;
            password = json.RootElement.GetProperty("password").GetString() ?? string.Empty;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            // Sin datos validos: cuenta como un fallo mas.
        }

        // Las dos cosas siempre y en tiempo fijo: por lo que tarda no se sabe cual falla.
        if (!(Same(user.Trim(), _settings.User.Trim()) & Same(password, _settings.Password)))
        {
            _failures.AddOrUpdate(from, _ => (1, DateTime.UtcNow + LockTime), (_, f) => (f.Count + 1, DateTime.UtcNow + LockTime));
            AppLog.Write($"acceso web: entrada fallida desde {from}");
            await JsonAsync(stream, 401, new { error = Loc.Get("WebBadLogin") }).ConfigureAwait(false);
            return;
        }

        _failures.TryRemove(from, out _);
        foreach (var old in _sessions.Where(s => s.Value <= DateTime.UtcNow))
            _sessions.TryRemove(old.Key, out _);
        var token = RandomNumberGenerator.GetHexString(64, lowercase: true);
        _sessions[token] = DateTime.UtcNow + SessionLife;
        AppLog.Write($"acceso web: entrada desde {from}");
        await JsonAsync(stream, 200, new { ok = true },
            $"Set-Cookie: {CookieName}={token}; Path=/; Max-Age={(int)SessionLife.TotalSeconds}; Secure; HttpOnly; SameSite=Strict").ConfigureAwait(false);
    }

    private static bool Same(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(a)), SHA256.HashData(Encoding.UTF8.GetBytes(b)));

    /// <summary>El cuadro siguiente al que ya tiene el navegador; 204 = nada nuevo (y si hay movil, en la cabecera).</summary>
    private async Task FrameAsync(Stream stream, Request request)
    {
        long.TryParse(request.Query.StartsWith("after=", StringComparison.Ordinal) ? request.Query[6..] : "0",
            NumberStyles.None, CultureInfo.InvariantCulture, out var after);
        var phone = _phone();
        // Sin movil se contesta pronto, para que la pagina lo diga.
        var frame = await _frames.NextAsync(after, phone is null ? TimeSpan.FromSeconds(1) : FrameWait, _stop.Token).ConfigureAwait(false);
        phone = _phone();
        var name = $"X-Phone: {(phone is null ? string.Empty : Uri.EscapeDataString(phone.Name))}";
        if (frame is null || phone is null)
            await ReplyAsync(stream, 204, "image/jpeg", [], name).ConfigureAwait(false);
        else
            await ReplyAsync(stream, 200, "image/jpeg", frame.Jpeg, name, $"X-Version: {frame.Version}").ConfigureAwait(false);
    }

    private async Task InputAsync(Stream stream, Request request)
    {
        if (_phone() is not { Width: > 0 } phone)
        {
            await JsonAsync(stream, 409, new { error = Loc.Get("WebNoPhone") }).ConfigureAwait(false);
            return;
        }

        try
        {
            using var json = JsonDocument.Parse(request.Body);
            await _input.WaitAsync(_stop.Token).ConfigureAwait(false);
            try
            {
                await WebInput.ApplyAsync(phone, json.RootElement).ConfigureAwait(false);
            }
            finally
            {
                _input.Release();
            }
        }
        catch (Exception ex) when (ex is JsonException or FormatException)
        {
            await ReplyAsync(stream, 400, "text/plain", []).ConfigureAwait(false);
            return;
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            // El movil se ha desconectado a mitad.
            await JsonAsync(stream, 409, new { error = Loc.Get("WebNoPhone") }).ConfigureAwait(false);
            return;
        }

        await JsonAsync(stream, 200, new { ok = true }).ConfigureAwait(false);
    }

    // =====================================================================
    //  Paginas
    // =====================================================================

    private static byte[] Resource(string name)
    {
        using var source = typeof(WebMirrorServer).Assembly.GetManifestResourceStream("Web/" + name)!;
        using var copy = new MemoryStream();
        source.CopyTo(copy);
        return copy.ToArray();
    }

    /// <summary>La pagina con sus textos en el idioma de la aplicacion ({{Clave}}).</summary>
    internal static byte[] Page(string name)
    {
        var html = Encoding.UTF8.GetString(Resource(name));
        html = System.Text.RegularExpressions.Regex.Replace(html, @"\{\{(\w+)\}\}", m =>
            m.Groups[1].Value == "Lang" ? Loc.Language : WebUtility.HtmlEncode(Loc.Get(m.Groups[1].Value)));
        return Encoding.UTF8.GetBytes(html);
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        _listener.Stop();
        await _accepting.ConfigureAwait(false);
        _sessions.Clear();
        _certificate.Dispose();
    }
}
