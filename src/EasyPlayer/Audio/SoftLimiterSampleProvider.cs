using NAudio.Wave;

namespace EasyPlayer.Audio;

/// <summary>
/// Real-time soft-clipping limiter to prevent harsh digital clipping during 200% boost or multi-track mixing.
/// </summary>
public sealed class SoftLimiterSampleProvider : ISampleProvider
{
    private const float Threshold = 0.85f;
    private const float Headroom = 1.0f - Threshold;

    private readonly ISampleProvider _source;
    private float _peakLevel;

    public WaveFormat WaveFormat => _source.WaveFormat;
    public float PeakLevel => Volatile.Read(ref _peakLevel);

    public SoftLimiterSampleProvider(ISampleProvider source)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
    }

    public int Read(float[] buffer, int offset, int count)
    {
        int read = _source.Read(buffer, offset, count);
        float blockPeak = 0f;

        for (int i = 0; i < read; i++)
        {
            float s = buffer[offset + i];
            float abs = MathF.Abs(s);

            if (abs > Threshold)
            {
                float excess = (abs - Threshold) / Headroom;
                float limited = Threshold + Headroom * MathF.Tanh(excess);
                s = s >= 0f ? limited : -limited;
                abs = limited;
            }

            buffer[offset + i] = s;
            if (abs > blockPeak)
                blockPeak = abs;
        }

        // Smooth decay for meter visualization
        float prev = Volatile.Read(ref _peakLevel);
        float next = blockPeak > prev ? blockPeak : (prev * 0.85f + blockPeak * 0.15f);
        Volatile.Write(ref _peakLevel, Math.Clamp(next, 0f, 1f));

        return read;
    }
}
