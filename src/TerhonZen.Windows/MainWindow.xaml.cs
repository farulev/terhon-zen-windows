#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using TerhonZen.Core.Ai;
using TerhonZen.Core.Catalog;
using TerhonZen.Core.Licensing;
using TerhonZen.Core.Localization;
using TerhonZen.Core.Timer;
using TerhonZen.Windows.Audio;
using TerhonZen.Windows.Services;

namespace TerhonZen.Windows;

public sealed class SoundListItem
{
    public required SoundDefinition Definition { get; init; }
    public required string Title { get; init; }
    public required string Subtitle { get; init; }
    public Visibility HeadphonesVisibility => Definition.RequiresHeadphones ? Visibility.Visible : Visibility.Collapsed;
    public required bool ShowProBadge { get; init; }
    public Visibility ProBadgeVisibility => ShowProBadge ? Visibility.Visible : Visibility.Collapsed;
}

public sealed class ChatBubbleItem
{
    public required string Text { get; init; }
    public required bool IsUser { get; init; }
    public HorizontalAlignment Alignment => IsUser ? HorizontalAlignment.Right : HorizontalAlignment.Left;
    public Brush BubbleBackground => IsUser
        ? new SolidColorBrush(Color.FromArgb(0x3D, 0xF6, 0x99, 0x15))
        : new SolidColorBrush(Color.FromArgb(0xCC, 0x18, 0x14, 0x10));
    public Brush BubbleBorder => IsUser
        ? new SolidColorBrush(Color.FromArgb(0x8C, 0xF6, 0x99, 0x15))
        : new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF));
}

public partial class MainWindow : Window
{
    private readonly string _assetsRoot;
    private readonly WindowsAudioHost _audio;
    private readonly MeditationTimer _timer = new();
    private readonly VipassanaAssistant _assistant = new();
    private readonly UserSettings _settings;
    private readonly ObservableCollection<ChatBubbleItem> _chatItems = new();
    private readonly List<ChatMessage> _chatHistory = new();
    private readonly Stopwatch _animClock = Stopwatch.StartNew();
    private readonly DispatcherTimer _secondTimer;
    private readonly DispatcherTimer _toastTimer;

    private bool _isPlaying;
    private bool _isPro;
    private bool _isFullscreen;
    private bool _menuOpen;
    private bool _useBackdropA = true;
    private bool _suppressListSelection;
    private SoundCategory? _selectedCategory;
    private WindowState _prevWindowState = WindowState.Normal;

    // Mouse click-and-drag swipe gesture state (mirrors Android horizontal & vertical swipe)
    private bool _isDraggingCanvas;
    private bool _dragStartedOnLogo;
    private Point _dragStartPoint;

    public MainWindow()
    {
        InitializeComponent();

        _assetsRoot = Path.Combine(AppContext.BaseDirectory, "Assets");
        _settings = SettingsStore.Load();
        _audio = new WindowsAudioHost(_assetsRoot);
        _audio.MasterVolume = 1.0f;

        if (!string.IsNullOrWhiteSpace(_settings.ProLicenseKey))
            _isPro = TerhonProLicense.VerifyCode(_settings.ProLicenseKey) != null;

        ChatMessagesList.ItemsSource = _chatItems;

        // True 60 FPS VSync-locked CompositionTarget.Rendering loop for exact Android HeartbeatLogo & breathing animation
        CompositionTarget.Rendering += OnCompositionRendering;

        _secondTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _secondTimer.Tick += SecondTimer_Tick;
        _secondTimer.Start();

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.4) };
        _toastTimer.Tick += (_, _) => { ToastBanner.Visibility = Visibility.Collapsed; _toastTimer.Stop(); };

        // Guarantee menus are strictly CLOSED on startup
        GlassMenuModal.Visibility = Visibility.Collapsed;
        ProModalOverlay.Visibility = Visibility.Collapsed;
        AiChatOverlay.Visibility = Visibility.Collapsed;

        BuildTimerPresets();
        BuildCategoryPills();
        ApplyLocalization();
        RefreshSoundList();
        UpdateBackdrop(immediate: true);
        UpdateStageLabels();
        _assistant.WarmUpLocalModelInBackground();

        Closed += (_, _) =>
        {
            CompositionTarget.Rendering -= OnCompositionRendering;
            _secondTimer.Stop();
            _toastTimer.Stop();
            SettingsStore.Save(_settings);
            _audio.Dispose();
            _assistant.Dispose();
        };
    }

    private AppLanguage Lang => _settings.Language;

    /// <summary>
    /// Exact 60 FPS port of Android's HeartbeatLogo.kt double-beat pulse + VipassanaScreen.kt organismScale breathing.
    /// </summary>
    private void OnCompositionRendering(object? sender, EventArgs e)
    {
        var t = _animClock.Elapsed.TotalSeconds;

        // 1. Exact HeartbeatLogo.kt double heartbeat (beatPeriod = 1.7s idle, 1.35s active)
        var beatPeriod = _isPlaying && !_settings.SilentMode ? 1.55 : 1.70;
        var x = (t % beatPeriod) / beatPeriod;
        static double Bump(double u, double c, double w)
        {
            var d = (u - c) / w;
            return Math.Exp(-d * d);
        }
        var beat = Math.Clamp(Bump(x, 0.13, 0.073) + 0.60 * Bump(x, 0.31, 0.082), 0.0, 1.0);

        // Golden 3-lobe mark double-beat scale (f = 1 + 0.09 * beat)
        var markScale = 1.0 + 0.09 * beat;
        LogoBeatScale.ScaleX = markScale;
        LogoBeatScale.ScaleY = markScale;

        // Inner warm amber radial light inside the pure #000000 black circle
        var slow = 0.5 + 0.5 * Math.Sin(t * 1.3);
        var light = (_isPlaying && !_settings.SilentMode ? 0.22 : 0.17) + beat * 0.20;
        var radiusScale = 0.98 + 0.13 * beat;
        InnerLightScale.ScaleX = radiusScale;
        InnerLightScale.ScaleY = radiusScale;

        var warmR = 255; var warmG = 196; var warmB = 91;   // #FFC45B
        var deepR = 242; var deepG = 138; var deepB = 23;   // #F28A17
        var midR = (byte)(warmR + (deepR - warmR) * slow);
        var midG = (byte)(warmG + (deepG - warmG) * slow);
        var midB = (byte)(warmB + (deepB - warmB) * slow);

        LightStop0.Color = Color.FromArgb((byte)Math.Clamp(light * 0.60 * 255, 0, 255), (byte)warmR, (byte)warmG, (byte)warmB);
        LightStop1.Color = Color.FromArgb((byte)Math.Clamp(light * 0.80 * 255, 0, 255), midR, midG, midB);
        LightStop2.Color = Color.FromArgb((byte)Math.Clamp(light * 0.36 * 255, 0, 255), (byte)deepR, (byte)deepG, (byte)deepB);

        // 2. Exact VipassanaScreen.kt organismScale = 0.92 + 0.14 * liveBreath
        var current = SoundCatalog.GetByIndex(_settings.SelectedSoundIndex);
        var dsp = _audio.ActiveDsp;
        var isBreathPacer = _isPlaying && !_settings.SilentMode && current.IsBreathPacer && dsp != null;

        double liveBreath;
        if (isBreathPacer)
        {
            liveBreath = Math.Clamp(dsp!.BreathLevel, 0f, 1f);
            BreathHalo.Visibility = Visibility.Visible;
            var haloScale = 0.88 + 0.16 * liveBreath;
            BreathHaloScale.ScaleX = haloScale;
            BreathHaloScale.ScaleY = haloScale;
            BreathHalo.Opacity = 0.18 + 0.50 * liveBreath;
            if (!string.IsNullOrEmpty(dsp.BreathPhaseLabel))
                PrimaryStageLabel.Text = dsp.BreathPhaseLabel;
        }
        else if (_isPlaying && !_settings.SilentMode)
        {
            // 4200ms reverse sine-eased idleBreath (exact match to Android infiniteRepeatable tween(4200))
            liveBreath = 0.5 - 0.5 * Math.Cos(Math.PI * (t / 4.2));
            BreathHalo.Visibility = Visibility.Collapsed;
        }
        else
        {
            liveBreath = 0.15;
            BreathHalo.Visibility = Visibility.Collapsed;
        }

        var orgScale = 0.92 + 0.14 * liveBreath;
        OrganismScale.ScaleX = orgScale;
        OrganismScale.ScaleY = orgScale;
    }

    private void SecondTimer_Tick(object? sender, EventArgs e)
    {
        if (!_timer.IsRunning) return;
        var finished = _timer.TickOneSecond();
        UpdateTimerVisuals();
        if (finished)
        {
            _isPlaying = false;
            _audio.PauseOrStop();
            _audio.TriggerCompletionBell();
            ShowToast(AppStrings.Get("timer_done", Lang));
            UpdateStageLabels();
        }
    }

    private void UpdateTimerVisuals()
    {
        if (_timer.IsRunning)
        {
            TimerBadge.Visibility = Visibility.Visible;
            TimerBadgeText.Text = _timer.FormattedRemaining;
            TimerArcPath.Visibility = Visibility.Visible;
            TimerArcPath.Data = BuildArcGeometry(84, 84, 78, _timer.Progress);
        }
        else
        {
            TimerBadge.Visibility = Visibility.Collapsed;
            TimerArcPath.Visibility = Visibility.Collapsed;
        }
    }

    private static Geometry BuildArcGeometry(double cx, double cy, double r, double progress)
    {
        var sweep = Math.Clamp(progress, 0.001, 0.9999) * 360.0;
        var startRad = -Math.PI / 2.0;
        var endRad = startRad + sweep * Math.PI / 180.0;
        var startPt = new Point(cx + r * Math.Cos(startRad), cy + r * Math.Sin(startRad));
        var endPt = new Point(cx + r * Math.Cos(endRad), cy + r * Math.Sin(endRad));
        var largeArc = sweep > 180.0;

        var fig = new PathFigure { StartPoint = startPt, IsClosed = false };
        fig.Segments.Add(new ArcSegment(endPt, new Size(r, r), 0, largeArc, SweepDirection.Clockwise, true));
        return new PathGeometry(new[] { fig });
    }

    // === Mouse Click-and-Drag Swipe Gesture (exact Android finger-swipe feel on Windows!) ===
    private void MeditationStage_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isDraggingCanvas = true;
        _dragStartPoint = e.GetPosition(MeditationStage);
        var ptOnLogo = e.GetPosition(OrganismContainer);
        _dragStartedOnLogo = ptOnLogo.X >= 0 && ptOnLogo.X <= OrganismContainer.ActualWidth &&
                             ptOnLogo.Y >= 0 && ptOnLogo.Y <= OrganismContainer.ActualHeight;
        MeditationStage.CaptureMouse();
    }

    private void MeditationStage_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDraggingCanvas) return;
        var cur = e.GetPosition(MeditationStage);
        var dx = cur.X - _dragStartPoint.X;
        var dy = cur.Y - _dragStartPoint.Y;

        if (Math.Abs(dx) > 8 && Math.Abs(dx) > Math.Abs(dy))
        {
            var clamped = Math.Clamp(dx * 0.22, -48, 48);
            StageDragTransform.X = clamped;
            BackdropDragTransform.X = clamped * 0.45;
        }
    }

    private void MeditationStage_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDraggingCanvas) return;
        _isDraggingCanvas = false;
        MeditationStage.ReleaseMouseCapture();

        var cur = e.GetPosition(MeditationStage);
        var dx = cur.X - _dragStartPoint.X;
        var dy = cur.Y - _dragStartPoint.Y;

        // Smoothly spring back drag transforms
        AnimateTranslateX(StageDragTransform, 0, 220);
        AnimateTranslateX(BackdropDragTransform, 0, 220);

        const double hThresh = 60.0;
        const double vThresh = 65.0;

        if (Math.Abs(dx) >= hThresh && Math.Abs(dx) > Math.Abs(dy) * 1.35)
        {
            // Horizontal swipe: drag left -> next sound, drag right -> previous sound
            var forward = dx < 0;
            SelectSound(SoundCatalog.Step(_settings.SelectedSoundIndex, forward, _isPro), autoPlay: true);
        }
        else if (dy <= -vThresh && Math.Abs(dy) > Math.Abs(dx) * 1.4)
        {
            // Swipe up: open Glass Menu (matches Android)
            OpenMenu();
        }
        else if (Math.Abs(dx) < 12 && Math.Abs(dy) < 12 && _dragStartedOnLogo)
        {
            // Clean click on the central black-circle golden logo toggles Play/Pause
            TogglePlayPause();
        }
    }

    private static void AnimateTranslateX(TranslateTransform tr, double to, int ms)
    {
        var anim = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        tr.BeginAnimation(TranslateTransform.XProperty, anim);
    }

    // === Smooth Glass Menu Modal Open / Close ===
    private void OpenMenu()
    {
        if (_menuOpen) return;
        _menuOpen = true;
        GlassMenuModal.Visibility = Visibility.Visible;

        var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        var slideUp = new DoubleAnimation(36, 0, TimeSpan.FromMilliseconds(260))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        GlassMenuModal.BeginAnimation(OpacityProperty, fadeIn);
        MenuSheetTranslate.BeginAnimation(TranslateTransform.YProperty, slideUp);
    }

    private void CloseMenu()
    {
        if (!_menuOpen) return;
        _menuOpen = false;

        var fadeOut = new DoubleAnimation(0, TimeSpan.FromMilliseconds(180))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        var slideDown = new DoubleAnimation(28, TimeSpan.FromMilliseconds(180))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        fadeOut.Completed += (_, _) =>
        {
            if (!_menuOpen)
                GlassMenuModal.Visibility = Visibility.Collapsed;
        };
        GlassMenuModal.BeginAnimation(OpacityProperty, fadeOut);
        MenuSheetTranslate.BeginAnimation(TranslateTransform.YProperty, slideDown);
    }

    private void SelectSound(int index, bool autoPlay)
    {
        var def = SoundCatalog.GetByIndex(index);
        if (def.IsProOnly && !_isPro)
        {
            OpenProModal();
            return;
        }

        _settings.SelectedSoundIndex = def.Index;
        _settings.SilentMode = false;
        SettingsStore.Save(_settings);

        if (autoPlay || _isPlaying)
        {
            _isPlaying = true;
            _audio.PlaySound(def, Lang, crossfade: true);
        }

        UpdateBackdrop(immediate: false);
        UpdateStageLabels();
        SyncListSelection();
        ShowToast(SoundCatalog.GetLocalizedName(def, Lang));
    }

    private void TogglePlayPause()
    {
        if (_settings.SilentMode)
        {
            _settings.SilentMode = false;
            _isPlaying = true;
            var s = SoundCatalog.GetByIndex(_settings.SelectedSoundIndex);
            _audio.PlaySound(s, Lang, crossfade: false);
            UpdateBackdrop(immediate: false);
            UpdateStageLabels();
            ShowToast(SoundCatalog.GetLocalizedName(s, Lang));
            return;
        }

        _isPlaying = !_isPlaying;
        var current = SoundCatalog.GetByIndex(_settings.SelectedSoundIndex);
        if (_isPlaying)
            _audio.PlaySound(current, Lang, crossfade: false);
        else
            _audio.PauseOrStop();

        UpdateStageLabels();
    }

    private void UpdateBackdrop(bool immediate)
    {
        if (!_settings.ScenePhotoEnabled)
        {
            AnimateOpacity(BackdropImageA, 0, immediate ? 0 : 400);
            AnimateOpacity(BackdropImageB, 0, immediate ? 0 : 400);
            return;
        }

        var file = SoundCatalog.GetSceneFile(_settings.SelectedSoundIndex, _settings.SilentMode);
        var fullPath = Path.Combine(_assetsRoot, "Scenes", file);
        if (!File.Exists(fullPath)) return;

        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(fullPath, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();

            var incoming = _useBackdropA ? BackdropImageA : BackdropImageB;
            var outgoing = _useBackdropA ? BackdropImageB : BackdropImageA;
            _useBackdropA = !_useBackdropA;

            incoming.Source = bmp;
            AnimateOpacity(incoming, 0.74, immediate ? 0 : 650);
            AnimateOpacity(outgoing, 0.0, immediate ? 0 : 650);
        }
        catch
        {
            // Keep pure obsidian background on decode error
        }
    }

    private static void AnimateOpacity(UIElement el, double to, int ms)
    {
        if (ms <= 0)
        {
            el.BeginAnimation(OpacityProperty, null);
            el.Opacity = to;
            return;
        }
        var anim = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
        };
        el.BeginAnimation(OpacityProperty, anim);
    }

    private void UpdateStageLabels()
    {
        if (_settings.SilentMode)
        {
            PrimaryStageLabel.Text = AppStrings.Get("no_sound", Lang);
            HeadphonesPill.Visibility = Visibility.Collapsed;
            return;
        }

        var def = SoundCatalog.GetByIndex(_settings.SelectedSoundIndex);
        PrimaryStageLabel.Text = SoundCatalog.GetLocalizedName(def, Lang);
        HeadphonesPill.Visibility = def.RequiresHeadphones ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BuildTimerPresets()
    {
        TimerPresetsPanel.Children.Clear();
        foreach (var mins in MeditationTimer.PresetsMinutes)
        {
            var btn = new Button
            {
                Content = mins == 0 ? AppStrings.Get("timer_off", Lang) : $"{mins}m",
                Tag = mins,
                Style = (Style)FindResource("ObsidianButton"),
                Padding = new Thickness(9, 3, 9, 3),
                Margin = new Thickness(0, 0, 5, 5),
                FontSize = 11.5,
            };
            btn.Click += (_, _) =>
            {
                _timer.SetMinutes(mins);
                UpdateTimerVisuals();
                if (mins > 0)
                    ShowToast($"{AppStrings.Get("timer_label", Lang)}: {mins} min");
            };
            TimerPresetsPanel.Children.Add(btn);
        }
    }

    private void BuildCategoryPills()
    {
        CategoryPanel.Children.Clear();

        void AddPill(string label, SoundCategory? cat)
        {
            var selected = _selectedCategory == cat;
            var btn = new Button
            {
                Content = label,
                Style = (Style)FindResource("ObsidianButton"),
                Padding = new Thickness(9, 3, 9, 3),
                Margin = new Thickness(0, 0, 5, 5),
                FontSize = 11.5,
                Background = selected
                    ? new SolidColorBrush(Color.FromArgb(0x44, 0xF6, 0x99, 0x15))
                    : new SolidColorBrush(Color.FromArgb(0x1E, 0xFF, 0xFF, 0xFF)),
                BorderBrush = selected
                    ? new SolidColorBrush(Color.FromArgb(0x99, 0xF6, 0x99, 0x15))
                    : new SolidColorBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF)),
            };
            btn.Click += (_, _) =>
            {
                _selectedCategory = cat;
                BuildCategoryPills();
                RefreshSoundList();
            };
            CategoryPanel.Children.Add(btn);
        }

        AddPill(AppStrings.Get("all_categories", Lang), null);
        AddPill(SoundCatalog.GetCategoryLabel(SoundCategory.VipassanaBreath, Lang), SoundCategory.VipassanaBreath);
        AddPill(SoundCatalog.GetCategoryLabel(SoundCategory.Binaural, Lang), SoundCategory.Binaural);
        AddPill(SoundCatalog.GetCategoryLabel(SoundCategory.ScienceMeditation, Lang), SoundCategory.ScienceMeditation);
        AddPill(SoundCatalog.GetCategoryLabel(SoundCategory.Nature, Lang), SoundCategory.Nature);
    }

    private void RefreshSoundList()
    {
        var q = (SoundSearchBox.Text ?? string.Empty).Trim();
        SearchPlaceholder.Visibility = string.IsNullOrEmpty(SoundSearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;

        IEnumerable<SoundDefinition> items = SoundCatalog.Sounds;
        if (_selectedCategory.HasValue)
            items = items.Where(s => s.Category == _selectedCategory.Value);
        if (q.Length > 0)
        {
            items = items.Where(s =>
                s.NameEn.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                s.NameRu.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                s.NoteEn.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                s.NoteRu.Contains(q, StringComparison.OrdinalIgnoreCase));
        }

        _suppressListSelection = true;
        SoundsListBox.ItemsSource = items.Select(s => new SoundListItem
        {
            Definition = s,
            Title = SoundCatalog.GetLocalizedName(s, Lang),
            Subtitle = SoundCatalog.GetLocalizedNote(s, Lang),
            ShowProBadge = s.IsProOnly && !_isPro,
        }).ToList();
        SyncListSelection();
        _suppressListSelection = false;
    }

    private void SyncListSelection()
    {
        if (SoundsListBox.ItemsSource is not IEnumerable<SoundListItem> list) return;
        _suppressListSelection = true;
        SoundsListBox.SelectedItem = _settings.SilentMode
            ? null
            : list.FirstOrDefault(x => x.Definition.Index == _settings.SelectedSoundIndex);
        _suppressListSelection = false;
    }

    private void ApplyLocalization()
    {
        BackToMeditateBtn.Content = AppStrings.Get("back_to_meditate", Lang);
        HeadphonesPillText.Text = AppStrings.Get("use_headphones", Lang);
        AiHeaderTitle.Text = AppStrings.Get("ai_assistant_title", Lang);
        AskPlaceholder.Text = AppStrings.Get("ask_anything", Lang);
        SearchPlaceholder.Text = AppStrings.Get("search_sounds", Lang);
        TimerTitleText.Text = AppStrings.Get("timer_label", Lang);
        SilentModeBtn.Content = AppStrings.Get("no_sound", Lang);
        MenuDoneBtn.Content = Lang == AppLanguage.Ru ? "Готово" : Lang == AppLanguage.Zh ? "完成" : Lang == AppLanguage.Ko ? "완료" : "Done";
        SceneToggleBtn.Content = $"{AppStrings.Get("scene_photo", Lang)}: {(_settings.ScenePhotoEnabled ? "ON" : "OFF")}";
        ShortcutsHintText.Text = AppStrings.Get("shortcuts_hint", Lang);

        var doneLabel = Lang == AppLanguage.Ru ? "Готово" : Lang == AppLanguage.Zh ? "完成" : Lang == AppLanguage.Ko ? "완료" : "Done";
        ProModalTitleText.Text = AppStrings.Get("pro_modal_title", Lang);
        ProModalDescText.Text = AppStrings.Get("pro_modal_desc", Lang);
        ProKeyPlaceholder.Text = AppStrings.Get("pro_key_placeholder", Lang);
        ProPasteBtn.Content = AppStrings.Get("pro_paste", Lang);
        ProActivateBtn.Content = AppStrings.Get("pro_activate_btn", Lang);
        ProGetLinkBtn.Content = AppStrings.Get("pro_get_link", Lang);
        ProModalActiveDescText.Text = AppStrings.Get("pro_all_unlocked", Lang);
        ProModalDoneBtn.Content = doneLabel;

        if (_isPro)
        {
            ProOpenModalBtn.Content = "✓ " + AppStrings.Get("pro_active", Lang);
            ProOpenModalBtn.Foreground = new SolidColorBrush(Color.FromRgb(0x7C, 0xE3, 0x9B));
            ProOpenModalBtn.Background = new SolidColorBrush(Color.FromArgb(0x22, 0x4C, 0xAF, 0x50));
            ProOpenModalBtn.BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0x4C, 0xAF, 0x50));

            ProModalStatusText.Text = "✓ " + AppStrings.Get("pro_active", Lang);
            ProModalStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0x7C, 0xE3, 0x9B));
            ProModalStatusBadge.Background = new SolidColorBrush(Color.FromArgb(0x26, 0x4C, 0xAF, 0x50));
            ProModalStatusBadge.BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0x4C, 0xAF, 0x50));
            ProModalFreePanel.Visibility = Visibility.Collapsed;
            ProModalActivePanel.Visibility = Visibility.Visible;
        }
        else
        {
            ProOpenModalBtn.Content = AppStrings.Get("pro_unlock_cta", Lang);
            ProOpenModalBtn.Foreground = new SolidColorBrush(Color.FromRgb(0xF6, 0x99, 0x15));
            ProOpenModalBtn.Background = new SolidColorBrush(Color.FromArgb(0x20, 0xF6, 0x99, 0x15));
            ProOpenModalBtn.BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0xF6, 0x99, 0x15));

            ProModalStatusText.Text = AppStrings.Get("pro_status_free", Lang);
            ProModalStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0xF6, 0x99, 0x15));
            ProModalStatusBadge.Background = new SolidColorBrush(Color.FromArgb(0x26, 0xF6, 0x99, 0x15));
            ProModalStatusBadge.BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0xF6, 0x99, 0x15));
            ProModalFreePanel.Visibility = Visibility.Visible;
            ProModalActivePanel.Visibility = Visibility.Collapsed;
        }

        BuildTimerPresets();
        BuildCategoryPills();
        RefreshSoundList();
        UpdateStageLabels();
        _audio.UpdateLanguage(Lang);
    }

    private void ShowToast(string text)
    {
        ToastText.Text = text;
        ToastBanner.Visibility = Visibility.Visible;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    // === Event Handlers ===
    private void MenuToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_menuOpen) CloseMenu();
        else OpenMenu();
    }

    private void CloseMenu_Click(object sender, RoutedEventArgs e) => CloseMenu();
    private void MenuBackdropScrim_Click(object sender, MouseButtonEventArgs e) => CloseMenu();

    private void SoundsListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressListSelection) return;
        if (SoundsListBox.SelectedItem is SoundListItem item)
            SelectSound(item.Definition.Index, autoPlay: true);
    }

    private void SoundSearchBox_TextChanged(object sender, TextChangedEventArgs e) => RefreshSoundList();

    private void SilentMode_Click(object sender, RoutedEventArgs e)
    {
        _settings.SilentMode = true;
        _isPlaying = false;
        _audio.PauseOrStop();
        SettingsStore.Save(_settings);
        UpdateBackdrop(immediate: false);
        UpdateStageLabels();
        SyncListSelection();
        ShowToast(AppStrings.Get("no_sound", Lang));
    }

    private void Mute_Click(object sender, RoutedEventArgs e)
    {
        _audio.IsMuted = !_audio.IsMuted;
        MuteBtn.Content = _audio.IsMuted ? "🔇" : "🔊";
    }

    private void SceneToggle_Click(object sender, RoutedEventArgs e)
    {
        _settings.ScenePhotoEnabled = !_settings.ScenePhotoEnabled;
        SettingsStore.Save(_settings);
        SceneToggleBtn.Content = $"{AppStrings.Get("scene_photo", Lang)}: {(_settings.ScenePhotoEnabled ? "ON" : "OFF")}";
        UpdateBackdrop(immediate: false);
    }

    private void Lang_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button b && b.Tag is string tag && Enum.TryParse<AppLanguage>(tag, out var lang))
        {
            _settings.Language = lang;
            SettingsStore.Save(_settings);
            ApplyLocalization();
        }
    }

    private void OpenProModal()
    {
        // Never show a stale error message when opening the modal
        ProModalMessageText.Visibility = Visibility.Collapsed;
        ProModalMessageText.Text = string.Empty;
        ProKeyPlaceholder.Visibility = string.IsNullOrEmpty(ProKeyBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        ProModalOverlay.Visibility = Visibility.Visible;
        if (!_isPro)
            Dispatcher.BeginInvoke(() => ProKeyBox.Focus(), DispatcherPriority.Input);
    }

    private void CloseProModal()
    {
        ProModalOverlay.Visibility = Visibility.Collapsed;
        ProModalMessageText.Visibility = Visibility.Collapsed;
        ProModalMessageText.Text = string.Empty;
    }

    private void ProOpenModal_Click(object sender, RoutedEventArgs e) => OpenProModal();
    private void ProModalClose_Click(object sender, RoutedEventArgs e) => CloseProModal();
    private void ProModalBackdrop_Click(object sender, MouseButtonEventArgs e) => CloseProModal();

    private void ProKeyBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        ProKeyPlaceholder.Visibility = string.IsNullOrEmpty(ProKeyBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        if (ProModalMessageText.Visibility == Visibility.Visible)
        {
            ProModalMessageText.Visibility = Visibility.Collapsed;
            ProModalMessageText.Text = string.Empty;
        }
    }

    private void ProKeyBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            ProActivate_Click(this, new RoutedEventArgs());
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CloseProModal();
        }
    }

    private void ProPaste_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Clipboard.ContainsText())
            {
                ProKeyBox.Text = Clipboard.GetText().Trim();
                ProKeyBox.CaretIndex = ProKeyBox.Text.Length;
                ProKeyBox.Focus();
            }
        }
        catch
        {
            // Ignore clipboard lock errors
        }
    }

    private void ProGetLink_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("https://terhon.com") { UseShellExecute = true });
        }
        catch
        {
            // Ignore shell open errors
        }
    }

    private void ProActivate_Click(object sender, RoutedEventArgs e)
    {
        var key = ProKeyBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(key))
        {
            ProModalMessageText.Text = AppStrings.Get("pro_empty_key", Lang);
            ProModalMessageText.Visibility = Visibility.Visible;
            ProKeyBox.Focus();
            return;
        }

        var info = TerhonProLicense.VerifyCode(key);
        if (info == null)
        {
            ProModalMessageText.Text = AppStrings.Get("pro_invalid_key", Lang);
            ProModalMessageText.Visibility = Visibility.Visible;
            return;
        }

        _isPro = true;
        _settings.ProLicenseKey = info.Code;
        SettingsStore.Save(_settings);
        ProKeyBox.Text = string.Empty;
        ProModalMessageText.Visibility = Visibility.Collapsed;
        ApplyLocalization();
        ShowToast("✓ " + AppStrings.Get("pro_active", Lang));
    }

    private void AskInputBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        var hasText = !string.IsNullOrWhiteSpace(AskInputBox.Text);
        AskPlaceholder.Visibility = string.IsNullOrEmpty(AskInputBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        SendPromptBtn.Background = hasText
            ? new SolidColorBrush(Color.FromRgb(0xF6, 0x99, 0x15))
            : new SolidColorBrush(Color.FromArgb(0x24, 0xF5, 0xF2, 0xEC));
        SendPromptBtn.Foreground = hasText
            ? Brushes.Black
            : new SolidColorBrush(Color.FromRgb(0xF5, 0xF2, 0xEC));
    }

    private void AskInputBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            _ = SendCurrentPromptAsync();
        }
    }

    private void SendPrompt_Click(object sender, RoutedEventArgs e) => _ = SendCurrentPromptAsync();

    private async System.Threading.Tasks.Task SendCurrentPromptAsync()
    {
        var text = AskInputBox.Text?.Trim() ?? string.Empty;
        if (text.Length == 0) return;

        AskInputBox.Text = string.Empty;
        CloseMenu();
        MeditationStage.Visibility = Visibility.Collapsed;
        AiChatOverlay.Visibility = Visibility.Visible;
        BackToMeditateBtn.Visibility = Visibility.Visible;

        _chatItems.Add(new ChatBubbleItem { IsUser = true, Text = text });
        _chatHistory.Add(new ChatMessage(true, text, DateTime.UtcNow));
        ChatScrollViewer.ScrollToEnd();

        var endpoint = string.IsNullOrWhiteSpace(_settings.CustomAiBaseUrl)
            ? null
            : new AiEndpointConfig(_settings.CustomAiBaseUrl, _settings.CustomAiApiKey, _settings.CustomAiModel);

        var thinkingText = Lang == AppLanguage.Ru ? "Думаю..." : "Thinking...";
        var pendingBubble = new ChatBubbleItem { IsUser = false, Text = thinkingText };
        _chatItems.Add(pendingBubble);
        ChatScrollViewer.ScrollToEnd();

        var reply = await _assistant.AskAsync(text, _chatHistory, Lang, endpoint);
        var pendingIdx = _chatItems.IndexOf(pendingBubble);
        if (pendingIdx >= 0)
            _chatItems[pendingIdx] = new ChatBubbleItem { IsUser = false, Text = reply };
        else
            _chatItems.Add(new ChatBubbleItem { IsUser = false, Text = reply });

        _chatHistory.Add(new ChatMessage(false, reply, DateTime.UtcNow));
        ChatScrollViewer.ScrollToEnd();
    }

    private void BackToMeditate_Click(object sender, RoutedEventArgs e)
    {
        AiChatOverlay.Visibility = Visibility.Collapsed;
        BackToMeditateBtn.Visibility = Visibility.Collapsed;
        MeditationStage.Visibility = Visibility.Visible;
    }

    private void ToggleFullscreen()
    {
        if (!_isFullscreen)
        {
            _prevWindowState = WindowState;
            WindowState = WindowState.Maximized;
            _isFullscreen = true;
        }
        else
        {
            WindowState = _prevWindowState == WindowState.Maximized ? WindowState.Normal : _prevWindowState;
            _isFullscreen = false;
        }
    }

    private void Fullscreen_Click(object sender, RoutedEventArgs e) => ToggleFullscreen();
    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.FocusedElement is TextBox)
        {
            if (e.Key == Key.Escape)
            {
                Keyboard.ClearFocus();
                if (_menuOpen) CloseMenu();
                e.Handled = true;
            }
            return;
        }

        switch (e.Key)
        {
            case Key.Space:
                TogglePlayPause();
                e.Handled = true;
                break;
            case Key.Right:
                SelectSound(SoundCatalog.Step(_settings.SelectedSoundIndex, forward: true, _isPro), autoPlay: true);
                e.Handled = true;
                break;
            case Key.Left:
                SelectSound(SoundCatalog.Step(_settings.SelectedSoundIndex, forward: false, _isPro), autoPlay: true);
                e.Handled = true;
                break;

            case Key.M:
                Mute_Click(this, new RoutedEventArgs());
                e.Handled = true;
                break;
            case Key.F11:
                ToggleFullscreen();
                e.Handled = true;
                break;
            case Key.S:
                MenuToggle_Click(this, new RoutedEventArgs());
                e.Handled = true;
                break;
            case Key.Escape:
                if (ProModalOverlay.Visibility == Visibility.Visible)
                    CloseProModal();
                else if (_menuOpen)
                    CloseMenu();
                else if (AiChatOverlay.Visibility == Visibility.Visible)
                    BackToMeditate_Click(this, new RoutedEventArgs());
                else if (_isFullscreen)
                    ToggleFullscreen();
                e.Handled = true;
                break;
        }
    }
}
