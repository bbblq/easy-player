using NAudio.Wave;

namespace EasyPlayer.Audio;

/// <summary>
/// Normalizes any channel count (mono or multichannel) to 2-channel stereo IEEE float.
/// </summary>
public sealed class StereoNormalizerSampleProvider : ISampleProvider
{
    private readonly ISampleProvider _source;
    private readonly int _sourceChannels;
    private float[] _sourceBuffer = Array.Empty<float>();

    public WaveFormat WaveFormat { get; }

    public StereoNormalizerSampleProvider(ISampleProvider source)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _sourceChannels = source.WaveFormat.Channels;
        if (_sourceChannels < 1)
            throw new ArgumentOutOfRangeException(nameof(source), "Source must have at least 1 channel.");

        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(source.WaveFormat.SampleRate, 2);
    }

    public int Read(float[] buffer, int offset, int count)
    {
        if (_sourceChannels == 2)
        {
            return _source.Read(buffer, offset, count);
        }

        int framesRequested = count / 2;
        if (framesRequested <= 0)
            return 0;

        int sourceSamplesNeeded = framesRequested * _sourceChannels;
        if (_sourceBuffer.Length < sourceSamplesNeeded)
        {
            _sourceBuffer = new float[sourceSamplesNeeded];
        }

        int sourceSamplesRead = _source.Read(_sourceBuffer, 0, sourceSamplesNeeded);
        int framesRead = sourceSamplesRead / _sourceChannels;

        if (_sourceChannels == 1)
        {
            for (int f = 0; f < framesRead; f++)
            {
                float sample = _sourceBuffer[f];
                int dst = offset + (f * 2);
                buffer[dst] = sample;
                buffer[dst + 1] = sample;
            }
        }
        else
        {
            for (int f = 0; f < framesRead; f++)
            {
                int src = f * _sourceChannels;
                int dst = offset + (f * 2);
                // Preserve front L/R and gently fold center channel if >= 3 channels
                float left = _sourceBuffer[src];
                float right = _sourceBuffer[src + 1];
                if (_sourceChannels >= 3)
                {
                    float center = _sourceBuffer[src + 2] * 0.7071f;
                    left += center;
                    right += center;
                }
                buffer[dst] = left;
                buffer[dst + 1] = right;
            }
        }

        return framesRead * 2;
    }
}
