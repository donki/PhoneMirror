using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using PhoneMirror.Media;

namespace PhoneMirror.Services;

/// <summary>Un cuadro listo para pintar: BGRA de 32 bits, ancho × alto × 4 bytes.</summary>
public sealed record VideoFrame(int Width, int Height, byte[] Pixels);

/// <summary>
/// Una sesion de espejo: el servidor de scrcpy corriendo en el movil, el video llegando por un
/// socket y el canal de control por otro.
/// </summary>
/// <remarks>
/// <para><b>Como arranca.</b> Se empuja <c>scrcpy-server</c> a <c>/data/local/tmp</c>, se redirige
/// un puerto local al socket abstracto <c>scrcpy_&lt;scid&gt;</c> y se lanza el servidor por
/// <c>app_process</c> en modo <c>tunnel_forward</c>: el servidor escucha y nosotros conectamos dos
/// veces, primero el video y despues el control (el audio va desactivado). El primer byte del
/// video es un byte de relleno que solo sirve para detectar que la conexion es de verdad.</para>
///
/// <para><b>Que llega por el video.</b> 64 bytes con el nombre del movil, 4 bytes con el codec y a
/// partir de ahi paquetes con cabecera de 12 bytes: o «sesion» (nuevo tamaño de video, al girar) o
/// «medio» (PTS y flags + tamaño + datos H.264). Los paquetes de configuracion (SPS/PPS) se pegan
/// delante del siguiente cuadro, igual que hace el cliente oficial.</para>
///
/// <para>Formato de la version 4.1 del servidor; la constante <see cref="ServerVersion"/> viaja
/// como primer argumento y el servidor se niega a arrancar si no coincide.</para>
/// </remarks>
public sealed class ScrcpySession : IAsyncDisposable
{
    public const string ServerVersion = ScrcpyProtocol.ServerVersion;
    private const string RemoteServerPath = ScrcpyProtocol.RemoteServerPath;
    private const int DeviceNameLength = ScrcpyProtocol.DeviceNameLength;
    private const int HeaderSize = ScrcpyProtocol.HeaderSize;

    private readonly AdbService _adb;
    private readonly string _serial;
    private readonly int _localPort;
    private readonly int _scid;
    private readonly CancellationTokenSource _cancellation = new();

    private Process? _server;
    private TcpClient? _videoSocket;
    private TcpClient? _controlSocket;
    private Task? _videoTask;
    private Task? _controlTask;

    public ScrcpySession(AdbService adb, string serial)
    {
        _adb = adb;
        _serial = serial;
        _localPort = 27183 + Random.Shared.Next(0, 100);
        _scid = Random.Shared.Next(1, int.MaxValue);
    }

    /// <summary>Puerto local redirigido al servidor (las pruebas escuchan en el).</summary>
    internal int LocalPort => _localPort;

    /// <summary>Nombre que dice el movil (64 bytes en el arranque del video).</summary>
    public string DeviceName { get; private set; } = string.Empty;

    /// <summary>Tamaño actual del video. Es el que hay que mandar con cada toque.</summary>
    public int VideoWidth { get; private set; }

    public int VideoHeight { get; private set; }

    public ControlChannel? Control { get; private set; }

    /// <summary>Cada cuadro decodificado, desde el hilo de video.</summary>
    public event Action<VideoFrame>? FrameReady;

    /// <summary>El video ha cambiado de tamaño (giro del movil).</summary>
    public event Action<int, int>? VideoSizeChanged;

    /// <summary>La sesion ha terminado, por error o porque el movil se fue. Con el motivo, si lo hay.</summary>
    public event Action<string?>? Ended;

    /// <summary>Mensajes del servidor de scrcpy, por si hay que ver que ha pasado.</summary>
    public event Action<string>? ServerOutput;

    /// <summary>Opciones del servidor: tamaño maximo del lado largo, bitrate y fps.</summary>
    public int MaxSize { get; init; } = 1280;

    public int BitRate { get; init; } = 8_000_000;

    public int MaxFps { get; init; } = 60;

    /// <summary>
    /// Tiempo maximo para tener el espejo en marcha. Sin limite, un servidor que acepta la conexion
    /// y no manda nada dejaba la ventana en «Conectando…» para siempre (y sin poder conectar otra vez).
    /// </summary>
    internal static TimeSpan StartTimeout { get; set; } = TimeSpan.FromSeconds(30);

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(StartTimeout);
        try
        {
            await StartCoreAsync(limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"El movil no ha empezado a mandar la pantalla en {StartTimeout.TotalSeconds:0} s.");
        }
    }

    private async Task StartCoreAsync(CancellationToken cancellationToken)
    {
        var serverPath = Path.Combine(BundledAssets.Root, "scrcpy-server");
        if (!File.Exists(serverPath))
            throw new FileNotFoundException("Falta el servidor de réplica de pantalla junto al ejecutable.", serverPath);

        await _adb.PushAsync(_serial, serverPath, RemoteServerPath, cancellationToken).ConfigureAwait(false);
        await _adb.ForwardAsync(_serial, _localPort, ScrcpyProtocol.ForwardSocket(_scid), cancellationToken).ConfigureAwait(false);

        var command = ScrcpyProtocol.ServerCommand(_scid, MaxSize, BitRate, MaxFps);

        _server = _adb.StartShell(_serial, command);
        _server.OutputDataReceived += (_, e) => { if (e.Data is not null) ServerOutput?.Invoke(e.Data); };
        _server.ErrorDataReceived += (_, e) => { if (e.Data is not null) ServerOutput?.Invoke(e.Data); };

        // El servidor tarda un momento en escuchar: se insiste hasta que acepte y mande el byte
        // de relleno (sin el, adb acepta la conexion aunque nadie escuche detras).
        _videoSocket = await ConnectAsync(expectDummyByte: true, cancellationToken).ConfigureAwait(false);
        _controlSocket = await ConnectAsync(expectDummyByte: false, cancellationToken).ConfigureAwait(false);

        var video = _videoSocket.GetStream();

        var name = new byte[DeviceNameLength];
        await ReadExactlyAsync(video, name, cancellationToken).ConfigureAwait(false);
        DeviceName = ScrcpyProtocol.DeviceName(name);

        var codec = new byte[4];
        await ReadExactlyAsync(video, codec, cancellationToken).ConfigureAwait(false);
        var codecId = ScrcpyProtocol.CodecId(codec);
        if (codecId != ScrcpyProtocol.CodecH264)
            throw new InvalidOperationException($"Codec de video no admitido: 0x{codecId:X8}");

        Control = new ControlChannel(_controlSocket.GetStream());

        _videoTask = Task.Run(() => VideoLoopAsync(video, _cancellation.Token));
        _controlTask = Control.ReadLoopAsync(_cancellation.Token);
    }

    private static readonly TimeSpan DummyByteTimeout = TimeSpan.FromSeconds(1);

    private async Task<TcpClient> ConnectAsync(bool expectDummyByte, CancellationToken cancellationToken)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        Exception? last = null;

        while (DateTime.UtcNow < deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (_server is { HasExited: true })
                throw new InvalidOperationException("El servidor de réplica de pantalla ha terminado antes de aceptar la conexion.");

            var client = new TcpClient { NoDelay = true };
            try
            {
                await client.ConnectAsync(IPAddress.Loopback, _localPort, cancellationToken).ConfigureAwait(false);

                if (!expectDummyByte)
                    return client;

                // ReadTimeout no vale para ReadAsync: el segundo de espera va por un token propio.
                var dummy = new byte[1];
                var stream = client.GetStream();
                using var attempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                attempt.CancelAfter(DummyByteTimeout);
                var read = await stream.ReadAsync(dummy, attempt.Token).ConfigureAwait(false);
                if (read == 1)
                    return client;
            }
            catch (Exception ex) when (ex is SocketException or IOException
                                       || ex is OperationCanceledException && !cancellationToken.IsCancellationRequested)
            {
                last = ex;
            }

            client.Dispose();
            await Task.Delay(100, cancellationToken).ConfigureAwait(false);
        }

        throw new TimeoutException("El servidor de réplica de pantalla no ha contestado.", last);
    }

    private async Task VideoLoopAsync(NetworkStream video, CancellationToken cancellationToken)
    {
        string? reason = null;
        H264Decoder? decoder = null;
        var header = new byte[HeaderSize];
        byte[]? pendingConfig = null;
        var packet = new byte[1 << 20];
        var pixels = new byte[0];

        try
        {
            decoder = new H264Decoder();

            while (!cancellationToken.IsCancellationRequested)
            {
                await ReadExactlyAsync(video, header, cancellationToken).ConfigureAwait(false);

                var parsed = ScrcpyProtocol.ReadHeader(header);
                if (parsed.IsSession)
                {
                    // Paquete de sesion: solo trae el tamaño nuevo del video.
                    VideoWidth = parsed.Width;
                    VideoHeight = parsed.Height;
                    VideoSizeChanged?.Invoke(VideoWidth, VideoHeight);
                    continue;
                }

                var length = parsed.Length;
                if (length <= 0)
                    throw new IOException("Paquete de video con longitud invalida.");

                if (packet.Length < length)
                    packet = new byte[length];

                await ReadExactlyAsync(video, packet.AsMemory(0, length), cancellationToken).ConfigureAwait(false);

                if (parsed.IsConfig)
                {
                    // SPS/PPS: se guardan para pegarlos delante del cuadro que viene.
                    pendingConfig = packet[..length];
                    continue;
                }

                var pts = parsed.Pts;
                ReadOnlySpan<byte> accessUnit;
                if (pendingConfig is not null)
                {
                    var merged = new byte[pendingConfig.Length + length];
                    pendingConfig.CopyTo(merged, 0);
                    packet.AsSpan(0, length).CopyTo(merged.AsSpan(pendingConfig.Length));
                    pendingConfig = null;
                    accessUnit = merged;
                }
                else
                {
                    accessUnit = packet.AsSpan(0, length);
                }

                decoder.Decode(accessUnit, pts, (in DecodedFrame frame) =>
                {
                    var needed = frame.Width * frame.Height * 4;
                    if (pixels.Length != needed)
                        pixels = new byte[needed];

                    Nv12Converter.ToBgra(in frame, pixels);
                    FrameReady?.Invoke(new VideoFrame(frame.Width, frame.Height, pixels));
                });
            }
        }
        catch (OperationCanceledException)
        {
            // Cierre pedido.
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or SocketException)
        {
            reason = _cancellation.IsCancellationRequested ? null : "El movil ha cerrado la conexion.";
        }
        catch (Exception ex)
        {
            reason = ex.Message;
            ServerOutput?.Invoke(ex.ToString());
        }
        finally
        {
            try
            {
                decoder?.Dispose();
                Ended?.Invoke(reason);
            }
            catch (Exception ex)
            {
                // Cerrando: que un fallo al soltar el descodificador no se pierda como tarea rota.
                ServerOutput?.Invoke(ex.ToString());
            }
        }
    }

    private static async Task ReadExactlyAsync(NetworkStream stream, Memory<byte> buffer, CancellationToken cancellationToken)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var n = await stream.ReadAsync(buffer[read..], cancellationToken).ConfigureAwait(false);
            if (n == 0)
                throw new IOException("Fin del flujo de video.");
            read += n;
        }
    }

    public async ValueTask DisposeAsync()
    {
        _cancellation.Cancel();

        _videoSocket?.Dispose();
        _controlSocket?.Dispose();

        foreach (var task in new[] { _videoTask, _controlTask })
        {
            if (task is null)
                continue;
            try
            {
                await task.WaitAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // Ya se esta cerrando; lo que diga el hilo no cambia nada.
            }
        }

        Control?.Dispose();

        try
        {
            if (_server is { HasExited: false })
                _server.Kill(entireProcessTree: true);
            _server?.Dispose();
        }
        catch (Exception)
        {
            // El proceso de adb puede haberse ido ya.
        }

        try
        {
            await _adb.RemoveForwardAsync(_serial, _localPort).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Sin el movil conectado, la redireccion ya no existe.
        }

        _cancellation.Dispose();
    }
}
