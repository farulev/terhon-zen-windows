#nullable enable
using System;
using NAudio.Wave;
using TerhonZen.Core.Catalog;
using TerhonZen.Core.Localization;

namespace TerhonZen.Core.Audio;

/// <summary>
/// Faithful real-time stereo 44.1 kHz DSP synthesizer for all 33 science-backed meditation,
/// binaural, solfeggio, calibrated noise, and breathing pacer modes from Terhon Zen v1.0.17.
/// </summary>
public sealed class ScienceDspSampleProvider : ISampleProvider
{
    public const int SampleRate = 44100;
    private const double TwoPi = Math.PI * 2.0;

    private readonly DspMode _mode;
    private readonly Random _rng;
    private long _sampleIndex;
    private AppLanguage _language;

    // Paul Kellet pink noise state (L/R)
    private double _pb0L, _pb1L, _pb2L, _pb3L, _pb4L, _pb5L, _pb6L;
    private double _pb0R, _pb1R, _pb2R, _pb3R, _pb4R, _pb5R, _pb6R;
    // Leaky brown noise integrator state (L/R)
    private double _brownL, _brownR;

    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(SampleRate, 2);
    public DspMode Mode => _mode;

    public volatile float BreathLevel;
    public volatile string BreathPhaseLabel = string.Empty;

    public ScienceDspSampleProvider(DspMode mode, AppLanguage language = AppLanguage.Ru, int? seed = null)
    {
        _mode = mode;
        _language = language;
        _rng = seed.HasValue ? new Random(seed.Value) : new Random();
    }

    public void SetLanguage(AppLanguage language) => _language = language;

    public int Read(float[] buffer, int offset, int count)
    {
        var frames = count / 2;
        var idx = offset;

        for (var i = 0; i < frames; i++)
        {
            var t = (double)_sampleIndex / SampleRate;
            ComputeSample(t, out var left, out var right);

            // Soft safety clamp so DSP never clips or produces NaN
            if (double.IsNaN(left) || double.IsInfinity(left)) left = 0.0;
            if (double.IsNaN(right) || double.IsInfinity(right)) right = 0.0;

            buffer[idx++] = CrossfadeMixerSampleProvider.SoftLimit(left, knee: 0.88, ceiling: 0.96);
            buffer[idx++] = CrossfadeMixerSampleProvider.SoftLimit(right, knee: 0.88, ceiling: 0.96);
            _sampleIndex++;
        }

        return frames * 2;
    }

    private void ComputeSample(double t, out double left, out double right)
    {
        switch (_mode)
        {
            case DspMode.ORGANISM:
            {
                var breath1 = 0.72 + 0.28 * Math.Sin(TwoPi * 0.11 * t);
                var breath2 = 0.74 + 0.26 * Math.Sin(TwoPi * 0.13 * t + 1.4);
                var breath3 = 0.72 + 0.28 * Math.Sin(TwoPi * 0.17 * t + 2.8);
                var pulse = 0.88 + 0.12 * (0.5 - 0.5 * Math.Cos(TwoPi * 0.55 * t));

                var lobeC = breath1 * (0.20 * Math.Sin(TwoPi * 65.41 * t) + 0.11 * Math.Sin(TwoPi * 130.81 * t + 0.2) + 0.04 * Math.Sin(TwoPi * 196.23 * t));
                var lobeG = breath2 * (0.18 * Math.Sin(TwoPi * 98.00 * t + 0.5) + 0.10 * Math.Sin(TwoPi * 196.18 * t) + 0.035 * Math.Sin(TwoPi * 294.00 * t));
                var lobeD = breath3 * (0.15 * Math.Sin(TwoPi * 146.83 * t + 1.1) + 0.08 * Math.Sin(TwoPi * 293.84 * t) + 0.03 * Math.Sin(TwoPi * 440.49 * t));

                var shimmerEnv = 0.5 + 0.5 * Math.Sin(TwoPi * 0.045 * t);
                var shimmerL = 0.028 * shimmerEnv * Math.Sin(TwoPi * 392.00 * t);
                var shimmerR = 0.028 * (1.0 - 0.4 * shimmerEnv) * Math.Sin(TwoPi * 440.00 * t + 0.9);

                left = pulse * (lobeC * 0.85 + lobeG * 0.65 + lobeD * 0.35) + shimmerL;
                right = pulse * (lobeC * 0.35 + lobeG * 0.65 + lobeD * 0.85) + shimmerR;
                return;
            }

            case DspMode.DELTA_2HZ:
            {
                var bed = 0.06 * Math.Sin(TwoPi * 68.05 * t) * (0.85 + 0.15 * Math.Sin(TwoPi * 0.06 * t));
                left = 0.30 * Math.Sin(TwoPi * 136.1 * t) + bed;
                right = 0.30 * Math.Sin(TwoPi * 138.1 * t) + bed;
                return;
            }

            case DspMode.THETA_6HZ:
            {
                var bed = 0.06 * Math.Sin(TwoPi * 87.0 * t) * (0.85 + 0.15 * Math.Sin(TwoPi * 0.07 * t));
                left = 0.30 * Math.Sin(TwoPi * 174.0 * t) + bed;
                right = 0.30 * Math.Sin(TwoPi * 180.0 * t) + bed;
                return;
            }

            case DspMode.ALPHA_10HZ:
            {
                var bed = 0.05 * Math.Sin(TwoPi * 108.0 * t) * (0.88 + 0.12 * Math.Sin(TwoPi * 0.08 * t));
                left = 0.28 * Math.Sin(TwoPi * 216.0 * t) + bed;
                right = 0.28 * Math.Sin(TwoPi * 226.0 * t) + bed;
                return;
            }

            case DspMode.GAMMA_40HZ:
            {
                var bed = 0.05 * Math.Sin(TwoPi * 128.0 * t);
                left = 0.24 * Math.Sin(TwoPi * 256.0 * t) + bed;
                right = 0.24 * Math.Sin(TwoPi * 296.0 * t) + bed;
                return;
            }

            case DspMode.DRONE_432HZ:
            {
                var swell = 0.80 + 0.20 * Math.Sin(TwoPi * 0.07 * t);
                var sig = swell * (0.20 * Math.Sin(TwoPi * 216.0 * t) + 0.16 * Math.Sin(TwoPi * 432.0 * t) + 0.05 * Math.Sin(TwoPi * 648.0 * t));
                left = sig;
                right = sig * (0.96 + 0.04 * Math.Sin(TwoPi * 0.11 * t));
                return;
            }

            case DspMode.SOLFEGGIO_528HZ:
            {
                var swell = 0.82 + 0.18 * Math.Sin(TwoPi * 0.08 * t);
                var sig = swell * (0.18 * Math.Sin(TwoPi * 264.0 * t) + 0.16 * Math.Sin(TwoPi * 528.0 * t) + 0.04 * Math.Sin(TwoPi * 792.0 * t));
                left = sig;
                right = sig * (0.97 + 0.03 * Math.Cos(TwoPi * 0.09 * t));
                return;
            }

            case DspMode.OM_136HZ:
            {
                var breath = 0.78 + 0.22 * Math.Sin(TwoPi * 0.09 * t);
                var sig = breath * (
                    0.22 * Math.Sin(TwoPi * 68.05 * t) +
                    0.22 * Math.Sin(TwoPi * 136.10 * t) +
                    0.10 * Math.Sin(TwoPi * 204.15 * t) +
                    0.06 * Math.Sin(TwoPi * 272.20 * t) +
                    0.025 * Math.Sin(TwoPi * 408.30 * t));
                left = sig;
                right = sig * (0.95 + 0.05 * Math.Sin(TwoPi * 0.05 * t));
                return;
            }

            case DspMode.PINK_1F:
            {
                NextPink(out var pL, out var pR);
                left = pL * 0.22;
                right = pR * 0.22;
                return;
            }

            case DspMode.BROWN_1F2:
            {
                NextBrown(out var bL, out var bR);
                left = bL * 0.28;
                right = bR * 0.28;
                return;
            }

            case DspMode.SCHUMANN_783HZ:
            {
                var bed = 0.07 * Math.Sin(TwoPi * 68.05 * t);
                left = 0.28 * Math.Sin(TwoPi * 136.1 * t) + bed;
                right = 0.28 * Math.Sin(TwoPi * 143.93 * t) + bed;
                return;
            }

            case DspMode.ISOCHRONIC_THETA_55HZ:
            {
                var pulse = 0.5 + 0.5 * Math.Sin(TwoPi * 5.5 * t);
                var env = 0.20 + 0.80 * pulse * pulse;
                var sig = 0.22 * env * (0.72 * Math.Sin(TwoPi * 174.0 * t) + 0.28 * Math.Sin(TwoPi * 348.0 * t));
                left = sig;
                right = sig;
                return;
            }

            case DspMode.GROUNDING_174HZ:
            {
                var swell = 0.84 + 0.16 * Math.Sin(TwoPi * 0.06 * t);
                var sig = swell * (0.24 * Math.Sin(TwoPi * 87.0 * t) + 0.20 * Math.Sin(TwoPi * 174.0 * t) + 0.05 * Math.Sin(TwoPi * 261.0 * t));
                left = sig;
                right = sig;
                return;
            }

            case DspMode.RELEASE_396HZ:
            {
                var swell = 0.82 + 0.18 * Math.Sin(TwoPi * 0.07 * t);
                var sig = swell * (0.18 * Math.Sin(TwoPi * 198.0 * t) + 0.17 * Math.Sin(TwoPi * 396.0 * t) + 0.05 * Math.Sin(TwoPi * 594.0 * t));
                left = sig;
                right = sig;
                return;
            }

            case DspMode.PRO_SMR_14HZ:
            {
                var bed = 0.05 * Math.Sin(TwoPi * 100.0 * t);
                left = 0.26 * Math.Sin(TwoPi * 200.0 * t) + bed;
                right = 0.26 * Math.Sin(TwoPi * 214.0 * t) + bed;
                return;
            }

            case DspMode.PRO_DEEP_THETA_4_5HZ:
            {
                var bed = 0.06 * Math.Sin(TwoPi * 72.0 * t);
                left = 0.28 * Math.Sin(TwoPi * 144.0 * t) + bed;
                right = 0.28 * Math.Sin(TwoPi * 148.5 * t) + bed;
                return;
            }

            case DspMode.PRO_EPSILON_0_5HZ:
            {
                var swell = 0.86 + 0.14 * Math.Sin(TwoPi * 0.04 * t);
                left = swell * 0.28 * Math.Sin(TwoPi * 108.0 * t);
                right = swell * 0.28 * Math.Sin(TwoPi * 108.5 * t);
                return;
            }

            case DspMode.PRO_GAMMA_PINK:
            {
                NextPink(out var pL, out var pR);
                left = 0.18 * Math.Sin(TwoPi * 256.0 * t) + pL * 0.12;
                right = 0.18 * Math.Sin(TwoPi * 296.0 * t) + pR * 0.12;
                return;
            }

            case DspMode.PRO_285HZ:
            {
                var swell = 0.82 + 0.18 * Math.Sin(TwoPi * 0.075 * t);
                var sig = swell * (0.20 * Math.Sin(TwoPi * 142.5 * t) + 0.18 * Math.Sin(TwoPi * 285.0 * t) + 0.05 * Math.Sin(TwoPi * 427.5 * t));
                left = sig;
                right = sig;
                return;
            }

            case DspMode.PRO_852HZ:
            {
                var swell = 0.82 + 0.18 * Math.Sin(TwoPi * 0.08 * t);
                var sig = swell * (0.14 * Math.Sin(TwoPi * 213.0 * t) + 0.14 * Math.Sin(TwoPi * 426.0 * t) + 0.11 * Math.Sin(TwoPi * 852.0 * t));
                left = sig;
                right = sig;
                return;
            }

            case DspMode.GAMMA_40_PULSE:
            {
                var mod = 0.55 + 0.45 * Math.Sin(TwoPi * 40.0 * t);
                var carrier = 0.65 * Math.Sin(TwoPi * 200.0 * t) + 0.25 * Math.Sin(TwoPi * 400.0 * t) + 0.10 * Math.Sin(TwoPi * 300.0 * t);
                var sig = 0.16 * mod * carrier;
                left = sig;
                right = sig;
                return;
            }

            case DspMode.ALPHA_10_ISO:
            {
                var mod = 0.50 + 0.50 * Math.Sin(TwoPi * 10.0 * t);
                var smoothMod = mod * mod;
                var carrier = 0.70 * Math.Sin(TwoPi * 216.0 * t) + 0.30 * Math.Sin(TwoPi * 324.0 * t);
                var sig = 0.17 * (0.25 + 0.75 * smoothMod) * carrier;
                left = sig;
                right = sig;
                return;
            }

            // === Breathing Pacers & Guided Vipassana Timers ===
            case DspMode.BREATH_478:
                ComputeBreathCycle(t, inhaleS: 4.0, hold1S: 7.0, exhaleS: 8.0, hold2S: 0.0, baseFreq: 174.0, out left, out right);
                return;

            case DspMode.BREATH_BOX:
                ComputeBreathCycle(t, inhaleS: 4.0, hold1S: 4.0, exhaleS: 4.0, hold2S: 4.0, baseFreq: 196.0, out left, out right);
                return;

            case DspMode.ANAPANA_BREATH:
                ComputeBreathCycle(t, inhaleS: 4.5, hold1S: 0.5, exhaleS: 5.5, hold2S: 0.5, baseFreq: 136.1, out left, out right);
                return;

            case DspMode.COHERENT_BREATH:
                ComputeBreathCycle(t, inhaleS: 5.5, hold1S: 0.0, exhaleS: 5.5, hold2S: 0.0, baseFreq: 174.0, out left, out right);
                return;

            case DspMode.NADI_SHODHANA:
            {
                // Alternate-nostril 4-4-6-2 stereo pan cycle
                var cycle = t % 32.0;
                var half = cycle < 16.0 ? cycle : cycle - 16.0;
                var panRight = cycle >= 16.0;
                ComputeBreathCycle(half, 4.0, 4.0, 6.0, 2.0, 174.0, out var sigL, out var sigR);
                left = panRight ? sigL * 0.65 : sigL * 1.10;
                right = panRight ? sigR * 1.10 : sigR * 0.65;
                return;
            }

            case DspMode.PHYS_SIGH:
            {
                // Double inhale (2.5s + 1.5s) + long exhale (6.0s)
                var c = t % 10.0;
                double lvl;
                string lbl;
                if (c < 2.5)
                {
                    lvl = 0.75 * (0.5 - 0.5 * Math.Cos(Math.PI * c / 2.5));
                    lbl = AppStrings.Get("breath_inhale", _language);
                }
                else if (c < 4.0)
                {
                    lvl = 0.75 + 0.25 * (0.5 - 0.5 * Math.Cos(Math.PI * (c - 2.5) / 1.5));
                    lbl = AppStrings.Get("breath_inhale", _language) + " +";
                }
                else
                {
                    lvl = 0.5 + 0.5 * Math.Cos(Math.PI * (c - 4.0) / 6.0);
                    lbl = AppStrings.Get("breath_exhale", _language);
                }
                BreathLevel = (float)lvl;
                BreathPhaseLabel = lbl;
                var freq = 148.0 + 72.0 * lvl;
                var sig = (0.10 + 0.16 * lvl) * (0.7 * Math.Sin(TwoPi * freq * t) + 0.3 * Math.Sin(TwoPi * freq * 1.5 * t));
                left = sig;
                right = sig;
                return;
            }

            case DspMode.VIPASSANA_BODY_SCAN:
            {
                // 30-second gentle singing-bowl chime per body zone + quiet presence drone
                var localT = t % 30.0;
                var chime = BellStrike(localT, 220.0);
                var bed = 0.045 * Math.Sin(TwoPi * 110.0 * t);
                BreathLevel = (float)(0.5 - 0.5 * Math.Cos(TwoPi * t / 12.0));
                BreathPhaseLabel = AppStrings.Get("breath_observe", _language);
                left = chime * 0.26 + bed;
                right = chime * 0.25 + bed;
                return;
            }

            case DspMode.METTA_BHAVANA:
            {
                // Warm heart-centered harmonic pad + gentle 20s bell pulse
                var localT = t % 20.0;
                var chime = BellStrike(localT, 264.0);
                var breath = 0.5 - 0.5 * Math.Cos(TwoPi * t / 10.0);
                BreathLevel = (float)breath;
                BreathPhaseLabel = AppStrings.Get("breath_observe", _language);
                var pad = (0.09 + 0.06 * breath) * (Math.Sin(TwoPi * 132.0 * t) + 0.5 * Math.Sin(TwoPi * 198.0 * t));
                left = pad + chime * 0.20;
                right = pad * 0.96 + chime * 0.20;
                return;
            }

            case DspMode.ZEN_COUNTING:
            {
                // 10-breath counting cycle (10s per breath) with soft bell on breath 1
                var cycle = t % 100.0;
                var countIdx = (int)(cycle / 10.0) + 1;
                var inBreath = cycle % 10.0;
                ComputeBreathCycle(inBreath, 4.0, 0.5, 5.0, 0.5, 164.8, out left, out right);
                BreathPhaseLabel = $"{BreathPhaseLabel} · {countIdx}/10";
                if (cycle < 5.0)
                {
                    var bell = BellStrike(cycle, 329.6) * 0.20;
                    left += bell;
                    right += bell;
                }
                return;
            }

            case DspMode.VIPASSANA_BELL_5M:
            {
                // Pure silence with a gentle singing bowl strike every 5 minutes (300s)
                var localT = t % 300.0;
                var chime = BellStrike(localT, 196.0) * 0.32;
                BreathLevel = (float)(0.5 - 0.5 * Math.Cos(TwoPi * t / 11.0));
                BreathPhaseLabel = AppStrings.Get("breath_observe", _language);
                left = chime;
                right = chime * 0.97;
                return;
            }

            case DspMode.WALKING_MED:
            {
                // Slow mindful mokugyo wooden temple step pulse (~0.5 Hz, 1 step every 2s)
                var localT = t % 2.0;
                var env = Math.Exp(-localT * 14.0);
                var mokugyo = 0.24 * env * (Math.Sin(TwoPi * 380.0 * localT) + 0.45 * Math.Sin(TwoPi * 742.0 * localT));
                BreathLevel = (float)(0.5 - 0.5 * Math.Cos(TwoPi * t / 4.0));
                BreathPhaseLabel = AppStrings.Get("breath_observe", _language);
                left = mokugyo;
                right = mokugyo * 0.96;
                return;
            }

            default:
                left = 0.0;
                right = 0.0;
                return;
        }
    }

    private void ComputeBreathCycle(
        double t,
        double inhaleS,
        double hold1S,
        double exhaleS,
        double hold2S,
        double baseFreq,
        out double left,
        out double right)
    {
        var total = inhaleS + hold1S + exhaleS + hold2S;
        var pos = t % total;
        double level;
        string label;

        if (pos < inhaleS)
        {
            level = 0.5 - 0.5 * Math.Cos(Math.PI * pos / inhaleS);
            label = AppStrings.Get("breath_inhale", _language);
        }
        else if (pos < inhaleS + hold1S)
        {
            level = 1.0;
            label = AppStrings.Get("breath_hold", _language);
        }
        else if (pos < inhaleS + hold1S + exhaleS)
        {
            level = 0.5 + 0.5 * Math.Cos(Math.PI * (pos - inhaleS - hold1S) / exhaleS);
            label = AppStrings.Get("breath_exhale", _language);
        }
        else
        {
            level = 0.0;
            label = AppStrings.Get("breath_rest", _language);
        }

        BreathLevel = (float)level;
        BreathPhaseLabel = label;

        var freq = baseFreq * (1.0 + 0.35 * level);
        var amp = 0.09 + 0.16 * level;
        var sig = amp * (0.68 * Math.Sin(TwoPi * freq * t) + 0.24 * Math.Sin(TwoPi * freq * 1.5 * t) + 0.08 * Math.Sin(TwoPi * freq * 2.0 * t));
        left = sig;
        right = sig * (0.97 + 0.03 * Math.Sin(TwoPi * 0.12 * t));
    }

    private static double BellStrike(double localT, double f0)
    {
        if (localT > 8.0) return 0.0;
        var attack = Math.Min(1.0, localT / 0.012);
        var decay1 = Math.Exp(-localT * 0.65);
        var decay2 = Math.Exp(-localT * 1.35);
        var decay3 = Math.Exp(-localT * 2.40);
        return attack * (
            0.55 * decay1 * Math.Sin(TwoPi * f0 * localT) +
            0.30 * decay2 * Math.Sin(TwoPi * f0 * 2.756 * localT) +
            0.15 * decay3 * Math.Sin(TwoPi * f0 * 5.404 * localT));
    }

    private void NextPink(out double pL, out double pR)
    {
        var wL = _rng.NextDouble() * 2.0 - 1.0;
        _pb0L = 0.99886 * _pb0L + wL * 0.0555179;
        _pb1L = 0.99332 * _pb1L + wL * 0.0750759;
        _pb2L = 0.96900 * _pb2L + wL * 0.1538520;
        _pb3L = 0.86650 * _pb3L + wL * 0.3104856;
        _pb4L = 0.55000 * _pb4L + wL * 0.5329522;
        _pb5L = -0.7616 * _pb5L - wL * 0.0168980;
        pL = (_pb0L + _pb1L + _pb2L + _pb3L + _pb4L + _pb5L + _pb6L + wL * 0.5362) * 0.11;
        _pb6L = wL * 0.115926;

        var wR = _rng.NextDouble() * 2.0 - 1.0;
        _pb0R = 0.99886 * _pb0R + wR * 0.0555179;
        _pb1R = 0.99332 * _pb1R + wR * 0.0750759;
        _pb2R = 0.96900 * _pb2R + wR * 0.1538520;
        _pb3R = 0.86650 * _pb3R + wR * 0.3104856;
        _pb4R = 0.55000 * _pb4R + wR * 0.5329522;
        _pb5R = -0.7616 * _pb5R - wR * 0.0168980;
        pR = (_pb0R + _pb1R + _pb2R + _pb3R + _pb4R + _pb5R + _pb6R + wR * 0.5362) * 0.11;
        _pb6R = wR * 0.115926;
    }

    private void NextBrown(out double bL, out double bR)
    {
        var wL = _rng.NextDouble() * 2.0 - 1.0;
        _brownL = (_brownL + 0.02 * wL) / 1.02;
        bL = _brownL * 3.5;

        var wR = _rng.NextDouble() * 2.0 - 1.0;
        _brownR = (_brownR + 0.02 * wR) / 1.02;
        bR = _brownR * 3.5;
    }
}
