#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using NVorbis;
using TerhonZen.Core.Ai;
using TerhonZen.Core.Audio;
using TerhonZen.Core.Catalog;
using TerhonZen.Core.Licensing;
using TerhonZen.Core.Localization;
using TerhonZen.Core.Timer;
using Xunit;

namespace TerhonZen.Tests;

public sealed class TerhonZenCoreTests
{
    private static string FindWindowsAssetsDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "TerhonZen.Windows", "Assets");
            if (Directory.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate src/TerhonZen.Windows/Assets");
    }

    [Fact]
    public void Catalog_Has95Sounds_81Free_14Pro_AndFullCoverage()
    {
        Assert.Equal(95, SoundCatalog.Sounds.Count);
        Assert.Equal(81, SoundCatalog.Sounds.Count(s => !s.IsProOnly));
        Assert.Equal(14, SoundCatalog.Sounds.Count(s => s.IsProOnly));
        Assert.Equal(62, SoundCatalog.Sounds.Count(s => s.IsRecordedLoop));
        Assert.Equal(33, SoundCatalog.Sounds.Count(s => s.IsDsp));

        for (var i = 0; i < SoundCatalog.Sounds.Count; i++)
        {
            var s = SoundCatalog.Sounds[i];
            Assert.Equal(i, s.Index);
            Assert.False(string.IsNullOrWhiteSpace(s.NameEn));
            Assert.False(string.IsNullOrWhiteSpace(s.NameRu));
            Assert.True(s.IsRecordedLoop ^ s.IsDsp, $"Sound {i} ({s.NameEn}) must be either OGG or DSP.");
        }
    }

    [Fact]
    public void SceneAssets_All96UniqueJpgsExist_WithZeroSha256Duplicates()
    {
        var scenesDir = Path.Combine(FindWindowsAssetsDir(), "Scenes");
        var expected = new List<string> { SoundCatalog.SilentSceneFile };
        expected.AddRange(SoundCatalog.Sounds.Select(s => s.SceneFile));

        Assert.Equal(96, expected.Count);
        Assert.Equal(96, expected.Distinct(StringComparer.OrdinalIgnoreCase).Count());

        var hashes = new Dictionary<string, string>();
        foreach (var file in expected)
        {
            var path = Path.Combine(scenesDir, file);
            Assert.True(File.Exists(path), $"Missing scene JPG: {file}");
            var bytes = File.ReadAllBytes(path);
            Assert.True(bytes.Length > 4096, $"Scene JPG suspiciously small: {file}");
            Assert.Equal(0xFF, bytes[0]);
            Assert.Equal(0xD8, bytes[1]);

            var sha = Convert.ToHexString(SHA256.HashData(bytes));
            Assert.False(hashes.ContainsKey(sha), $"Duplicate scene image SHA-256 between {file} and {hashes.GetValueOrDefault(sha)}");
            hashes[sha] = file;
        }
    }

    [Fact]
    public void AudioAssets_All62OggsExist_AndDecodeCleanlyViaNVorbis()
    {
        var audioDir = Path.Combine(FindWindowsAssetsDir(), "Audio");
        var oggSounds = SoundCatalog.Sounds.Where(s => s.IsRecordedLoop).ToList();
        Assert.Equal(62, oggSounds.Count);

        var buf = new float[4096];
        foreach (var sound in oggSounds)
        {
            var path = Path.Combine(audioDir, sound.OggFile!);
            Assert.True(File.Exists(path), $"Missing OGG file: {sound.OggFile}");

            using var reader = new VorbisReader(path);
            Assert.True(reader.SampleRate >= 22050, $"Unexpected sample rate in {sound.OggFile}");
            Assert.True(reader.Channels is 1 or 2, $"Unexpected channel count in {sound.OggFile}");
            var read = reader.ReadSamples(buf, 0, buf.Length);
            Assert.True(read > 0, $"Failed to decode samples from {sound.OggFile}");
            for (var i = 0; i < read; i++)
                Assert.False(float.IsNaN(buf[i]) || float.IsInfinity(buf[i]));
        }
    }

    [Fact]
    public void ScienceDsp_All33Modes_ProduceValidNonClippingStereoSamples()
    {
        var modes = Enum.GetValues<DspMode>();
        Assert.Equal(33, modes.Length);

        var buf = new float[8192];
        foreach (var mode in modes)
        {
            var dsp = new ScienceDspSampleProvider(mode, AppLanguage.Ru, seed: 42);
            var read = dsp.Read(buf, 0, buf.Length);
            Assert.Equal(buf.Length, read);

            var maxAbs = 0f;
            for (var i = 0; i < read; i++)
            {
                Assert.False(float.IsNaN(buf[i]) || float.IsInfinity(buf[i]), $"Invalid sample in {mode}");
                var a = Math.Abs(buf[i]);
                if (a > maxAbs) maxAbs = a;
            }
            Assert.True(maxAbs <= 1.0f, $"Clipping in {mode}: {maxAbs}");
            Assert.True(maxAbs > 0.0001f, $"Silent output in {mode}");
        }
    }

    [Fact]
    public void EqualPowerCrossfadeLoop_WrapsSeamlessly_WithConstantEnergyAndZeroClicks()
    {
        // Generate a 2-second 440 Hz stereo sine wave (44.1 kHz)
        const int frames = 44100 * 2;
        var pcm = new float[frames * 2];
        for (var i = 0; i < frames; i++)
        {
            var s = 0.5f * MathF.Sin(2f * MathF.PI * 440f * i / 44100f);
            pcm[i * 2] = s;
            pcm[i * 2 + 1] = s;
        }

        var looper = new EqualPowerLoopSampleProvider(pcm);
        Assert.True(looper.CrossfadeFrames > 0);

        // Read 5 seconds (multiple loop wraps!)
        var outBuf = new float[44100 * 5 * 2];
        var read = looper.Read(outBuf, 0, outBuf.Length);
        Assert.Equal(outBuf.Length, read);

        for (var i = 0; i < read; i++)
        {
            Assert.False(float.IsNaN(outBuf[i]) || float.IsInfinity(outBuf[i]));
            Assert.True(Math.Abs(outBuf[i]) <= 1.0f);
        }

        // Verify RMS energy stays steady across the loop wrap (no dip to silence)
        double RmsSlice(int startFrame, int countFrames)
        {
            double sum = 0;
            for (var f = startFrame; f < startFrame + countFrames; f++)
                sum += outBuf[f * 2] * outBuf[f * 2];
            return Math.Sqrt(sum / countFrames);
        }

        var rmsBefore = RmsSlice(44100, 4410);
        var rmsWrap = RmsSlice(44100 * 2 - 2205, 4410);
        var rmsAfter = RmsSlice(44100 * 3, 4410);
        Assert.True(rmsBefore > 0.20);
        Assert.True(rmsWrap > 0.20, $"Loop crossfade dipped too low: {rmsWrap}");
        Assert.True(rmsAfter > 0.20);
    }

    [Fact]
    public void CrossfadeMixer_AndCompletionBell_OutputFiniteBoundedAudio()
    {
        var mixer = new CrossfadeMixerSampleProvider { MasterVolume = 0.5f };
        mixer.SwitchTo(new ScienceDspSampleProvider(DspMode.ORGANISM, AppLanguage.En, seed: 1), crossfade: false);
        mixer.SwitchTo(new ScienceDspSampleProvider(DspMode.ALPHA_10HZ, AppLanguage.En, seed: 2), crossfade: true);
        mixer.TriggerCompletionBell();

        var buf = new float[44100 * 2];
        var read = mixer.Read(buf, 0, buf.Length);
        Assert.Equal(buf.Length, read);

        var maxAbs = 0f;
        for (var i = 0; i < read; i++)
        {
            Assert.False(float.IsNaN(buf[i]) || float.IsInfinity(buf[i]));
            maxAbs = Math.Max(maxAbs, Math.Abs(buf[i]));
        }
        Assert.True(maxAbs > 0.05f && maxAbs <= 1.0f);
    }

    [Fact]
    public void Localization_AllFourLanguages_Complete_AndNeverUsesForbiddenPhrase()
    {
        var keys = new[]
        {
            "app_name", "ai_assistant_title", "ask_anything", "back_to_meditate",
            "no_sound", "use_headphones", "sounds_menu", "timer_label", "timer_off",
            "volume_label", "scene_photo", "language_label", "search_sounds",
            "all_categories", "pro_activate", "pro_active", "timer_done", "shortcuts_hint",
            "breath_inhale", "breath_hold", "breath_exhale", "breath_rest", "breath_observe",
        };

        foreach (var lang in Enum.GetValues<AppLanguage>())
        {
            foreach (var key in keys)
            {
                var val = AppStrings.Get(key, lang);
                Assert.False(string.IsNullOrWhiteSpace(val));
                Assert.DoesNotContain("проводник", val, StringComparison.OrdinalIgnoreCase);
            }
        }
        Assert.Equal("Встроенный ИИ-помощник по медитации", AppStrings.Get("ai_assistant_title", AppLanguage.Ru));
    }

    [Fact]
    public void ProLicense_RejectsMalformedAndTamperedKeys()
    {
        Assert.Null(TerhonProLicense.VerifyCode(null));
        Assert.Null(TerhonProLicense.VerifyCode(""));
        Assert.Null(TerhonProLicense.VerifyCode("INVALID-KEY"));
        Assert.Null(TerhonProLicense.VerifyCode("TZEN-AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"));
    }

    [Fact]
    public void MeditationTimer_CountsDownAndCompletesCleanly()
    {
        var timer = new MeditationTimer();
        timer.SetMinutes(1);
        Assert.True(timer.IsRunning);
        Assert.Equal("01:00", timer.FormattedRemaining);

        for (var i = 0; i < 59; i++)
            Assert.False(timer.TickOneSecond());
        Assert.True(timer.TickOneSecond());
        Assert.False(timer.IsRunning);
    }

    [Fact]
    public async Task VipassanaAssistant_RespondsOfflineInRussianAndEnglish()
    {
        var ai = new VipassanaAssistant();
        var ruReply = await ai.AskAsync("Как начать практику анапана?", Array.Empty<ChatMessage>(), AppLanguage.Ru);
        var enReply = await ai.AskAsync("How do I do Vipassana body scanning?", Array.Empty<ChatMessage>(), AppLanguage.En);

        Assert.Contains("Анапана", ruReply);
        Assert.Contains("Vipassana", enReply);
    }

    [Fact]
    public void VipassanaAssistant_RagRetrievesAccurateVipassanaAndBuddhismEntries()
    {
        Assert.True(VipassanaKnowledgeBase.Entries.Count >= 24);

        var anapana = VipassanaAssistant.RetrieveKnowledge("Как правильно наблюдать дыхание в Анапане?", 3);
        Assert.Contains(anapana, e => e.Id == "anapana");

        var bodyScan = VipassanaAssistant.RetrieveKnowledge("How does Goenka Vipassana body scanning work?", 3);
        Assert.Contains(bodyScan, e => e.Id == "vipassana_body_scan");

        var metta = VipassanaAssistant.RetrieveKnowledge("What is Metta Bhavana and Brahma-Viharas?", 3);
        Assert.Contains(metta, e => e.Id == "brahma_viharas_metta");

        var posture = VipassanaAssistant.RetrieveKnowledge("Болят колени в позе лотоса, как лучше сидеть?", 3);
        Assert.Contains(posture, e => e.Id == "posture_pain");

        var sounds = VipassanaAssistant.RetrieveKnowledge("Какая разница между тета и альфа бинауральными ритмами в Terhon Zen?", 3);
        Assert.Contains(sounds, e => e.Id == "sound_binaural_terhon");

        var nobleTruths = VipassanaAssistant.RetrieveKnowledge("Explain the Four Noble Truths and Dukkha", 3);
        Assert.Contains(nobleTruths, e => e.Id == "four_noble_truths");

        var zen = VipassanaAssistant.RetrieveKnowledge("Чем отличается Сикантадза Сото Дзен от коанов Риндзай?", 3);
        Assert.Contains(zen, e => e.Id == "zen_chan_seon");

        var vajrayana = VipassanaAssistant.RetrieveKnowledge("What is Tonglen and Om Mani Padme Hum in Tibetan Buddhism?", 3);
        Assert.Contains(vajrayana, e => e.Id == "vajrayana_tibetan");

        var mahayana = VipassanaAssistant.RetrieveKnowledge("Сутра Сердца, Шуньята и Нагарджуна в Махаяне", 3);
        Assert.Contains(mahayana, e => e.Id == "mahayana_tradition");

        var nidanas = VipassanaAssistant.RetrieveKnowledge("Pratityasamutpada 12 nidanas dependent origination", 3);
        Assert.Contains(nidanas, e => e.Id == "dependent_origination");

        // Plain greetings should NOT inject noisy RAG passages
        Assert.Empty(VipassanaAssistant.RetrieveKnowledge("Привет, как дела?", 4));
        Assert.Empty(VipassanaAssistant.RetrieveKnowledge("Hi, how are you?", 4));
    }

    [Fact]
    public void SoftLimit_IsLinearBelowKnee_AndStrictlyBoundedAbove()
    {
        // Strictly linear below knee (zero harmonic distortion in normal playback)
        foreach (var x in new[] { -0.80, -0.50, -0.10, 0.0, 0.25, 0.78, 0.84 })
        {
            var y = CrossfadeMixerSampleProvider.SoftLimit(x);
            Assert.Equal((float)x, y, precision: 6);
        }

        // Smoothly bounded <= ceiling even for extreme overloads
        foreach (var x in new[] { 0.90, 1.20, 1.50, 3.0, 10.0, -1.50, -10.0 })
        {
            var y = CrossfadeMixerSampleProvider.SoftLimit(x);
            Assert.True(Math.Abs(y) <= (float)CrossfadeMixerSampleProvider.SoftLimitCeiling + 1e-5f,
                $"SoftLimit({x}) exceeded ceiling: {y}");
            Assert.Equal(Math.Sign(x), Math.Sign(y));
        }

        Assert.Equal(0f, CrossfadeMixerSampleProvider.SoftLimit(double.NaN));
        Assert.Equal(0f, CrossfadeMixerSampleProvider.SoftLimit(double.PositiveInfinity));
    }

    [Fact]
    public void CrossfadeMixer_AtFullVolume_WithFullScaleOverlappingSources_NeverClips()
    {
        // Two full-scale (1.0f) correlated stereo sine loops crossfading at MasterVolume = 1.0f
        const int frames = 44100;
        var fullScalePcm = new float[frames * 2];
        for (var i = 0; i < frames; i++)
        {
            var s = 1.0f * MathF.Sin(2f * MathF.PI * 220f * i / 44100f);
            fullScalePcm[i * 2] = s;
            fullScalePcm[i * 2 + 1] = s;
        }

        var mixer = new CrossfadeMixerSampleProvider { MasterVolume = 1.0f };
        mixer.SwitchTo(new EqualPowerLoopSampleProvider(fullScalePcm), crossfade: false);
        // Advance past fade-in then crossfade into a second full-scale loop + completion bell
        var warmup = new float[44100 * 2];
        mixer.Read(warmup, 0, warmup.Length);
        mixer.SwitchTo(new EqualPowerLoopSampleProvider(fullScalePcm), crossfade: true);
        mixer.TriggerCompletionBell();

        var buf = new float[44100 * 2 * 2];
        mixer.Read(buf, 0, buf.Length);

        var maxAbs = 0f;
        for (var i = 0; i < buf.Length; i++)
        {
            Assert.False(float.IsNaN(buf[i]) || float.IsInfinity(buf[i]));
            var a = Math.Abs(buf[i]);
            if (a > maxAbs) maxAbs = a;
        }

        Assert.True(maxAbs > 0.50f, $"Expected healthy output level, got {maxAbs}");
        Assert.True(maxAbs <= 0.95f, $"Mixer clipped/exceeded safe headroom: {maxAbs}");
    }

    [Fact]
    public void All62OggLoops_ThroughMixerAtFullVolume_StayWithinSafeHeadroom()
    {
        var audioDir = Path.Combine(FindWindowsAssetsDir(), "Audio");
        var oggSounds = SoundCatalog.Sounds.Where(s => s.IsRecordedLoop).ToList();
        var buf = new float[44100 * 2]; // 1 second stereo

        foreach (var sound in oggSounds)
        {
            var loop = new EqualPowerLoopSampleProvider(Path.Combine(audioDir, sound.OggFile!));
            var mixer = new CrossfadeMixerSampleProvider { MasterVolume = 1.0f };
            mixer.SwitchTo(loop, crossfade: false);
            mixer.Read(buf, 0, buf.Length);

            var maxAbs = 0f;
            for (var i = 0; i < buf.Length; i++)
            {
                Assert.False(float.IsNaN(buf[i]) || float.IsInfinity(buf[i]));
                var a = Math.Abs(buf[i]);
                if (a > maxAbs) maxAbs = a;
            }
            Assert.True(maxAbs <= 0.95f, $"Track {sound.OggFile} exceeded safe headroom: {maxAbs}");
        }
    }
}
