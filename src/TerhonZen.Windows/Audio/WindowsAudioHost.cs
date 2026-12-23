#nullable enable
using System;
using System.IO;
using System.Threading.Tasks;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using TerhonZen.Core.Audio;
using TerhonZen.Core.Catalog;
using TerhonZen.Core.Localization;

namespace TerhonZen.Windows.Audio;

/// <summary>
/// Native Windows WASAPI audio host (with automatic WaveOutEvent fallback) driving
/// TerhonZen.Core's CrossfadeMixerSampleProvider, EqualPowerLoopSampleProvider, and ScienceDspSampleProvider.
/// </summary>
public sealed class WindowsAudioHost : IDisposable
{
    private readonly string _audioDir;
    private readonly CrossfadeMixerSampleProvider _mixer = new();
    private IWavePlayer? _outputDevice;
    private bool _disposed;
    private int _switchGeneration;

    public WindowsAudioHost(string assetsRoot)
    {
        _audioDir = Path.Combine(assetsRoot, "Audio");
        InitializeOutputDevice();
    }

    public float MasterVolume
    {
        get => _mixer.MasterVolume;
        set => _mixer.MasterVolume = value;
    }

    public bool IsMuted
    {
        get => _mixer.IsMuted;
        set => _mixer.IsMuted = value;
    }

    public ScienceDspSampleProvider? ActiveDsp => _mixer.ActiveDspProvider;

    private void InitializeOutputDevice()
    {
        try
        {
            var wasapi = new WasapiOut(AudioClientShareMode.Shared, useEventSync: true, latency: 80);
            wasapi.Init(_mixer);
            wasapi.Play();
            _outputDevice = wasapi;
        }
        catch
        {
            try
            {
                var waveOut = new WaveOutEvent { DesiredLatency = 100 };
                waveOut.Init(_mixer);
                waveOut.Play();
                _outputDevice = waveOut;
            }
            catch
            {
                // Headless or no-audio-device environment — stay safe without crashing
                _outputDevice = null;
            }
        }
    }

    public void PlaySound(SoundDefinition sound, AppLanguage language, bool crossfade = true)
    {
        if (_disposed) return;
        var gen = System.Threading.Interlocked.Increment(ref _switchGeneration);

        if (sound.DspMode.HasValue)
        {
            var dsp = new ScienceDspSampleProvider(sound.DspMode.Value, language);
            _mixer.SwitchTo(dsp, crossfade);
            return;
        }

        if (!string.IsNullOrEmpty(sound.OggFile))
        {
            var path = Path.Combine(_audioDir, sound.OggFile);
            if (!File.Exists(path)) return;

            // Decode OGG off the UI thread so switching between all 95 sounds stays 60fps silky smooth
            Task.Run(() =>
            {
                try
                {
                    var loop = new EqualPowerLoopSampleProvider(path);
                    if (_disposed || System.Threading.Volatile.Read(ref _switchGeneration) != gen)
                        return;
                    _mixer.SwitchTo(loop, crossfade);
                }
                catch
                {
                    // Ignore corrupt or interrupted load
                }
            });
        }
    }

    public void PauseOrStop(int fadeOutMs = CrossfadeMixerSampleProvider.DefaultFadeOutMs)
    {
        System.Threading.Interlocked.Increment(ref _switchGeneration);
        _mixer.FadeOutAll(fadeOutMs);
    }

    public void TriggerCompletionBell()
    {
        _mixer.TriggerCompletionBell();
    }

    public void UpdateLanguage(AppLanguage language)
    {
        _mixer.ActiveDspProvider?.SetLanguage(language);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            _outputDevice?.Stop();
            _outputDevice?.Dispose();
        }
        catch
        {
            // Clean exit
        }
        _outputDevice = null;
    }
}
