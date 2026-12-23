#nullable enable
namespace TerhonZen.Core.Catalog;

public enum SoundCategory
{
    VipassanaBreath,
    Binaural,
    ScienceMeditation,
    Nature,
}

public enum DspMode
{
    ORGANISM = 0,
    THETA_6HZ = 13,
    ALPHA_10HZ = 14,
    GAMMA_40HZ = 15,
    PINK_1F = 16,
    BROWN_1F2 = 17,
    BREATH_478 = 19,
    BREATH_BOX = 20,
    DELTA_2HZ = 21,
    DRONE_432HZ = 22,
    SOLFEGGIO_528HZ = 23,
    OM_136HZ = 24,
    ANAPANA_BREATH = 30,
    SCHUMANN_783HZ = 31,
    ISOCHRONIC_THETA_55HZ = 32,
    GROUNDING_174HZ = 33,
    RELEASE_396HZ = 34,
    PRO_SMR_14HZ = 35,
    PRO_DEEP_THETA_4_5HZ = 36,
    PRO_EPSILON_0_5HZ = 37,
    PRO_GAMMA_PINK = 38,
    PRO_285HZ = 39,
    PRO_852HZ = 40,
    VIPASSANA_BODY_SCAN = 58,
    METTA_BHAVANA = 59,
    ZEN_COUNTING = 60,
    COHERENT_BREATH = 61,
    VIPASSANA_BELL_5M = 66,
    NADI_SHODHANA = 67,
    PHYS_SIGH = 68,
    WALKING_MED = 70,
    GAMMA_40_PULSE = 71,
    ALPHA_10_ISO = 72,
}

public sealed record SoundDefinition(
    int Index,
    string Group,
    string NameEn,
    string NameRu,
    SoundCategory Category,
    bool Binaural,
    string NoteEn,
    string NoteRu,
    bool IsProOnly,
    bool RequiresHeadphones,
    string SceneFile,
    string? OggFile,
    DspMode? DspMode,
    bool IsBreathPacer
)
{
    public bool IsRecordedLoop => !string.IsNullOrEmpty(OggFile);
    public bool IsDsp => DspMode.HasValue;
}
