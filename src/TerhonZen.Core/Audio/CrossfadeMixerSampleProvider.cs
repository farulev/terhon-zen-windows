#nullable enable
using System;
using System.Collections.Generic;
using NAudio.Wave;

namespace TerhonZen.Core.Audio;

/// <summary>
/// Thread-safe stereo 44.1 kHz real-time mixer providing silky cosine-eased crossfades between
/// soundscapes, studio headroom gain staging, transparent C1 soft-knee limiting (zero distortion
/// in normal playback, zero hard clipping during overlaps), and a gentle meditation completion bell.
/// </summary>
public sealed class CrossfadeMixerSampleProvider : ISampleProvider
{
    public const int SampleRate = 44100;
    public const int DefaultFadeInMs = 800;
    public const int DefaultFadeOutMs = 700;
    public const int CrossfadeInMs = 900;
    public const int CrossfadeOutMs = 1050;

    /// <summary>
    /// Clean studio headroom (-2.16 dB) so full-scale OGG tracks and overlapping crossfades stay
    /// in the 100% linear sweet spot while users control loudness via Windows system volume.
    /// </summary>
    public const float OutputHeadroomGain = 0.78f;
    public const double SoftLimitKnee = 0.84;
    public const double SoftLimitCeiling = 0.94;

    private sealed class Voice
    {
        public required ISampleProvider Source { get; init; }
        public double FadeInSamples { get; init; }
        public long SamplesPlayed { get; set; }
        public bool FadingOut { get; set; }
        public double FadeOutSamples { get; set; }
        public double FadeOutProgress { get; set; }
        public double FadeOutStartGain { get; set; } = 1.0;
        public bool Done { get; set; }
    }

    private readonly object _lock = new();
    private readonly List<Voice> _voices = new();
    private float[] _scratch = new float[8192];
    private float _targetVolume = 1.0f;
    private float _currentVolume = 1.0f;
    private bool _muted;

    // Gentle singing bowl completion bell state
    private long _bellSample = -1;
    private const long BellDurationSamples = SampleRate * 7;

    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(SampleRate, 2);

    public float MasterVolume
    {
        get { lock (_lock) return _targetVolume; }
        set { lock (_lock) _targetVolume = Math.Clamp(value, 0f, 1f); }
    }

    public bool IsMuted
    {
        get { lock (_lock) return _muted; }
        set { lock (_lock) _muted = value; }
    }

    public ScienceDspSampleProvider? ActiveDspProvider
    {
        get
        {
            lock (_lock)
            {
                for (var i = _voices.Count - 1; i >= 0; i--)
                {
                    if (!_voices[i].FadingOut && _voices[i].Source is ScienceDspSampleProvider dsp)
                        return dsp;
                }
                return null;
            }
        }
    }

    /// <summary>
    /// Transparent C1-continuous soft-knee safety limiter:
    /// - Strictly linear (zero harmonic distortion) for |sample| &lt;= knee.
    /// - Smoothly saturates toward ceiling above knee so output never clips or exceeds ceiling.
    /// </summary>
    public static float SoftLimit(double sample, double knee = SoftLimitKnee, double ceiling = SoftLimitCeiling)
    {
        if (double.IsNaN(sample) || double.IsInfinity(sample))
            return 0f;

        var abs = Math.Abs(sample);
        if (abs <= knee)
            return (float)sample;

        var range = Math.Max(1e-6, ceiling - knee);
        var limited = knee + range * Math.Tanh((abs - knee) / range);
        return (float)Math.CopySign(limited, sample);
    }

    public void SwitchTo(ISampleProvider newSource, bool crossfade = true)
    {
        lock (_lock)
        {
            var outMs = crossfade ? CrossfadeOutMs : DefaultFadeOutMs;
            var inMs = crossfade ? CrossfadeInMs : DefaultFadeInMs;

            foreach (var v in _voices)
            {
                if (!v.FadingOut)
                {
                    v.FadingOut = true;
                    v.FadeOutSamples = Math.Max(1.0, SampleRate * (outMs / 1000.0));
                    v.FadeOutProgress = 0.0;
                    v.FadeOutStartGain = CurrentFadeInGain(v);
                }
            }

            // Keep at most 2 fading voices to stay ultra-lightweight
            while (_voices.Count > 2)
                _voices.RemoveAt(0);

            _voices.Add(new Voice
            {
                Source = newSource,
                FadeInSamples = Math.Max(1.0, SampleRate * (inMs / 1000.0)),
            });
        }
    }

    public void FadeOutAll(int fadeOutMs = DefaultFadeOutMs)
    {
        lock (_lock)
        {
            foreach (var v in _voices)
            {
                if (!v.FadingOut)
                {
                    v.FadingOut = true;
                    v.FadeOutSamples = Math.Max(1.0, SampleRate * (fadeOutMs / 1000.0));
                    v.FadeOutProgress = 0.0;
                    v.FadeOutStartGain = CurrentFadeInGain(v);
                }
            }
        }
    }

    public void TriggerCompletionBell()
    {
        lock (_lock)
        {
            _bellSample = 0;
        }
    }

    public int Read(float[] buffer, int offset, int count)
    {
        Array.Clear(buffer, offset, count);
        var frames = count / 2;

        lock (_lock)
        {
            if (_scratch.Length < count)
                _scratch = new float[count];

            for (var vIdx = _voices.Count - 1; vIdx >= 0; vIdx--)
            {
                var voice = _voices[vIdx];
                var read = voice.Source.Read(_scratch, 0, count);
                var readFrames = read / 2;

                for (var f = 0; f < readFrames; f++)
                {
                    double env;
                    if (voice.FadingOut)
                    {
                        voice.FadeOutProgress += 1.0 / voice.FadeOutSamples;
                        if (voice.FadeOutProgress >= 1.0)
                        {
                            voice.Done = true;
                            break;
                        }
                        var cosineOut = 0.5 * (1.0 + Math.Cos(Math.PI * voice.FadeOutProgress));
                        env = voice.FadeOutStartGain * cosineOut;
                    }
                    else
                    {
                        env = CurrentFadeInGain(voice);
                    }

                    voice.SamplesPlayed++;
                    var o = offset + f * 2;
                    buffer[o] += (float)(_scratch[f * 2] * env);
                    buffer[o + 1] += (float)(_scratch[f * 2 + 1] * env);
                }

                if (voice.Done)
                    _voices.RemoveAt(vIdx);
            }

            // Apply smooth master gain with studio headroom + optional completion bell
            var targetVol = _muted ? 0f : _targetVolume;
            var volStep = (targetVol - _currentVolume) / Math.Max(1, frames);

            for (var f = 0; f < frames; f++)
            {
                _currentVolume += volStep;
                var gain = _currentVolume * OutputHeadroomGain;
                var o = offset + f * 2;
                double l = buffer[o] * gain;
                double r = buffer[o + 1] * gain;

                if (_bellSample >= 0 && _bellSample < BellDurationSamples)
                {
                    var bt = (double)_bellSample / SampleRate;
                    var attack = Math.Min(1.0, bt / 0.015);
                    var bell = attack * 0.35 * (
                        0.55 * Math.Exp(-bt * 0.55) * Math.Sin(2.0 * Math.PI * 220.0 * bt) +
                        0.30 * Math.Exp(-bt * 1.10) * Math.Sin(2.0 * Math.PI * 606.3 * bt) +
                        0.15 * Math.Exp(-bt * 1.95) * Math.Sin(2.0 * Math.PI * 1188.9 * bt));
                    var bellVol = Math.Max(0.25f, _targetVolume) * OutputHeadroomGain;
                    l += bell * bellVol;
                    r += bell * bellVol * 0.96;
                    _bellSample++;
                    if (_bellSample >= BellDurationSamples) _bellSample = -1;
                }

                buffer[o] = SoftLimit(l);
                buffer[o + 1] = SoftLimit(r);
            }
        }

        return frames * 2;
    }

    private static double CurrentFadeInGain(Voice v)
    {
        if (v.SamplesPlayed >= v.FadeInSamples) return 1.0;
        var p = v.SamplesPlayed / v.FadeInSamples;
        return 0.5 - 0.5 * Math.Cos(Math.PI * p);
    }
}
