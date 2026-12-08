using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Winna.Playback;

namespace Winna.App.Controls;

public sealed class VideoSurface : SwapChainPanel
{
    private readonly object lifecycleSync = new();
    private readonly object sizeSync = new();
    private readonly AutoResetEvent frameSignal = new(false);
    private MpvPlayer? player;
    private ID3D11Device? device;
    private ID3D11DeviceContext? deviceContext;
    private IDXGISwapChain1? swapChain;
    private ID3D11Texture2D? backBuffer;
    private CancellationTokenSource? renderCancellation;
    private Task? renderTask;
    private int pendingWidth;
    private int pendingHeight;
    private bool disposed;
    private bool usingWarp;

    public VideoSurface()
    {
        SizeChanged += VideoSurface_SizeChanged;
    }

    public event Action<Exception>? RenderFailed;

    public event Action? RenderRecovered;

    public void Attach(MpvPlayer player)
    {
        lock (lifecycleSync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (this.player is not null)
            {
                throw new InvalidOperationException("A player is already attached.");
            }

            this.player = player;
            AppLog.Info("VideoSurface", "Attach started");
            try
            {
                CreateDeviceAndSwapChain();
                AppLog.Info("VideoSurface", "Swap chain created");
                player.VideoFrameRequested += Player_VideoFrameRequested;
                player.SetHardwareDecodingEnabled(!usingWarp);
                player.AttachD3D11Device(device!.NativePointer);
                AppLog.Info("VideoSurface", "mpv render context created");
                renderCancellation = new CancellationTokenSource();
                renderTask = Task.Factory.StartNew(
                    RenderLoop,
                    renderCancellation.Token,
                    TaskCreationOptions.LongRunning,
                    TaskScheduler.Default);
                RequestFrame();
            }
            catch (Exception exception)
            {
                AppLog.Error("VideoSurface.Attach", exception);
                DisposeNativeResources();
                throw;
            }
        }
    }

    public void DisposeNativeResources()
    {
        MpvPlayer? attachedPlayer;
        lock (lifecycleSync)
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            AppLog.Info("VideoSurface", "Dispose started");
            attachedPlayer = player;
        }

        if (attachedPlayer is not null)
        {
            attachedPlayer.VideoFrameRequested -= Player_VideoFrameRequested;
        }

        renderCancellation?.Cancel();
        frameSignal.Set();
        try
        {
            renderTask?.Wait(TimeSpan.FromSeconds(5));
        }
        catch (AggregateException exception)
        {
            AppLog.Error("VideoSurface.RenderTask", exception);
        }

        attachedPlayer?.DetachD3D11Device();
        lock (lifecycleSync)
        {
            player = null;
        }

        backBuffer?.Dispose();
        backBuffer = null;
        swapChain?.Dispose();
        swapChain = null;
        deviceContext?.Dispose();
        deviceContext = null;
        device?.Dispose();
        device = null;
        renderCancellation?.Dispose();
        renderCancellation = null;
        renderTask = null;
        AppLog.Info("VideoSurface", "Dispose completed");
    }

    private void CreateDeviceAndSwapChain()
    {
        var featureLevels = new[] { FeatureLevel.Level_11_0 };
        try
        {
            device = D3D11.D3D11CreateDevice(DriverType.Hardware, DeviceCreationFlags.BgraSupport, featureLevels);
        }
        catch (SharpGen.Runtime.SharpGenException exception)
        {
            AppLog.Error("VideoSurface.HardwareDevice", exception);
            device = D3D11.D3D11CreateDevice(DriverType.Warp, DeviceCreationFlags.BgraSupport, featureLevels);
            usingWarp = true;
            AppLog.Info("VideoSurface", "Using WARP rendering fallback");
        }

        deviceContext = device.ImmediateContext;

        using var dxgiDevice = device!.QueryInterface<IDXGIDevice>();
        using var adapter = dxgiDevice.GetAdapter();
        using var factory = adapter.GetParent<IDXGIFactory2>();
        GetPixelSize(out var width, out var height);
        var description = new SwapChainDescription1
        {
            Width = (uint)width,
            Height = (uint)height,
            Format = Format.B8G8R8A8_UNorm,
            Stereo = false,
            SampleDescription = new SampleDescription(1, 0),
            BufferUsage = Usage.RenderTargetOutput,
            BufferCount = 2,
            Scaling = Scaling.Stretch,
            SwapEffect = SwapEffect.FlipSequential,
            AlphaMode = AlphaMode.Ignore,
            Flags = SwapChainFlags.None,
        };
        swapChain = factory.CreateSwapChainForComposition(device, description, null);
        Marshal.ThrowExceptionForHR(WinRT.CastExtensions.As<ISwapChainPanelNative>(this).SetSwapChain(swapChain.NativePointer));
    }

    private void Player_VideoFrameRequested(object? sender, EventArgs e) => RequestFrame();

    private void VideoSurface_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        GetPixelSize(out var width, out var height);
        lock (sizeSync)
        {
            pendingWidth = width;
            pendingHeight = height;
        }

        RequestFrame();
    }

    private void RequestFrame()
    {
        if (!disposed)
        {
            frameSignal.Set();
        }
    }

    private void RenderLoop()
    {
        Exception? pendingError = null;
        try
        {
            while (renderCancellation is { IsCancellationRequested: false })
            {
                frameSignal.WaitOne();
                if (renderCancellation?.IsCancellationRequested != false)
                {
                    break;
                }

                try
                {
                    RenderFrame();
                    if (pendingError is not null)
                    {
                        pendingError = null;
                        DispatcherQueue.TryEnqueue(() => RenderRecovered?.Invoke());
                    }
                }
                catch (Exception exception)
                {
                    AppLog.Error("VideoSurface.RenderFrame", exception);
                    if (pendingError?.Message != exception.Message)
                    {
                        pendingError = exception;
                        DispatcherQueue.TryEnqueue(() => RenderFailed?.Invoke(exception));
                    }

                    frameSignal.WaitOne(TimeSpan.FromMilliseconds(100));
                    RequestFrame();
                }
            }
        }
        catch (Exception exception)
        {
            AppLog.Error("VideoSurface.RenderLoop", exception);
            DispatcherQueue.TryEnqueue(() => RenderFailed?.Invoke(exception));
        }
    }

    private void RenderFrame()
    {
        if (disposed)
        {
            return;
        }

        var currentPlayer = player;
        var currentSwapChain = swapChain;
        if (currentPlayer is null || currentSwapChain is null || currentPlayer.State.HasMedia == false)
        {
            return;
        }

        var resize = false;
        var width = 0;
        var height = 0;
        lock (sizeSync)
        {
            if (pendingWidth > 0 && pendingHeight > 0)
            {
                width = pendingWidth;
                height = pendingHeight;
                pendingWidth = 0;
                pendingHeight = 0;
                resize = true;
            }
        }

        if (resize)
        {
            backBuffer?.Dispose();
            backBuffer = null;
            currentSwapChain.ResizeBuffers(
                2,
                (uint)width,
                (uint)height,
                Format.B8G8R8A8_UNorm,
                SwapChainFlags.None).CheckError();
        }

        backBuffer ??= currentSwapChain.GetBuffer<ID3D11Texture2D>(0);
        currentPlayer.RenderD3D11Frame(backBuffer.NativePointer);
        currentSwapChain.Present(1, PresentFlags.None).CheckError();
        currentPlayer.ReportD3D11FramePresented();
    }

    private void GetPixelSize(out int width, out int height)
    {
        var scale = XamlRoot?.RasterizationScale ?? 1.0;
        width = Math.Max(1, (int)Math.Ceiling(ActualWidth * scale));
        height = Math.Max(1, (int)Math.Ceiling(ActualHeight * scale));
    }
}

[ComImport]
[Guid("63aad0b8-7c24-40ff-85a8-640d944cc325")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface ISwapChainPanelNative
{
    [PreserveSig]
    int SetSwapChain(IntPtr swapChain);
}
