using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Pet.Common.Geometry;
using Pet.Perception.Change;
using Pet.Perception.Interop;
using Pet.Privacy;
using SharpGen.Runtime;
using Vortice;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace Pet.Perception.Capture;

/// <summary>
/// Whole-screen capture with DXGI Desktop Duplication (plan section 4.1, open decision 2): the primary monitor's output is
/// duplicated once, every acquire copies the latest desktop image into one CPU-readable texture, and the dirty and move
/// rectangles DXGI reports are accumulated until the next <see cref="CaptureSample"/>, so change detection can use them
/// instead of comparing pixels. Windows marked <c>WDA_EXCLUDEFROMCAPTURE</c> (the pet's own, when the user chose to hide
/// them) are left out by the OS, as with GDI; otherwise the caller blacks them out. Frames live in memory only.
/// <para>
/// When duplication is lost (secure desktop, mode change, another app went exclusive full screen) or cannot start (RDP,
/// some GPUs, access denied), calls throw <see cref="CaptureSourceLostException"/>; <see cref="FallbackScreenCapture"/>
/// then moves on to the next backend. Thread-safe: captures and samples are serialized.
/// </para>
/// </summary>
public sealed class DxgiScreenCapture : IScreenCapture, IDisposable
{
    private const int FrameTimeoutMs = 60;
    private const int FirstFrameTimeoutMs = 500;

    private static readonly int DirtyRectSize = Marshal.SizeOf<RawRect>();
    private static readonly int MoveRectSize = Marshal.SizeOf<OutduplMoveRect>();

    private readonly object _lock = new();
    private readonly List<PixelRect> _dirty = [];
    private readonly ID3D11Device _device;
    private readonly ID3D11DeviceContext _context;
    private readonly IDXGIOutputDuplication _duplication;
    private readonly ID3D11Texture2D _image;
    private readonly PixelRect _output;
    private bool _hasImage;
    private bool _dirtyKnown;
    private bool _disposed;

    private DxgiScreenCapture(ID3D11Device device, ID3D11DeviceContext context, IDXGIOutputDuplication duplication, ID3D11Texture2D image, PixelRect output)
    {
        _device = device;
        _context = context;
        _duplication = duplication;
        _image = image;
        _output = output;
    }

    /// <summary>
    /// Duplicates the output showing the primary monitor and reads its first frame.
    /// </summary>
    /// <exception cref="CaptureSourceLostException">DXGI cannot duplicate the primary monitor here (the reason is the message).</exception>
    public static DxgiScreenCapture Create()
    {
        var primary = Win32.PrimaryMonitor().Bounds;
        try
        {
            using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
            for (uint a = 0; factory.EnumAdapters1(a, out var adapter).Success; a++)
            {
                using (adapter)
                {
                    for (uint o = 0; adapter.EnumOutputs(o, out var output).Success; o++)
                    {
                        using (output)
                        {
                            var bounds = output.Description.DesktopCoordinates;
                            if (PixelRect.FromEdges(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom) != primary)
                            {
                                continue;
                            }

                            return Duplicate(adapter, output, primary);
                        }
                    }
                }
            }
        }
        catch (SharpGenException ex)
        {
            throw new CaptureSourceLostException($"DXGI could not start ({ex.ResultCode.Code:X8}).", ex);
        }

        throw new CaptureSourceLostException("No DXGI output shows the primary monitor (remote session or unusual driver).");
    }

    /// <inheritdoc />
    public Frame Capture(PixelRect area, CapturePermit permit)
    {
        permit.ThrowIfRevoked();
        lock (_lock)
        {
            var clipped = area.Intersect(_output);
            if (clipped.IsEmpty)
            {
                throw new InvalidOperationException("The capture area is not on the primary monitor.");
            }

            Update(_hasImage ? FrameTimeoutMs : FirstFrameTimeoutMs);
            var capturedAt = DateTimeOffset.Now;
            var bitmap = new Bitmap(clipped.Width, clipped.Height, PixelFormat.Format32bppRgb);
            try
            {
                Read((source, pitch) =>
                {
                    var data = bitmap.LockBits(new Rectangle(0, 0, clipped.Width, clipped.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
                    try
                    {
                        var x = clipped.Left - _output.Left;
                        var y = clipped.Top - _output.Top;
                        var rowBytes = clipped.Width * 4;
                        var row = new byte[rowBytes];
                        for (var r = 0; r < clipped.Height; r++)
                        {
                            Marshal.Copy(source + ((y + r) * pitch) + (x * 4), row, 0, rowBytes);
                            Marshal.Copy(row, 0, data.Scan0 + (r * data.Stride), rowBytes);
                        }
                    }
                    finally
                    {
                        bitmap.UnlockBits(data);
                    }
                });
            }
            catch
            {
                bitmap.Dispose();
                throw;
            }

            if (!permit.IsValid)
            {
                // Revoked while copying: the pixels must not leave this method.
                bitmap.Dispose();
                permit.ThrowIfRevoked();
            }

            return new Frame(bitmap, clipped, capturedAt);
        }
    }

    /// <inheritdoc />
    public LumaSample CaptureSample(PixelRect area, PixelSize size, CapturePermit permit)
    {
        permit.ThrowIfRevoked();
        lock (_lock)
        {
            var clipped = area.Intersect(_output);
            if (clipped.IsEmpty)
            {
                throw new InvalidOperationException("The capture area is not on the primary monitor.");
            }

            Update(_hasImage ? 0 : FirstFrameTimeoutMs);
            var luma = new byte[size.Width * size.Height];
            Read((source, pitch) => Downsample(source, pitch, clipped.Offset(-_output.Left, -_output.Top), size, luma));
            IReadOnlyList<PixelRect>? dirty = _dirtyKnown
                ? [.. _dirty.Select(r => r.Intersect(clipped)).Where(r => !r.IsEmpty)]
                : null;
            _dirty.Clear();
            _dirtyKnown = true;
            permit.ThrowIfRevoked();
            return new LumaSample(size, luma, dirty);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _image.Dispose();
            _duplication.Dispose();
            _context.Dispose();
            _device.Dispose();
        }
    }

    private static DxgiScreenCapture Duplicate(IDXGIAdapter1 adapter, IDXGIOutput output, PixelRect primary)
    {
        using var output1 = output.QueryInterface<IDXGIOutput1>();
        D3D11.D3D11CreateDevice(adapter, DriverType.Unknown, DeviceCreationFlags.BgraSupport, [FeatureLevel.Level_11_0, FeatureLevel.Level_10_1, FeatureLevel.Level_10_0], out ID3D11Device device, out ID3D11DeviceContext context).CheckError();
        IDXGIOutputDuplication? duplication = null;
        ID3D11Texture2D? image = null;
        try
        {
            duplication = output1.DuplicateOutput(device);
            if (duplication.Description.Rotation is not (ModeRotation.Identity or ModeRotation.Unspecified))
            {
                throw new CaptureSourceLostException("The primary monitor is rotated; DXGI capture is not used.");
            }

            image = device.CreateTexture2D(new Texture2DDescription
            {
                Width = (uint)primary.Width,
                Height = (uint)primary.Height,
                MipLevels = 1,
                ArraySize = 1,
                Format = Format.B8G8R8A8_UNorm,
                SampleDescription = new SampleDescription(1, 0),
                Usage = ResourceUsage.Staging,
                BindFlags = BindFlags.None,
                CPUAccessFlags = CpuAccessFlags.Read,
                MiscFlags = ResourceOptionFlags.None,
            });
            return new DxgiScreenCapture(device, context, duplication, image, primary);
        }
        catch
        {
            image?.Dispose();
            duplication?.Dispose();
            context.Dispose();
            device.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Acquires the next desktop frame if there is one within <paramref name="timeoutMs"/>: copies it into the readable
    /// image and adds its dirty and move rectangles to the accumulator. No new frame means nothing changed.
    /// </summary>
    private void Update(int timeoutMs)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Result result;
        OutduplFrameInfo info;
        IDXGIResource? resource;
        try
        {
            result = _duplication.AcquireNextFrame((uint)timeoutMs, out info, out resource);
        }
        catch (SharpGenException ex)
        {
            throw new CaptureSourceLostException($"Desktop duplication stopped ({ex.ResultCode.Code:X8}).", ex);
        }

        if (result.Code == Vortice.DXGI.ResultCode.WaitTimeout.Code)
        {
            if (!_hasImage)
            {
                throw new CaptureSourceLostException("Desktop duplication gave no first frame.");
            }

            return;
        }

        if (result.Failure)
        {
            // Access lost (secure desktop, mode change, full-screen exclusive app): this duplication is finished.
            throw new CaptureSourceLostException($"Desktop duplication stopped ({result.Code:X8}).");
        }

        try
        {
            if (info.LastPresentTime != 0 && resource is not null)
            {
                if (_hasImage)
                {
                    CollectDirty(info);
                }
                else
                {
                    // The first frame is the whole desktop; what changed before it is unknown.
                    _dirtyKnown = false;
                }

                using var texture = resource.QueryInterface<ID3D11Texture2D>();
                _context.CopyResource(_image, texture);
                _hasImage = true;
            }
        }
        catch (SharpGenException ex)
        {
            throw new CaptureSourceLostException($"Desktop duplication stopped ({ex.ResultCode.Code:X8}).", ex);
        }
        finally
        {
            resource?.Dispose();
            _duplication.ReleaseFrame();
        }

        if (!_hasImage)
        {
            throw new CaptureSourceLostException("Desktop duplication gave no first frame.");
        }
    }

    /// <summary>Adds the frame's move destinations and dirty rectangles (desktop → screen pixels) to the accumulator.</summary>
    private void CollectDirty(OutduplFrameInfo info)
    {
        if (info.TotalMetadataBufferSize == 0)
        {
            return;
        }

        var size = info.TotalMetadataBufferSize;
        var moves = new OutduplMoveRect[Math.Max(1, (int)size / MoveRectSize)];
        if (_duplication.GetFrameMoveRects((uint)(moves.Length * MoveRectSize), moves, out var moveBytes).Success)
        {
            foreach (var move in moves.Take((int)moveBytes / MoveRectSize))
            {
                Add(move.DestinationRect);
            }
        }

        var dirty = new RawRect[Math.Max(1, (int)size / DirtyRectSize)];
        if (_duplication.GetFrameDirtyRects((uint)(dirty.Length * DirtyRectSize), dirty, out var dirtyBytes).Success)
        {
            foreach (var rect in dirty.Take((int)dirtyBytes / DirtyRectSize))
            {
                Add(rect);
            }
        }
        else
        {
            // Could not read them: treat this round as unknown rather than as "nothing changed".
            _dirtyKnown = false;
        }

        void Add(RawRect r) =>
            _dirty.Add(PixelRect.FromEdges(r.Left, r.Top, r.Right, r.Bottom).Offset(_output.Left, _output.Top));
    }

    /// <summary>Maps the readable image and hands its pixels (BGRA rows) to <paramref name="read"/>.</summary>
    private void Read(Action<nint, int> read)
    {
        MappedSubresource mapped;
        try
        {
            mapped = _context.Map(_image, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
        }
        catch (SharpGenException ex)
        {
            throw new CaptureSourceLostException($"The desktop image could not be read ({ex.ResultCode.Code:X8}).", ex);
        }

        try
        {
            read(mapped.DataPointer, (int)mapped.RowPitch);
        }
        finally
        {
            _context.Unmap(_image, 0);
        }
    }

    /// <summary>Averages 4 × 4 points per cell of <paramref name="local"/> (image pixels) into Rec. 601 luma.</summary>
    private static void Downsample(nint source, int pitch, PixelRect local, PixelSize size, byte[] luma)
    {
        const int taps = 4;
        var pixel = new byte[4];
        for (var cy = 0; cy < size.Height; cy++)
        {
            for (var cx = 0; cx < size.Width; cx++)
            {
                var sum = 0;
                for (var ty = 0; ty < taps; ty++)
                {
                    var y = local.Top + (int)(((cy * taps) + ty + 0.5) * local.Height / (size.Height * taps));
                    for (var tx = 0; tx < taps; tx++)
                    {
                        var x = local.Left + (int)(((cx * taps) + tx + 0.5) * local.Width / (size.Width * taps));
                        Marshal.Copy(source + (y * pitch) + (x * 4), pixel, 0, 4);
                        sum += ((299 * pixel[2]) + (587 * pixel[1]) + (114 * pixel[0])) / 1000;
                    }
                }

                luma[(cy * size.Width) + cx] = (byte)(sum / (taps * taps));
            }
        }
    }
}
