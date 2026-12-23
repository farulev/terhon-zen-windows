#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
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
    public Visibility ProBadgeVisibility => Definition.IsProOnly ? Visibility.Visible : Visibility.Collapsed;
}

public sealed class ChatBubbleItem
{
    public required string Text { get; init; }
    public required bool IsUser { get; init; }
    public HorizontalAlignment Alignment => IsUser ? HorizontalAlignment.Right : HorizontalAlignment.Left;
    public Brush BubbleBackground => IsUser
        ? new SolidColorBrush(Color.FromArgb(0x38, 0xF6, 0x99, 0x15))
        : new SolidColorBrush(Color.FromArgb(0xCC, 0x16, 0x14, 0x12));
    public Brush BubbleBorder => IsUser
        ? new SolidColorBrush(Color.FromArgb(0x77, 0xF6, 0x99, 0x15))
        : new SolidColorBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF));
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
    private readonly DispatcherTimer _uiTimer;
    private readonly DispatcherTimer _secondTimer;
    private readonly DispatcherTimer _toastTimer;

    private bool _isPlaying;
    private bool _isPro;
    private bool _isFullscreen;
    private bool _useBackdropA = true;
    private bool _suppressListSelection;
    private SoundCategory? _selectedCategory;
    private WindowState _prevWindowState = WindowState.Normal;
    private double _breathPulsePhase;

    public MainWindow()
    {
        InitializeComponent();

        _assetsRoot = Path.Combine(AppContext.BaseDirectory, "Assets");
        _settings = SettingsStore.Load();
        _audio = new WindowsAudioHost(_assetsRoot);
        _audio.MasterVolume = _settings.MasterVolume;

        if (!string.IsNullOrWhiteSpace(_settings.ProLicenseKey))
            _isPro = TerhonProLicense.VerifyCode(_settings.ProLicenseKey) != null;

        ChatMessagesList.ItemsSource = _chatItems;
        VolumeSlider.Value = _settings.MasterVolume;

        _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _uiTimer.Tick += UiTimer_Tick;
        _uiTimer.Start();

        _secondTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _secondTimer.Tick += SecondTimer_Tick;
        _secondTimer.Start();

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.6) };
        _toastTimer.Tick += (_, _) => { ToastBanner.Visibility = Visibility.Collapsed; _toastTimer.Stop(); };

        BuildTimerPresets();
        BuildCategoryPills();
        ApplyLocalization();
        RefreshSoundList();
        UpdateBackdrop(immediate: true);
        UpdateStageLabels();

        Closed += (_, _) =>
        {
            _uiTimer.Stop();
            _secondTimer.Stop();
            _toastTimer.Stop();
            SettingsStore.Save(_settings);
            _audio.Dispose();
        };
    }

    private AppLanguage Lang => _settings.Language;

    private void UiTimer_Tick(object? sender, EventArgs e)
    {
        var dsp = _audio.ActiveDsp;
        var current = SoundCatalog.GetByIndex(_settings.SelectedSoundIndex);

        if (_isPlaying && !_settings.SilentMode && current.IsBreathPacer && dsp != null)
        {
            var lvl = Math.Clamp(dsp.BreathLevel, 0f, 1f);
            BreathHalo.Visibility = Visibility.Visible;
            var haloScale = 0.92 + 0.16 * lvl;
            BreathHaloScale.ScaleX = haloScale;
            BreathHaloScale.ScaleY = haloScale;
            BreathHalo.Opacity = 0.25 + 0.55 * lvl;

            var logoScale = 0.98 + 0.06 * lvl;
            LogoScale.ScaleX = logoScale;
            LogoScale.ScaleY = logoScale;
            LogoGlow.Opacity = 0.20 + 0.30 * lvl;

            if (!string.IsNullOrEmpty(dsp.BreathPhaseLabel))
                PrimaryStageLabel.Text = dsp.BreathPhaseLabel;
        }
        else if (_isPlaying && !_settings.SilentMode)
        {
            BreathHalo.Visibility = Visibility.Collapsed;
            _breathPulsePhase += 0.035;
            var pulse = 0.5 + 0.5 * Math.Sin(_breathPulsePhase);
            var s = 1.0 + 0.035 * pulse;
            LogoScale.ScaleX = s;
            LogoScale.ScaleY = s;
            LogoGlow.Opacity = 0.26 + 0.22 * pulse;
        }
        else
        {
            BreathHalo.Visibility = Visibility.Collapsed;
            LogoScale.ScaleX = 1.0;
            LogoScale.ScaleY = 1.0;
            LogoGlow.Opacity = 0.16;
        }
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
            TimerArcPath.Data = BuildArcGeometry(110, 110, 96, _timer.Progress);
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

    private void SelectSound(int index, bool autoPlay)
    {
        var def = SoundCatalog.GetByIndex(index);
        if (def.IsProOnly && !_isPro)
        {
            ShowToast(AppStrings.Get("pro_locked_hint", Lang));
            return;
        }

        _settings.SelectedSoundIndex = def.Index;
        _settings.SilentMode = false;
        SettingsStore.Save(_settings);

        if (autoPlay)
        {
            _isPlaying = true;
            _audio.PlaySound(def, Lang, crossfade: true);
        }
        else if (_isPlaying)
        {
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
            return;
        }

        _isPlaying = !_isPlaying;
        if (_isPlaying)
        {
            var s = SoundCatalog.GetByIndex(_settings.SelectedSoundIndex);
            _audio.PlaySound(s, Lang, crossfade: false);
        }
        else
        {
            _audio.PauseOrStop();
        }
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
            AnimateOpacity(incoming, 0.72, immediate ? 0 : 650);
            AnimateOpacity(outgoing, 0.0, immediate ? 0 : 650);
        }
        catch
        {
            // Keep obsidian background on decode error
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
            SecondaryStageLabel.Text = string.Empty;
            HeadphonesPill.Visibility = Visibility.Collapsed;
            return;
        }

        var def = SoundCatalog.GetByIndex(_settings.SelectedSoundIndex);
        PrimaryStageLabel.Text = SoundCatalog.GetLocalizedName(def, Lang);
        SecondaryStageLabel.Text = SoundCatalog.GetLocalizedNote(def, Lang);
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
        DrawerToggleBtn.Content = $"{AppStrings.Get("sounds_menu", Lang)} · {SoundCatalog.Sounds.Count}";
        AiHeaderTitle.Text = AppStrings.Get("ai_assistant_title", Lang);
        AskPlaceholder.Text = AppStrings.Get("ask_anything", Lang);
        VolumeTitleText.Text = AppStrings.Get("volume_label", Lang);
        TimerTitleText.Text = AppStrings.Get("timer_label", Lang);
        SilentModeBtn.Content = AppStrings.Get("no_sound", Lang);
        SceneToggleBtn.Content = $"{AppStrings.Get("scene_photo", Lang)}: {(_settings.ScenePhotoEnabled ? "ON" : "OFF")}";
        ShortcutsHintText.Text = AppStrings.Get("shortcuts_hint", Lang);

        if (_isPro)
        {
            ProActivationPanel.Visibility = Visibility.Collapsed;
            ProStatusText.Visibility = Visibility.Visible;
            ProStatusText.Text = "✓ " + AppStrings.Get("pro_active", Lang);
        }
        else
        {
            ProActivationPanel.Visibility = Visibility.Visible;
            ProStatusText.Visibility = Visibility.Collapsed;
            ProActivateBtn.Content = AppStrings.Get("pro_badge", Lang);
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
    private void LogoPlayPause_Click(object sender, MouseButtonEventArgs e) => TogglePlayPause();

    private void DrawerToggle_Click(object sender, RoutedEventArgs e)
    {
        SoundDrawer.Visibility = SoundDrawer.Visibility == Visibility.Visible
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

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

    private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_audio == null) return;
        var v = (float)Math.Clamp(e.NewValue, 0.0, 1.0);
        _settings.MasterVolume = v;
        _audio.MasterVolume = v;
        if (v > 0 && _audio.IsMuted)
        {
            _audio.IsMuted = false;
            MuteBtn.Content = "🔊";
        }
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

    private void ProActivate_Click(object sender, RoutedEventArgs e)
    {
        var key = ProKeyBox.Text?.Trim();
        var info = TerhonProLicense.VerifyCode(key);
        if (info == null)
        {
            ShowToast(AppStrings.Get("pro_invalid_key", Lang));
            return;
        }
        _isPro = true;
        _settings.ProLicenseKey = info.Code;
        SettingsStore.Save(_settings);
        ApplyLocalization();
        ShowToast(AppStrings.Get("pro_active", Lang));
    }

    private void AskInputBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        AskPlaceholder.Visibility = string.IsNullOrEmpty(AskInputBox.Text) ? Visibility.Visible : Visibility.Collapsed;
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
        SoundDrawer.Visibility = Visibility.Collapsed;
        MeditationStage.Visibility = Visibility.Collapsed;
        AiChatOverlay.Visibility = Visibility.Visible;
        BackToMeditateBtn.Visibility = Visibility.Visible;

        _chatItems.Add(new ChatBubbleItem { IsUser = true, Text = text });
        _chatHistory.Add(new ChatMessage(true, text, DateTime.UtcNow));
        ChatScrollViewer.ScrollToEnd();

        var endpoint = string.IsNullOrWhiteSpace(_settings.CustomAiBaseUrl)
            ? null
            : new AiEndpointConfig(_settings.CustomAiBaseUrl, _settings.CustomAiApiKey, _settings.CustomAiModel);

        var reply = await _assistant.AskAsync(text, _chatHistory, Lang, endpoint);
        _chatHistory.Add(new ChatMessage(false, reply, DateTime.UtcNow));
        _chatItems.Add(new ChatBubbleItem { IsUser = false, Text = reply });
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
        // Don't hijack typing in TextBoxes
        if (Keyboard.FocusedElement is TextBox)
        {
            if (e.Key == Key.Escape)
            {
                Keyboard.ClearFocus();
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
            case Key.Up:
                VolumeSlider.Value = Math.Min(1.0, VolumeSlider.Value + 0.05);
                e.Handled = true;
                break;
            case Key.Down:
                VolumeSlider.Value = Math.Max(0.0, VolumeSlider.Value - 0.05);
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
                DrawerToggle_Click(this, new RoutedEventArgs());
                e.Handled = true;
                break;
            case Key.Escape:
                if (AiChatOverlay.Visibility == Visibility.Visible)
                    BackToMeditate_Click(this, new RoutedEventArgs());
                else if (SoundDrawer.Visibility == Visibility.Visible)
                    SoundDrawer.Visibility = Visibility.Collapsed;
                else if (_isFullscreen)
                    ToggleFullscreen();
                e.Handled = true;
                break;
        }
    }
}
