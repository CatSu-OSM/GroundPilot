using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using GroundPilot.Core;

namespace GroundPilot.Windows;

internal interface IScreenCaptureProvider
{
    string Name { get; }
    Task RunAsync(WindowChoice window, Guid sessionId, Func<int> frameRate,
        Action<CapturedFrame> onFrame, CancellationToken ct);
}
internal sealed record CapturedFrame(Bitmap Image, FrameInfo Info, double ReadbackMs, double? CompositorDelayMs) : IDisposable
{
    public void Dispose() => Image.Dispose();
}

internal sealed unsafe class WindowCapture : IScreenCaptureProvider
{
    private static readonly Guid ItemInterop = new("3628e81b-3cac-4c60-b7f4-23ce0e0c3356");
    private static readonly Guid CaptureItem = new("79c3f95b-31f7-4ec2-a464-632ef5d30760");
    private static readonly Guid PoolStatics2 = new("589b103f-6bbc-5df5-a991-02e28b3b66d5");
    private static readonly Guid SessionStatics = new("2224a540-5974-49aa-b232-0882536f4cb5");
    private static readonly Guid DxgiDevice = new("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
    private static readonly Guid WinRtDevice = new("a37624ab-8d5f-4650-9d3e-9eae3d9bc670");
    private static readonly Guid DxgiAccess = new("a9b3d012-3df2-4ee3-b8d1-8695f457d3c1");
    private static readonly Guid Texture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
    private static readonly Guid Closable = new("30d5a829-7fa4-4026-83bb-d75bae4ea99e");
    private static readonly Guid CursorControl = new("2c39ae40-7d2e-5044-804e-8b6799d4cf9e");
    private const uint Bgra8 = 87; // DXGI_FORMAT_B8G8R8A8_UNORM
    private const int StillDrawing = unchecked((int)0x887A000A);
    private const int MaxPixels = 32_000_000;
    public string Name => "Windows Graphics Capture";

    public Task RunAsync(WindowChoice window, Guid sessionId, Func<int> frameRate,
        Action<CapturedFrame> onFrame, CancellationToken ct) => Task.Factory.StartNew(() =>
    {
        long frameId = 0;
        while (!ct.IsCancellationRequested)
        {
            if (!Desktop.IsAvailable(window))
                throw new InvalidOperationException("The selected window is closed or unavailable.");
            if (!Desktop.IsCurrent(window))
            {
                ct.WaitHandle.WaitOne(40);
                continue;
            }
            Desktop.RequireOrdinaryWindow(window);
            try { Capture((nint)window.Handle, false, frameRate, onFrame, ref frameId,
                (id, at, width, height) => Desktop.FrameGeometry(window, sessionId, id, at, width, height),
                () => CheckScope(window, ct), ct); }
            catch (ForegroundLostException) { }
        }
    }, ct, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    public Task RunMonitorAsync(DisplayChoice display, Func<int> frameRate,
        Action<CapturedFrame> onFrame, CancellationToken ct) => Task.Factory.StartNew(() =>
    {
        long frameId = 0;
        var sessionId = Guid.NewGuid();
        Capture(display.Handle, true, frameRate, onFrame, ref frameId,
            (id, at, width, height) => new(sessionId, id, at, width, height, display.Dpi,
                width == display.Bounds.Width && height == display.Bounds.Height
                    ? new PixelRegion(display.Bounds.X, display.Bounds.Y, width, height) : null),
            ct.ThrowIfCancellationRequested, ct);
    }, ct, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    private static void Capture(nint target, bool monitor, Func<int> frameRate,
        Action<CapturedFrame> onFrame, ref long frameId,
        Func<long, DateTimeOffset, int, int, FrameInfo> geometryFor, Action checkScope, CancellationToken ct)
    {
        checkScope();
        Check(RoInitialize(1), "Initialize Windows Runtime"); // MTA on worker
        nint support=0, factory=0, item=0, device=0, context=0, dxgi=0, inspectable=0, winDevice=0,
            poolFactory=0, pool=0, session=0, cursor=0, frame=0, staging=0;
        TextureDesc stagingDesc = default;
        try
        {
            support=Factory("Windows.Graphics.Capture.GraphicsCaptureSession",SessionStatics);
            byte supported=0;
            Check(((delegate* unmanaged[Stdcall]<nint,byte*,int>)Slot(support,6))(support,&supported),"Check capture support");
            if(supported==0)throw new InvalidOperationException("Windows Graphics Capture is not supported on this desktop.");
            factory=Factory("Windows.Graphics.Capture.GraphicsCaptureItem",ItemInterop);
            Guid itemId=CaptureItem;
            Check(((delegate* unmanaged[Stdcall]<nint,nint,Guid*,nint*,int>)Slot(factory,monitor ? 4 : 3))(factory,target,&itemId,&item),"Create capture item");
            SizeInt32 size=default;
            Check(((delegate* unmanaged[Stdcall]<nint,SizeInt32*,int>)Slot(item,7))(item,&size),"Read capture item size");
            ValidateSize(size);
            checkScope();
            int hr=D3D11CreateDevice(0,1,0,0x20,0,0,7,out device,out _,out context);
            if(hr<0)
            {
                Release(ref context);Release(ref device);
                hr=D3D11CreateDevice(0,5,0,0x20,0,0,7,out device,out _,out context); // WARP, not desktop capture
            }
            Check(hr,"Create BGRA D3D11 device");
            dxgi=Query(device,DxgiDevice);
            Check(CreateDirect3D11DeviceFromDXGIDevice(dxgi,out inspectable),"Wrap D3D11 device for Windows Runtime");
            winDevice=Query(inspectable,WinRtDevice);
            poolFactory=Factory("Windows.Graphics.Capture.Direct3D11CaptureFramePool",PoolStatics2);
            Check(((delegate* unmanaged[Stdcall]<nint,nint,uint,int,SizeInt32,nint*,int>)Slot(poolFactory,6))(poolFactory,winDevice,Bgra8,2,size,&pool),"Create free-threaded capture pool");
            Check(((delegate* unmanaged[Stdcall]<nint,nint,nint*,int>)Slot(pool,10))(pool,item,&session),"Create window capture session");
            // Keep Windows' normal capture border; omit the optional system cursor.
            if(TryQuery(session,CursorControl,out cursor))
                Check(((delegate* unmanaged[Stdcall]<nint,byte,int>)Slot(cursor,7))(cursor,0),"Disable cursor capture");
            checkScope();
            Check(((delegate* unmanaged[Stdcall]<nint,int>)Slot(session,6))(session),"Start capture");
            var clock = Stopwatch.StartNew();
            long lastFrame = -1000;
            long lastArrival = 0;
            while (true)
            {
                checkScope();
                int interval = 1000 / Math.Clamp(frameRate(), 5, 30);
                if (clock.ElapsedMilliseconds - lastFrame < interval)
                {
                    ct.WaitHandle.WaitOne(5);
                    continue;
                }
                // Drain the two-slot native pool so readback uses the newest available frame.
                for (int slot = 0; slot < 2; slot++)
                {
                    nint next = 0;
                    Check(((delegate* unmanaged[Stdcall]<nint,nint*,int>)Slot(pool,7))(pool,&next),"Get next captured frame");
                    if (next == 0) break;
                    CloseAndRelease(ref frame);
                    frame = next;
                }
                if (frame == 0)
                {
                    // Static windows may stop producing new frames once the first has arrived.
                    if (lastArrival == 0 && clock.ElapsedMilliseconds > 2500)
                        throw new TimeoutException("Windows Graphics Capture did not return its first frame.");
                    ct.WaitHandle.WaitOne(8);
                    continue;
                }
                lastArrival = Math.Max(1, clock.ElapsedMilliseconds);
                SizeInt32 content = default;
                Check(((delegate* unmanaged[Stdcall]<nint,SizeInt32*,int>)Slot(frame,8))(frame,&content),"Read captured frame size");
                ValidateSize(content);
                if (content.Width != size.Width || content.Height != size.Height)
                {
                    CloseAndRelease(ref frame);
                    Check(((delegate* unmanaged[Stdcall]<nint,nint,uint,int,SizeInt32,int>)Slot(pool,6))(pool,winDevice,Bgra8,2,content),"Resize capture pool");
                    size = content;
                    continue;
                }
                var at = DateTimeOffset.UtcNow;
                long systemRelativeTicks = 0;
                int timingResult = ((delegate* unmanaged[Stdcall]<nint,long*,int>)Slot(frame,7))(frame,&systemRelativeTicks);
                double elapsed = Stopwatch.GetTimestamp() * (1000d / Stopwatch.Frequency) - systemRelativeTicks / 10000d;
                double? compositorDelay = timingResult >= 0 && systemRelativeTicks > 0 && elapsed is >= 0 and < 10000 ? elapsed : null;
                if (compositorDelay is { } delay) at = at.AddMilliseconds(-delay);
                var readback = Stopwatch.StartNew();
                var geometry = geometryFor(++frameId, at, size.Width, size.Height);
                var image = ReadPixels(device, context, frame, ref staging, ref stagingDesc, checkScope, ct);
                CloseAndRelease(ref frame);
                try
                {
                    checkScope();
                    if (geometry == geometryFor(frameId, at, size.Width, size.Height))
                        onFrame(new CapturedFrame(image, geometry, readback.Elapsed.TotalMilliseconds, compositorDelay));
                    else image.Dispose();
                }
                catch { image.Dispose(); throw; }
                lastFrame = clock.ElapsedMilliseconds;
            }
        }
        finally
        {
            CloseAndRelease(ref frame);
            CloseAndRelease(ref session);
            CloseAndRelease(ref pool);
            Release(ref cursor); Release(ref poolFactory);Release(ref winDevice);Release(ref inspectable);
            Release(ref staging);Release(ref dxgi);Release(ref context);Release(ref device);Release(ref item);Release(ref factory);Release(ref support);
            RoUninitialize();
        }
    }
    private static Bitmap ReadPixels(nint device,nint context,nint frame, ref nint staging, ref TextureDesc stagingDesc, Action checkScope, CancellationToken ct)
    {
        nint surface=0,access=0,texture=0;
        bool mapped=false;
        try
        {
            SizeInt32 content=default;
            Check(((delegate* unmanaged[Stdcall]<nint,SizeInt32*,int>)Slot(frame,8))(frame,&content),"Read captured frame size");
            ValidateSize(content);
            Check(((delegate* unmanaged[Stdcall]<nint,nint*,int>)Slot(frame,6))(frame,&surface),"Read captured surface");
            access=Query(surface,DxgiAccess);
            Guid textureId=Texture2D;
            Check(((delegate* unmanaged[Stdcall]<nint,Guid*,nint*,int>)Slot(access,3))(access,&textureId,&texture),"Get D3D11 capture texture");
            TextureDesc desc=default;
            ((delegate* unmanaged[Stdcall]<nint,TextureDesc*,void>)Slot(texture,10))(texture,&desc);
            if(desc.Format!=Bgra8 || desc.Width<(uint)content.Width || desc.Height<(uint)content.Height ||
               desc.Width==0 || desc.Height==0 || (ulong)desc.Width*desc.Height>MaxPixels ||
               desc.MipLevels!=1 || desc.ArraySize!=1 || desc.SampleCount!=1)
                throw new InvalidOperationException("Unexpected capture texture; retry if the target was resized.");
            desc.Usage=3; // D3D11_USAGE_STAGING
            desc.BindFlags=0;desc.CpuAccess=0x20000;desc.MiscFlags=0; // D3D11_CPU_ACCESS_READ
            if (staging == 0 || stagingDesc.Width != desc.Width || stagingDesc.Height != desc.Height)
            {
                Release(ref staging);
                nint replacement = 0;
                int hr = ((delegate* unmanaged[Stdcall]<nint,TextureDesc*,nint,nint*,int>)Slot(device,5))
                    (device, &desc, 0, &replacement);
                staging = replacement;
                Check(hr, "Create staging texture");
                stagingDesc = desc;
            }
            ((delegate* unmanaged[Stdcall]<nint,nint,nint,void>)Slot(context,47))(context,staging,texture);
            var clock=Stopwatch.StartNew();
            MappedResource map=default;
            while(true)
            {
                checkScope();
                int hr=((delegate* unmanaged[Stdcall]<nint,nint,uint,uint,uint,MappedResource*,int>)Slot(context,14))(context,staging,0,1,0x100000,&map);
                if(hr!=StillDrawing){Check(hr,"Map staging texture");mapped=true;break;}
                if(clock.ElapsedMilliseconds>500)throw new TimeoutException("GPU readback timed out.");
                ct.WaitHandle.WaitOne(5);
            }
            int rowBytes=checked(content.Width*4);
            if(map.Data==0||map.RowPitch<(uint)rowBytes)throw new InvalidOperationException("Invalid GPU readback.");
            var bitmap=new Bitmap(content.Width,content.Height,PixelFormat.Format32bppRgb);
            try
            {
                var data=bitmap.LockBits(new Rectangle(0,0,content.Width,content.Height),ImageLockMode.WriteOnly,PixelFormat.Format32bppRgb);
                try
                {
                    if(Math.Abs((long)data.Stride)<rowBytes)throw new InvalidOperationException("Invalid bitmap stride.");
                    for(int y=0;y<content.Height;y++)
                    {
                        if((y&31)==0)checkScope();
                        Buffer.MemoryCopy((byte*)map.Data+(long)y*map.RowPitch,(byte*)data.Scan0+(long)y*data.Stride,Math.Abs((long)data.Stride),rowBytes);
                    }
                }
                finally {bitmap.UnlockBits(data);}
                return bitmap;
            }
            catch {bitmap.Dispose();throw;}
        }
        finally
        {
            if(mapped)((delegate* unmanaged[Stdcall]<nint,nint,uint,void>)Slot(context,15))(context,staging,0);
            Release(ref texture);Release(ref access);Release(ref surface);
        }
    }
    private static void CheckScope(WindowChoice w,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if(!Desktop.IsCurrent(w))throw new ForegroundLostException();
    }
    private sealed class ForegroundLostException : Exception;
    private static void ValidateSize(SizeInt32 s)
    {
        if(s.Width<=0||s.Height<=0||(long)s.Width*s.Height>MaxPixels)
            throw new InvalidOperationException("Capture dimensions are unavailable or exceed the limit.");
    }
    private static nint Factory(string className, Guid iid)
    {
        Check(WindowsCreateString(className,(uint)className.Length,out nint name),"Create Windows Runtime class name");
        try { Check(RoGetActivationFactory(name,ref iid,out nint p),"Activate "+className);return p; }
        finally {WindowsDeleteString(name);}
    }
    private static nint Query(nint p,Guid iid)
    {
        nint result=0;
        Check(((delegate* unmanaged[Stdcall]<nint,Guid*,nint*,int>)Slot(p,0))(p,&iid,&result),"Query native interface "+iid);
        return result;
    }
    private static bool TryQuery(nint p,Guid iid,out nint result)
    {
        nint q=0;int hr=((delegate* unmanaged[Stdcall]<nint,Guid*,nint*,int>)Slot(p,0))(p,&iid,&q);
        result=q;return hr>=0&&q!=0;
    }
    private static void CloseAndRelease(ref nint p)
    {
        if(p!=0&&TryQuery(p,Closable,out var close))
        {
            try { _=((delegate* unmanaged[Stdcall]<nint,int>)Slot(close,6))(close); }
            finally {Release(ref close);}
        }
        Release(ref p);
    }
    private static void Release(ref nint p)
    {
        if(p==0)return;
        ((delegate* unmanaged[Stdcall]<nint,uint>)Slot(p,2))(p);p=0;
    }
    private static nint Slot(nint p,int index)
    {
        if(p==0)throw new InvalidOperationException("Native capture interface unavailable.");
        return (*(nint**)p)[index];
    }
    private static void Check(int hr,string operation)
    {
        if(hr<0)throw new COMException(operation+" failed (0x"+hr.ToString("X8")+").",hr);
    }
    [StructLayout(LayoutKind.Sequential)] private struct SizeInt32 { public int Width,Height; }
    [StructLayout(LayoutKind.Sequential)] private struct TextureDesc
    {
        public uint Width,Height,MipLevels,ArraySize,Format,SampleCount,SampleQuality,Usage,BindFlags,CpuAccess,MiscFlags;
    }
    [StructLayout(LayoutKind.Sequential)] private struct MappedResource { public nint Data;public uint RowPitch,DepthPitch; }
    [DllImport("combase.dll")] private static extern int RoInitialize(uint type);
    [DllImport("combase.dll")] private static extern void RoUninitialize();
    [DllImport("combase.dll",CharSet=CharSet.Unicode)] private static extern int WindowsCreateString(string source,uint length,out nint result);
    [DllImport("combase.dll")] private static extern int WindowsDeleteString(nint value);
    [DllImport("combase.dll")] private static extern int RoGetActivationFactory(nint name,ref Guid iid,out nint result);
    [DllImport("d3d11.dll")] private static extern int D3D11CreateDevice(nint adapter,uint driver,nint software,uint flags,nint featureLevels,uint count,uint sdk,out nint device,out uint featureLevel,out nint context);
    [DllImport("d3d11.dll")] private static extern int CreateDirect3D11DeviceFromDXGIDevice(nint dxgi,out nint graphicsDevice);
}
