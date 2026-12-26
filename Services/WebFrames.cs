using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace PhoneMirror.Services;

/// <summary>Un cuadro listo para el navegador.</summary>
public sealed record WebFrame(long Version, byte[] Jpeg);

/// <summary>
/// El ultimo cuadro del movil para el acceso web. Cada navegador pide «el siguiente al que tengo» y se
/// le da el ultimo: si va lento se salta cuadros, nunca se le acumulan.
/// </summary>
public sealed class WebFrames
{
    private const long JpegQuality = 70;
    private static readonly ImageCodecInfo Jpeg = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);

    private readonly object _gate = new();
    private readonly SemaphoreSlim _encoding = new(1, 1);
    private byte[] _pixels = [];
    private byte[] _toEncode = [];
    private int _width;
    private int _height;
    private long _version;
    private WebFrame? _encoded;
    private TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Desde el hilo de video: se copia, porque el bufer que llega se reutiliza.</summary>
    public void Submit(VideoFrame frame)
    {
        var size = frame.Width * frame.Height * 4;
        lock (_gate)
        {
            if (_pixels.Length != size)
                _pixels = new byte[size];
            Buffer.BlockCopy(frame.Pixels, 0, _pixels, 0, size);
            (_width, _height) = (frame.Width, frame.Height);
            Next();
        }
    }

    /// <summary>Ya no hay movil: los que esperan se enteran y no se enseña la ultima pantalla.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            (_width, _height, _encoded) = (0, 0, null);
            Next();
        }
    }

    private void Next()
    {
        _version++;
        var changed = _changed;
        _changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        changed.TrySetResult();
    }

    /// <summary>El ultimo cuadro si es posterior a <paramref name="after"/>, esperando a que lo haya; null = no ha habido o no hay movil.</summary>
    public async Task<WebFrame?> NextAsync(long after, TimeSpan wait, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(wait);
        while (true)
        {
            Task changed;
            lock (_gate)
            {
                // Un numero mayor que el nuestro es de antes de reiniciar la aplicacion.
                if (_width > 0 && (_version > after || after > _version))
                    break;
                changed = _changed.Task;
            }

            try
            {
                await changed.WaitAsync(limit.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return null;
            }

            lock (_gate)
                if (_width == 0)
                    return null;
        }

        await _encoding.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return Encode();
        }
        finally
        {
            _encoding.Release();
        }
    }

    private WebFrame? Encode()
    {
        int width, height;
        long version;
        lock (_gate)
        {
            if (_width == 0)
                return null;
            if (_encoded?.Version == _version)
                return _encoded;
            (width, height, version) = (_width, _height, _version);
            if (_toEncode.Length != _pixels.Length)
                _toEncode = new byte[_pixels.Length];
            Buffer.BlockCopy(_pixels, 0, _toEncode, 0, _pixels.Length);
        }

        var handle = GCHandle.Alloc(_toEncode, GCHandleType.Pinned);
        try
        {
            using var bitmap = new Bitmap(width, height, width * 4, PixelFormat.Format32bppRgb, handle.AddrOfPinnedObject());
            using var parameters = new EncoderParameters(1) { Param = { [0] = new EncoderParameter(Encoder.Quality, JpegQuality) } };
            using var output = new MemoryStream(1 << 17);
            bitmap.Save(output, Jpeg, parameters);
            var frame = new WebFrame(version, output.ToArray());
            lock (_gate)
                if (_width > 0)
                    _encoded = frame;
            return frame;
        }
        finally
        {
            handle.Free();
        }
    }
}
