#nullable enable
using System;
using NAudio.Wave;
using NVorbis;

namespace TerhonZen.Core.Audio;

/// <summary>
/// Studio-grade equal-power A/B crossfade loop provider (cos / sin, cos^2 + sin^2 = 1)
/// for OGG Vorbis soundscapes. Guarantees sample-continuous, click-free, dip-free looping
/// at 44.1 kHz stereo IEEE float.
/// </summary>
public sealed class EqualPowerLoopSampleProvider : ISampleProvider
{
    public const int TargetSampleRate = 44100;
    public const int MaxCrossfadeMs = 3500;
    public const int MinDurationForCrossfadeMs = 400;

    private readonly float[] _stereoPcm;
    private readonly int _totalFrames;
    private readonly int _crossfadeFrames;
    private readonly int _bodyFrames;
    private int _framePos;

    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(TargetSampleRate, 2);
    public int TotalFrames => _totalFrames;
    public int CrossfadeFrames => _crossfadeFrames;

    public EqualPowerLoopSampleProvider(string oggFilePath)
    {
        _stereoPcm = DecodeToStereo44100(oggFilePath);
        _totalFrames = _stereoPcm.Length / 2;
        if (_totalFrames <= 0)
            throw new InvalidOperationException($"OGG file '{oggFilePath}' decoded to 0 frames.");

        var durationMs = (long)_totalFrames * 1000L / TargetSampleRate;
        var xfadeMs = ComputeLoopCrossfadeMs(durationMs);
        _crossfadeFrames = (int)Math.Clamp((long)xfadeMs * TargetSampleRate / 1000L, 0L, _totalFrames / 3L);
        _bodyFrames = Math.Max(1, _totalFrames - _crossfadeFrames);
        _framePos = 0;
    }

    public EqualPowerLoopSampleProvider(float[] stereoPcm44100)
    {
        if (stereoPcm44100.Length < 2 || stereoPcm44100.Length % 2 != 0)
            throw new ArgumentException("PCM buffer must contain non-empty interleaved stereo samples.", nameof(stereoPcm44100));

        _stereoPcm = stereoPcm44100;
        _totalFrames = _stereoPcm.Length / 2;
        var durationMs = (long)_totalFrames * 1000L / TargetSampleRate;
        var xfadeMs = ComputeLoopCrossfadeMs(durationMs);
        _crossfadeFrames = (int)Math.Clamp((long)xfadeMs * TargetSampleRate / 1000L, 0L, _totalFrames / 3L);
        _bodyFrames = Math.Max(1, _totalFrames - _crossfadeFrames);
        _framePos = 0;
    }

    public static long ComputeLoopCrossfadeMs(long durationMs)
    {
        if (durationMs <= MinDurationForCrossfadeMs) return 0L;
        return Math.Min(MaxCrossfadeMs, durationMs / 4L);
    }

    public int Read(float[] buffer, int offset, int count)
    {
        var framesRequested = count / 2;
        var outIdx = offset;

        for (var f = 0; f < framesRequested; f++)
        {
            float l, r;

            if (_crossfadeFrames > 0 && _framePos >= _bodyFrames - _crossfadeFrames)
            {
                // Equal-power A/B overlap zone: tail of track fades out with cos(u * pi/2),
                // head of track [0.._crossfadeFrames) fades in with sin(u * pi/2).
                var k = _framePos - (_bodyFrames - _crossfadeFrames);
                var u = (double)k / _crossfadeFrames;
                var angle = u * (Math.PI * 0.5);
                var fadeOut = (float)Math.Cos(angle);
                var fadeIn = (float)Math.Sin(angle);

                var tailIdx = _framePos * 2;
                var headIdx = k * 2;
                l = CrossfadeMixerSampleProvider.SoftLimit(_stereoPcm[tailIdx] * fadeOut + _stereoPcm[headIdx] * fadeIn, knee: 0.90, ceiling: 0.98);
                r = CrossfadeMixerSampleProvider.SoftLimit(_stereoPcm[tailIdx + 1] * fadeOut + _stereoPcm[headIdx + 1] * fadeIn, knee: 0.90, ceiling: 0.98);
            }
            else
            {
                var idx = _framePos * 2;
                l = _stereoPcm[idx];
                r = _stereoPcm[idx + 1];
            }

            buffer[outIdx++] = l;
            buffer[outIdx++] = r;

            _framePos++;
            if (_framePos >= _bodyFrames)
            {
                // Seamless continuation right after the faded-in head region
                _framePos = _crossfadeFrames;
            }
        }

        return framesRequested * 2;
    }

    public static float[] DecodeToStereo44100(string oggFilePath)
    {
        using var reader = new VorbisReader(oggFilePath);
        var srcRate = reader.SampleRate;
        var srcChannels = reader.Channels;
        var estSamples = (int)Math.Min(int.MaxValue / 4, Math.Max(4096, reader.TotalSamples * srcChannels));
        var raw = new float[estSamples];
        var totalRead = 0;
        var chunk = new float[16384];

        while (true)
        {
            var n = reader.ReadSamples(chunk, 0, chunk.Length);
            if (n <= 0) break;
            if (totalRead + n > raw.Length)
            {
                Array.Resize(ref raw, Math.Max(raw.Length * 2, totalRead + n));
            }
            Array.Copy(chunk, 0, raw, totalRead, n);
            totalRead += n;
        }

        var srcFrames = totalRead / srcChannels;
        var stereo = new float[srcFrames * 2];
        if (srcChannels == 1)
        {
            for (var i = 0; i < srcFrames; i++)
            {
                var s = raw[i];
                stereo[i * 2] = s;
                stereo[i * 2 + 1] = s;
            }
        }
        else
        {
            for (var i = 0; i < srcFrames; i++)
            {
                stereo[i * 2] = raw[i * srcChannels];
                stereo[i * 2 + 1] = raw[i * srcChannels + 1];
            }
        }

        if (srcRate == TargetSampleRate)
            return stereo;

        // Clean linear resampling to 44.1 kHz
        var dstFrames = (int)Math.Max(1, Math.Round((double)srcFrames * TargetSampleRate / srcRate));
        var resampled = new float[dstFrames * 2];
        var ratio = (double)(srcFrames - 1) / Math.Max(1, dstFrames - 1);
        for (var i = 0; i < dstFrames; i++)
        {
            var pos = i * ratio;
            var idx0 = (int)pos;
            var idx1 = Math.Min(srcFrames - 1, idx0 + 1);
            var frac = (float)(pos - idx0);
            resampled[i * 2] = stereo[idx0 * 2] * (1f - frac) + stereo[idx1 * 2] * frac;
            resampled[i * 2 + 1] = stereo[idx0 * 2 + 1] * (1f - frac) + stereo[idx1 * 2 + 1] * frac;
        }
        return resampled;
    }
}
