# Terhon Zen for Windows (v1.0.17)

100% native Windows desktop meditation & soundscapes studio written in **C# (.NET 8 WPF)** — no Electron, no WebView wrapper. Faithfully mirrors **Terhon Zen Android v1.0.17**.

## Features
- **Pure `#000000` Obsidian Aesthetic** with frameless dark window chrome and centered official golden 3-lobe Terhon vector logo (click to play/pause).
- **All 95 Sounds (81 Free + 14 Pro) + Dedicated Silent Mode** and **96 Unique Real Scene Photographs** (zero duplicates, native high-quality `.jpg` assets).
- **Native C# WASAPI Audio Engine (`NAudio` + `NVorbis`):**
  - True equal-power A/B crossfade looping (`cos` / `sin`, `cos² + sin² = 1`) for all 62 recorded OGG soundscapes — zero clicks, dips, or loop stutters.
  - Real-time 44.1 kHz stereo DSP synthesizer for all 33 binaural beats, isochronic pulses, solfeggio frequencies, calibrated 1/f pink & 1/f² brown noise, and 11 guided breathing pacers.
  - Smooth scene-to-scene cosine crossfades and gentle singing-bowl meditation completion bell.
- **Built-in AI Meditation Assistant** (*Встроенный ИИ-помощник по медитации*) grounded in the curated Vipassana & neuroscience knowledge base (100% offline, with optional OpenAI-compatible / Ollama endpoint support).
- **Offline ECDSA P-256 Terhon Pro License Verification** compatible with Android `TZEN-...` keys.
- **4 Languages:** Russian (RU), English (EN), Chinese (中文), Korean (한국어).
- **Keyboard Shortcuts:** `Space` play/pause · `←/→` prev/next sound · `↑/↓` volume · `M` mute · `S` sounds drawer · `F11` fullscreen · `Esc` close overlay.

## Build & Test
```bash
dotnet test
dotnet publish src/TerhonZen.Windows/TerhonZen.Windows.csproj -c Release -r win-x64 --self-contained true
```
