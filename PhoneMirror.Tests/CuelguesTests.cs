using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Windows.Controls;
using PhoneMirror.Services;

namespace PhoneMirror.Tests;

/// <summary>
/// Lo que podia dejar la aplicacion colgada o cerrarla (informe de la Store, 2026-12-06): un adb
/// que no contesta, adb lanzados unos encima de otros, un servidor de scrcpy que acepta y calla,
/// el hilo de video esperando a la ventana, salir sin cerrar la sesion y datos imposibles del movil.
/// </summary>
public sealed class CuelguesTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pm-cuelgues-" + Guid.NewGuid().ToString("N"));
    private readonly AdbService _adb = new() { ExecutablePath = FakeDesktop.FakeAdbPath };

    public CuelguesTests()
    {
        Directory.CreateDirectory(_dir);
        Environment.SetEnvironmentVariable("FAKE_ADB_LOG", Path.Combine(_dir, "adb.log"));
        Environment.SetEnvironmentVariable("FAKE_ADB_PIDS", Path.Combine(_dir, "pids.txt"));
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("FAKE_ADB_RULES", null);
        Environment.SetEnvironmentVariable("FAKE_ADB_LOG", null);
        Environment.SetEnvironmentVariable("FAKE_ADB_PIDS", null);
        AdbService.ServerKnownUp = false;
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>Reglas del adb de mentira: trozo, salida, codigo y milisegundos que se queda vivo.</summary>
    private void Rules(params string[] lines)
    {
        var path = Path.Combine(_dir, "rules.txt");
        File.WriteAllLines(path, lines);
        Environment.SetEnvironmentVariable("FAKE_ADB_RULES", path);
    }

    private string[] Calls()
    {
        var log = Path.Combine(_dir, "adb.log");
        return File.Exists(log) ? File.ReadAllLines(log) : [];
    }

    /// <summary>
    /// Los adb de mentira de esta prueba (los que llevan <paramref name="marker"/> en los argumentos)
    /// que siguen vivos. Otros que lance a la vez alguna ventana de otra prueba no cuentan.
    /// </summary>
    private int FakeAdbsAlive(string marker)
    {
        var path = Path.Combine(_dir, "pids.txt");
        var pids = File.Exists(path)
            ? File.ReadAllLines(path).Where(l => l.Contains(marker, StringComparison.Ordinal)).Select(l => int.Parse(l.Split(' ')[0])).ToList()
            : [];
        Assert.NotEmpty(pids);
        return pids.Count(pid =>
        {
            try
            {
                using var p = Process.GetProcessById(pid);
                return !p.HasExited;
            }
            catch (ArgumentException)
            {
                return false;
            }
        });
    }

    private static async Task WaitUntil(Func<bool> condition, int timeoutMs = 10_000)
    {
        var watch = Stopwatch.StartNew();
        while (!condition() && watch.ElapsedMilliseconds < timeoutMs)
            await Task.Delay(20);
    }

    // ------------------------------------------------------------------ adb

    [Fact]
    public async Task Adb_QueNoContesta_SeCortaPorTiempo_YSeMata()
    {
        Rules("devices\t\t0\t60000");
        var marker = Guid.NewGuid().ToString("N");
        var watch = Stopwatch.StartNew();

        var ex = await Assert.ThrowsAsync<TimeoutException>(() => _adb.RunAsync(["devices", marker], TimeSpan.FromMilliseconds(700), CancellationToken.None));

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), $"tardo {watch.Elapsed}");
        Assert.StartsWith($"adb devices {marker}: ", ex.Message);
        await WaitUntil(() => FakeAdbsAlive(marker) == 0);
        Assert.Equal(0, FakeAdbsAlive(marker));
        Assert.False(AdbService.ServerKnownUp);
    }

    [Fact]
    public async Task Adb_Cancelado_ConLaOrdenEnMarcha_SeMataYDiceCancelado()
    {
        Rules("connect|\t\t0\t60000");
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _adb.ConnectAsync("192.168.1.9", cts.Token));

        await WaitUntil(() => FakeAdbsAlive("192.168.1.9") == 0);
        Assert.Equal(0, FakeAdbsAlive("192.168.1.9"));
    }

    [Fact]
    public async Task Adb_SinServidorConocido_LasOrdenesVanDeUnaEnUna_YLuegoEnParalelo()
    {
        // Cada adb se queda vivo 400 ms: tres en serie son 1,2 s como poco.
        Rules("devices\tList of devices attached\\n\t0\t400");
        AdbService.ServerKnownUp = false;
        var watch = Stopwatch.StartNew();

        await Task.WhenAll(_adb.ListDevicesAsync(), _adb.ListDevicesAsync(), _adb.ListDevicesAsync());

        Assert.True(watch.ElapsedMilliseconds >= 1150, $"fueron a la vez: {watch.ElapsedMilliseconds} ms");
        Assert.True(AdbService.ServerKnownUp);
        Assert.Equal(3, Calls().Length);

        // Una que falla vuelve a poner las siguientes en fila.
        Rules("devices\terror\t1\t0");
        await Assert.ThrowsAsync<InvalidOperationException>(() => _adb.ListDevicesAsync());
        Assert.False(AdbService.ServerKnownUp);
    }

    [Theory]
    [InlineData(@"C:\Windows", true)]
    [InlineData(@"C:\", true)]
    [InlineData(@"\\servidor\compartida\platform-tools", false)]
    [InlineData(@"platform-tools", false)]
    [InlineData(@"C:", false)]
    [InlineData("", false)]
    [InlineData("C:\\a\"b<c", true)]
    public void SoloCarpetasLocales_DelPath(string folder, bool local) =>
        Assert.Equal(local, AdbService.IsLocalFolder(folder));

    // ------------------------------------------------------------------ sesion

    /// <summary>Un «servidor de scrcpy» que acepta conexiones y, si se pide, manda el byte de relleno, y luego calla.</summary>
    private static async Task SilentServer(TcpListener listener, bool sendDummy, CancellationToken token)
    {
        var clients = new List<TcpClient>();
        try
        {
            while (!token.IsCancellationRequested)
            {
                var client = await listener.AcceptTcpClientAsync(token);
                clients.Add(client);
                if (sendDummy && clients.Count == 1)
                    await client.GetStream().WriteAsync(new byte[] { 0 }, token);
            }
        }
        catch (Exception) { }
        finally
        {
            foreach (var c in clients)
                c.Dispose();
        }
    }

    [Theory]
    [InlineData(false)]   // acepta y no manda ni el byte de relleno
    [InlineData(true)]    // manda el byte de relleno y despues nada (ni nombre ni codec)
    public async Task Sesion_ConUnServidorQueCalla_NoSeQuedaConectandoParaSiempre(bool sendDummy)
    {
        Rules("app_process\t\t0\t60000");
        var start = ScrcpySession.StartTimeout;
        ScrcpySession.StartTimeout = TimeSpan.FromSeconds(3);
        var session = new ScrcpySession(_adb, "ABC123");
        var listener = new TcpListener(IPAddress.Loopback, session.LocalPort);
        listener.Start();
        using var stop = new CancellationTokenSource();
        var server = SilentServer(listener, sendDummy, stop.Token);
        try
        {
            var watch = Stopwatch.StartNew();
            await Assert.ThrowsAsync<TimeoutException>(() => session.StartAsync());
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(15), $"tardo {watch.Elapsed}");
        }
        finally
        {
            ScrcpySession.StartTimeout = start;
            await session.DisposeAsync();
            stop.Cancel();
            listener.Stop();
            await server;
        }
    }

    // ------------------------------------------------------------------ canal de control

    [Theory]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    public async Task Control_PortapapelesConLongitudImposible_CierraElCanalSinReventar(int length)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var client = new TcpClient();
        var accept = listener.AcceptTcpClientAsync();
        await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
        using var phone = await accept;
        using var channel = new ControlChannel(client.GetStream());
        try
        {
            var message = new byte[5];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(message.AsSpan(1), length);
            await phone.GetStream().WriteAsync(message);

            // Termina sola, sin excepcion (antes: OverflowException u OutOfMemoryException).
            await channel.ReadLoopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            listener.Stop();
        }
    }
}

/// <summary>La ventana: cuadros sin bloquear el hilo de video, una sola lista de moviles a la vez y salir cerrando.</summary>
public sealed class CuelguesVentanaTests : UiTest
{
    private static bool Connected(MainWindow w) => Ui.Field<object?>(w, "_session") is not null;

    /// <summary>Cerrada mientras arranca, no puede quedarse buscando moviles para siempre.</summary>
    [Fact]
    public void CerradaMientrasArranca_ElRelojNoSeEnciende()
    {
        Rule("devices\tList of devices attached\\n\t0\t300");
        Ui.Run(() =>
        {
            var w = new MainWindow();
            w.Show();
            Ui.WaitFor(() => AdbCalls().Length > 0);
            typeof(MainWindow).GetField("_quitting", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(w, true);
            w.Close();
            Ui.WaitFor(() => false, 1500, fail: false);
            Assert.False(Ui.Field<System.Windows.Threading.DispatcherTimer>(w, "_deviceTimer").IsEnabled);
        });
    }

    [Fact]
    public void Cuadros_ElHiloDeVideoNoEsperaALaVentana_YSePintaElUltimo()
    {
        Ui.Run(() =>
        {
            var w = new MainWindow();
            w.Show();
            Ui.WaitFor(() => Connected(w));
            // Que el contador de fps no se ponga a cero en medio de la cuenta.
            typeof(MainWindow).GetField("_fpsSince", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .SetValue(w, DateTime.UtcNow.AddHours(1));
            var painted = Ui.Field<int>(w, "_fpsCount");

            // La interfaz se queda ocupada (este hilo espera) mientras llegan tres cuadros: antes
            // el hilo de video se quedaba en Dispatcher.Invoke y aqui los dos se esperaban.
            var frames = Task.Run(() =>
            {
                for (var shade = 1; shade <= 3; shade++)
                    Ui.Call(w, "OnFrameReady", new VideoFrame(8, 4, Enumerable.Repeat((byte)(shade * 60), 8 * 4 * 4).ToArray()));
            });
            Assert.True(frames.Wait(5_000), "el hilo de video se ha quedado esperando a la ventana");

            Ui.WaitFor(() => Ui.Find<Image>(w, "Mirror").Source is System.Windows.Media.Imaging.WriteableBitmap { PixelWidth: 8 });
            Ui.DoEvents();
            Assert.Equal(painted + 1, Ui.Field<int>(w, "_fpsCount"));   // tres cuadros, un solo pintado
            var bitmap = (System.Windows.Media.Imaging.WriteableBitmap)Ui.Find<Image>(w, "Mirror").Source;
            var pixel = new byte[4];
            bitmap.CopyPixels(new System.Windows.Int32Rect(0, 0, 1, 1), pixel, 4, 0);
            Assert.Equal(180, pixel[0]);   // el ultimo

            // Un cuadro roto (menos bytes de los que dice) no se pinta ni revienta.
            Ui.Call(w, "OnFrameReady", new VideoFrame(100, 100, new byte[10]));
            Ui.DoEvents();
            Assert.Equal(8, ((System.Windows.Media.Imaging.WriteableBitmap)Ui.Find<Image>(w, "Mirror").Source).PixelWidth);
        });
    }

    [Fact]
    public void ListaDeMoviles_ConAdbLento_NoLanzaUnAdbEncimaDeOtro()
    {
        File.WriteAllLines(Rules, ["devices\tList of devices attached\\n\t0\t1500"]);
        Ui.Run(() =>
        {
            var w = new MainWindow();
            w.Show();
            Ui.WaitFor(() => AdbCalls().Any(c => c.StartsWith("devices", StringComparison.Ordinal)));
            var first = (Task)Ui.Call(w, "RefreshDevicesAsync")!;
            var second = (Task)Ui.Call(w, "RefreshDevicesAsync")!;
            Assert.Same(first, second);
            Ui.WaitFor(() => first.IsCompleted);
            Assert.Single(AdbCalls(), c => c.StartsWith("devices", StringComparison.Ordinal));
        });
    }

    [Fact]
    public void Salir_DesdeLaBandeja_CierraLaSesionAntesDeApagar()
    {
        Ui.Run(() =>
        {
            var w = new MainWindow();
            w.Show();
            Ui.WaitFor(() => Connected(w));
            var removedBeforeShutdown = false;
            Fake.ShuttingDown = () => removedBeforeShutdown = AdbCalls().Any(c => c.Contains("forward|--remove", StringComparison.Ordinal));

            Fake.Trays[0].Quit();

            Ui.WaitFor(() => Fake.Shutdowns == 1);
            Assert.True(removedBeforeShutdown, "se apago con la sesion aun abierta");
            Assert.False(Connected(w));
            Ui.WaitFor(() => Ui.IsClosed(w));
            Fake.Trays[0].Quit();   // un segundo «Salir» no hace nada
            Ui.DoEvents();
            Assert.Equal(1, Fake.Shutdowns);
        });
    }
}
