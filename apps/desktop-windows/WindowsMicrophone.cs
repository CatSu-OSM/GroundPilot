using System.Runtime.InteropServices;
using GroundPilot.Core;

namespace GroundPilot.Windows;

// WinMM's mapper performs device-format conversion to 16 kHz, 16-bit mono.
internal sealed class WindowsMicrophone : IAudioCaptureProvider
{
    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    private struct Caps
    {
        public ushort Manufacturer, Product;
        public uint Driver;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string Name;
        public uint Formats;
        public ushort Channels, Reserved;
    }
    [StructLayout(LayoutKind.Sequential,Pack=2)]
    private struct Format
    {
        public ushort Tag,Channels;
        public uint Rate,Bytes;
        public ushort Align,Bits,Extra;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        public nint Data;
        public uint Size,Recorded;
        public nuint User;
        public uint Flags,Loops;
        public nint Next,Reserved;
    }
    private const string Lib="winmm.dll";
    [DllImport(Lib)] private static extern uint waveInGetNumDevs();
    [DllImport(Lib)] private static extern uint waveInGetDevCapsW(nuint id,out Caps caps,int size);
    [DllImport(Lib)] private static extern uint waveInOpen(out nint handle,uint id,ref Format format,nint signal,nint user,uint flags);
    [DllImport(Lib)] private static extern uint waveInPrepareHeader(nint handle,nint header,int size);
    [DllImport(Lib)] private static extern uint waveInAddBuffer(nint handle,nint header,int size);
    [DllImport(Lib)] private static extern uint waveInUnprepareHeader(nint handle,nint header,int size);
    [DllImport(Lib)] private static extern uint waveInStart(nint handle);
    [DllImport(Lib)] private static extern uint waveInReset(nint handle);
    [DllImport(Lib)] private static extern uint waveInClose(nint handle);
    private static void Check(uint result)
    {
        if(result!=0) throw new IOException($"Microphone unavailable (WinMM {result}). Check permissions or select another input.");
    }
    public IReadOnlyList<AudioDevice> Devices()
    {
        List<AudioDevice> devices=[new(-1,"Windows default")];
        uint count=waveInGetNumDevs();
        for(uint i=0;i<count;i++)
            if(waveInGetDevCapsW(i,out var caps,Marshal.SizeOf<Caps>())==0)
                devices.Add(new((int)i,$"{i+1}. {caps.Name}"));
        return devices;
    }
    public Task CaptureAsync(AudioDevice device,Action<short[]> frame,CancellationToken token) =>
        Task.Run(()=>Capture(device,frame,token),token);

    private void Capture(AudioDevice device,Action<short[]> frame,CancellationToken token)
    {
        if(!Devices().Contains(device)) throw new IOException("Input changed. Select the microphone again.");
        using var signal=new AutoResetEvent(false);
        var format=new Format{Tag=1,Channels=1,Rate=16000,Bytes=32000,Align=2,Bits=16};
        int size=Marshal.SizeOf<Header>();
        const int bytes=2*SpeechSegments.FrameLength;
        var buffers=new List<nint>();
        token.ThrowIfCancellationRequested();
        Check(waveInOpen(out var handle,unchecked((uint)device.Id),ref format,signal.SafeWaitHandle.DangerousGetHandle(),0,0x50000));
        try
        {
            for(int i=0;i<8;i++)
            {
                nint ptr=Marshal.AllocHGlobal(size+bytes);
                buffers.Add(ptr);
                Marshal.StructureToPtr(new Header{Data=ptr+size,Size=bytes},ptr,false);
                Check(waveInPrepareHeader(handle,ptr,size));
                Check(waveInAddBuffer(handle,ptr,size));
            }
            token.ThrowIfCancellationRequested();
            Check(waveInStart(handle));
            int index=0;
            WaitHandle[] waits=[token.WaitHandle,signal];
            long last=Environment.TickCount64;
            while(!token.IsCancellationRequested)
            {
                nint ptr=buffers[index];
                var header=Marshal.PtrToStructure<Header>(ptr);
                if((header.Flags&1)==0)
                {
                    if(Environment.TickCount64-last>2000) throw new IOException("Microphone stopped. Reconnect and enable again.");
                    WaitHandle.WaitAny(waits,200);
                    continue;
                }
                if(header.Recorded!=bytes) throw new IOException("Incomplete audio frame. Reconnect input.");
                last=Environment.TickCount64;
                short[] block=new short[SpeechSegments.FrameLength];
                Marshal.Copy(header.Data,block,0,block.Length);
                Check(waveInAddBuffer(handle,ptr,size));
                index=(index+1)%buffers.Count;
                if(!token.IsCancellationRequested) frame(block);
            }
        }
        finally
        {
            waveInReset(handle);
            foreach(nint ptr in buffers) waveInUnprepareHeader(handle,ptr,size);
            waveInClose(handle);
            foreach(nint ptr in buffers) Marshal.FreeHGlobal(ptr);
        }
    }
}
