#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using TerhonZen.Core.Localization;

namespace TerhonZen.Core.Catalog;

public static partial class SoundCatalog
{
    public const float DefaultVolume = 0.40f;

    public static SoundDefinition GetByIndex(int index)
    {
        var clamped = Math.Clamp(index, 0, Sounds.Count - 1);
        return Sounds[clamped];
    }

    public static int Step(int currentIndex, bool forward, bool isPro)
    {
        var pool = Sounds
            .Where(s => isPro || !s.IsProOnly)
            .Select(s => s.Index)
            .ToList();
        if (pool.Count == 0) return 0;
        var pos = pool.IndexOf(currentIndex);
        if (pos < 0) return pool[0];
        var nextPos = (pos + (forward ? 1 : -1) + pool.Count) % pool.Count;
        return pool[nextPos];
    }

    public static IReadOnlyList<SoundDefinition> ByCategory(SoundCategory category) =>
        Sounds.Where(s => s.Category == category).ToList();

    public static string GetSceneFile(int scapeIndex, bool silentMode) =>
        silentMode ? SilentSceneFile : GetByIndex(scapeIndex).SceneFile;

    public static string GetLocalizedName(SoundDefinition sound, AppLanguage lang) => lang switch
    {
        AppLanguage.Ru => sound.NameRu,
        _ => sound.NameEn,
    };

    public static string GetLocalizedNote(SoundDefinition sound, AppLanguage lang) => lang switch
    {
        AppLanguage.Ru => string.IsNullOrEmpty(sound.NoteRu) ? sound.NoteEn : sound.NoteRu,
        _ => string.IsNullOrEmpty(sound.NoteEn) ? sound.NoteRu : sound.NoteEn,
    };

    public static string GetCategoryLabel(SoundCategory category, AppLanguage lang) => (category, lang) switch
    {
        (SoundCategory.VipassanaBreath, AppLanguage.Ru) => "Випассана и дыхание",
        (SoundCategory.VipassanaBreath, AppLanguage.Zh) => "内观与呼吸",
        (SoundCategory.VipassanaBreath, AppLanguage.Ko) => "위빠사나 & 호흡",
        (SoundCategory.VipassanaBreath, _) => "Vipassana & Breathing",

        (SoundCategory.Binaural, AppLanguage.Ru) => "Бинауральные",
        (SoundCategory.Binaural, AppLanguage.Zh) => "双耳节拍",
        (SoundCategory.Binaural, AppLanguage.Ko) => "바이노럴 비트",
        (SoundCategory.Binaural, _) => "Binaural",

        (SoundCategory.ScienceMeditation, AppLanguage.Ru) => "Наука и медитация",
        (SoundCategory.ScienceMeditation, AppLanguage.Zh) => "科学与冥想",
        (SoundCategory.ScienceMeditation, AppLanguage.Ko) => "명상 & 사운드 사이언스",
        (SoundCategory.ScienceMeditation, _) => "Meditation & Science",

        (SoundCategory.Nature, AppLanguage.Ru) => "Природа",
        (SoundCategory.Nature, AppLanguage.Zh) => "自然之声",
        (SoundCategory.Nature, AppLanguage.Ko) => "자연의 소리",
        (SoundCategory.Nature, _) => "Nature",
    };
}
