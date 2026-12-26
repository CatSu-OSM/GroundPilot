namespace GroundPilot.Core;

public sealed class SpeechSegments : IVoiceActivityDetector
{
    private const int PreludeFrames = 12;
    private const int StartFrames = 4;
    private const int MinimumSpeechFrames = 8;
    private const int EndFrames = 29;
    internal const int MaxFrames = 600;
    public const int FrameLength = 320;
    public bool Active => frames>0;
    public double Level { get; private set; }
    public short[]? Snapshot() => speechFrames >= MinimumSpeechFrames && Active ? utterance[..(frames*FrameLength)] : null;
    private readonly short[] prelude = new short[PreludeFrames * FrameLength];
    private readonly short[] utterance = new short[MaxFrames * FrameLength];
    private int preludeNext;
    private int preludeCount;
    private int frames;
    private int speechFrames;
    private int quietFrames;
    private double noise = 0.002;

    public short[]? Add(short[] frame)
    {
        if (frame.Length != FrameLength) throw new ArgumentException("Expected 20 ms mono PCM.");
        double squares = 0;
        foreach (short value in frame)
        {
            double sample = value / 32768.0;
            squares += sample * sample;
        }
        double rms = Level = Math.Sqrt(squares / FrameLength);
        bool voiced = rms > Math.Max(0.0038, noise * (frames == 0 ? 3.0 : 2.0));
        if (frames == 0)
        {
            frame.CopyTo(prelude, preludeNext * FrameLength);
            preludeNext = (preludeNext + 1) % PreludeFrames;
            preludeCount = Math.Min(preludeCount + 1, PreludeFrames);
            speechFrames = voiced ? speechFrames + 1 : 0;
            if (speechFrames < StartFrames)
            {
                if (!voiced || speechFrames == 1)
                    noise = noise * 0.985 + Math.Min(rms, noise * 2) * 0.015;
                return null;
            }

            int first = (preludeNext - preludeCount + PreludeFrames) % PreludeFrames;
            for (int index = 0; index < preludeCount; index++)
            {
                int from = ((first + index) % PreludeFrames) * FrameLength;
                Array.Copy(prelude, from, utterance, index * FrameLength, FrameLength);
            }
            frames = preludeCount;
            return null;
        }

        frame.CopyTo(utterance, frames * FrameLength);
        frames++;
        if (voiced)
            speechFrames++;
        quietFrames = voiced ? 0 : quietFrames + 1;
        if (quietFrames < EndFrames && frames < MaxFrames)
            return null;

        int length = frames - Math.Max(0, quietFrames - 10);
        short[]? phrase = frames < MaxFrames && speechFrames >= MinimumSpeechFrames ? utterance[..(length * FrameLength)] : null;
        frames = speechFrames = quietFrames = preludeCount = preludeNext = 0;
        return phrase;
    }
}
