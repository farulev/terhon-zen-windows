#nullable enable
namespace TerhonZen.Core.Localization;

public enum AppLanguage
{
    Ru,
    En,
    Zh,
    Ko,
}

public static class AppStrings
{
    public static string Get(string key, AppLanguage lang) => (key, lang) switch
    {
        ("app_name", _) => "Terhon Zen",

        // Strictly NEVER "ИИ-проводник" — always "Встроенный ИИ-помощник по медитации"
        ("ai_assistant_title", AppLanguage.Ru) => "Встроенный ИИ-помощник по медитации",
        ("ai_assistant_title", AppLanguage.Zh) => "内置冥想 AI 助手",
        ("ai_assistant_title", AppLanguage.Ko) => "내장 명상 AI 어시스턴트",
        ("ai_assistant_title", _) => "Built-in AI Meditation Assistant",

        ("ask_anything", AppLanguage.Ru) => "Спросите о медитации...",
        ("ask_anything", AppLanguage.Zh) => "询问任何冥想问题...",
        ("ask_anything", AppLanguage.Ko) => "명상에 대해 무엇이든 물어보세요...",
        ("ask_anything", _) => "Ask anything",

        ("back_to_meditate", AppLanguage.Ru) => "← Медитация",
        ("back_to_meditate", AppLanguage.Zh) => "← 返回冥想",
        ("back_to_meditate", AppLanguage.Ko) => "← 명상으로",
        ("back_to_meditate", _) => "← Meditate",

        ("no_sound", AppLanguage.Ru) => "Без звука",
        ("no_sound", AppLanguage.Zh) => "静音冥想",
        ("no_sound", AppLanguage.Ko) => "무음 명상",
        ("no_sound", _) => "No Sound",

        ("use_headphones", AppLanguage.Ru) => "Наденьте наушники",
        ("use_headphones", AppLanguage.Zh) => "请佩戴耳机",
        ("use_headphones", AppLanguage.Ko) => "헤드폰을 착용하세요",
        ("use_headphones", _) => "Use headphones",

        ("sounds_menu", AppLanguage.Ru) => "Звуки",
        ("sounds_menu", AppLanguage.Zh) => "声音",
        ("sounds_menu", AppLanguage.Ko) => "사운드",
        ("sounds_menu", _) => "Sounds",

        ("timer_label", AppLanguage.Ru) => "Таймер",
        ("timer_label", AppLanguage.Zh) => "计时器",
        ("timer_label", AppLanguage.Ko) => "타이머",
        ("timer_label", _) => "Timer",

        ("timer_off", AppLanguage.Ru) => "Выкл",
        ("timer_off", AppLanguage.Zh) => "关闭",
        ("timer_off", AppLanguage.Ko) => "끔",
        ("timer_off", _) => "Off",

        ("volume_label", AppLanguage.Ru) => "Громкость",
        ("volume_label", AppLanguage.Zh) => "音量",
        ("volume_label", AppLanguage.Ko) => "볼륨",
        ("volume_label", _) => "Volume",

        ("scene_photo", AppLanguage.Ru) => "Фото сцены",
        ("scene_photo", AppLanguage.Zh) => "场景背景",
        ("scene_photo", AppLanguage.Ko) => "배경 사진",
        ("scene_photo", _) => "Scene Photo",

        ("language_label", AppLanguage.Ru) => "Язык",
        ("language_label", AppLanguage.Zh) => "语言",
        ("language_label", AppLanguage.Ko) => "언어",
        ("language_label", _) => "Language",

        ("search_sounds", AppLanguage.Ru) => "Поиск среди 95 звуков...",
        ("search_sounds", AppLanguage.Zh) => "搜索 95 种声音...",
        ("search_sounds", AppLanguage.Ko) => "95개 사운드 검색...",
        ("search_sounds", _) => "Search 95 sounds...",

        ("all_categories", AppLanguage.Ru) => "Все",
        ("all_categories", AppLanguage.Zh) => "全部",
        ("all_categories", AppLanguage.Ko) => "전체",
        ("all_categories", _) => "All",

        ("pro_badge", _) => "PRO",

        ("pro_activate", AppLanguage.Ru) => "Активировать Terhon Pro",
        ("pro_activate", AppLanguage.Zh) => "激活 Terhon Pro",
        ("pro_activate", AppLanguage.Ko) => "Terhon Pro 활성화",
        ("pro_activate", _) => "Activate Terhon Pro",

        ("pro_active", AppLanguage.Ru) => "Terhon Pro активен",
        ("pro_active", AppLanguage.Zh) => "Terhon Pro 已激活",
        ("pro_active", AppLanguage.Ko) => "Terhon Pro 활성화됨",
        ("pro_active", _) => "Terhon Pro Active",

        ("pro_key_placeholder", AppLanguage.Ru) => "Ключ TZEN-...",
        ("pro_key_placeholder", AppLanguage.Zh) => "输入 TZEN-... 许可证密钥",
        ("pro_key_placeholder", AppLanguage.Ko) => "TZEN-... 라이선스 키 입력",
        ("pro_key_placeholder", _) => "Enter TZEN-... license key",

        ("pro_invalid_key", AppLanguage.Ru) => "Неверный ключ лицензии",
        ("pro_invalid_key", AppLanguage.Zh) => "无效的许可证密钥",
        ("pro_invalid_key", AppLanguage.Ko) => "유효하지 않은 라이선스 키",
        ("pro_invalid_key", _) => "Invalid license key",

        ("pro_locked_hint", AppLanguage.Ru) => "Доступно в Terhon Pro (14 эксклюзивных звуков)",
        ("pro_locked_hint", AppLanguage.Zh) => "Terhon Pro 专属（14 种独家声音）",
        ("pro_locked_hint", AppLanguage.Ko) => "Terhon Pro 전용 (14개 독점 사운드)",
        ("pro_locked_hint", _) => "Available in Terhon Pro (14 exclusive sounds)",

        ("timer_done", AppLanguage.Ru) => "Медитация завершена",
        ("timer_done", AppLanguage.Zh) => "冥想已完成",
        ("timer_done", AppLanguage.Ko) => "명상이 완료되었습니다",
        ("timer_done", _) => "Meditation complete",

        ("shortcuts_hint", AppLanguage.Ru) => "Space — старт/пауза · ←/→ — звук · ↑/↓ — громкость · M — тишина · F11 — весь экран",
        ("shortcuts_hint", AppLanguage.Zh) => "Space 播放/暂停 · ←/→ 切换声音 · ↑/↓ 音量 · M 静音 · F11 全屏",
        ("shortcuts_hint", AppLanguage.Ko) => "Space 재생/일시정지 · ←/→ 사운드 · ↑/↓ 볼륨 · M 음소거 · F11 전체화면",
        ("shortcuts_hint", _) => "Space Play/Pause · ←/→ Sound · ↑/↓ Volume · M Mute · F11 Fullscreen",

        ("breath_inhale", AppLanguage.Ru) => "Вдох",
        ("breath_inhale", AppLanguage.Zh) => "吸气",
        ("breath_inhale", AppLanguage.Ko) => "들이쉬기",
        ("breath_inhale", _) => "Inhale",

        ("breath_hold", AppLanguage.Ru) => "Задержка",
        ("breath_hold", AppLanguage.Zh) => "屏息",
        ("breath_hold", AppLanguage.Ko) => "멈추기",
        ("breath_hold", _) => "Hold",

        ("breath_exhale", AppLanguage.Ru) => "Выдох",
        ("breath_exhale", AppLanguage.Zh) => "呼气",
        ("breath_exhale", AppLanguage.Ko) => "내쉬기",
        ("breath_exhale", _) => "Exhale",

        ("breath_rest", AppLanguage.Ru) => "Пауза",
        ("breath_rest", AppLanguage.Zh) => "停顿",
        ("breath_rest", AppLanguage.Ko) => "휴식",
        ("breath_rest", _) => "Rest",

        ("breath_observe", AppLanguage.Ru) => "Наблюдайте",
        ("breath_observe", AppLanguage.Zh) => "觉察",
        ("breath_observe", AppLanguage.Ko) => "관찰",
        ("breath_observe", _) => "Observe",

        _ => key,
    };
}
