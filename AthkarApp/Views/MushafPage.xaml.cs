using System.Collections.ObjectModel;
using System.Diagnostics;
using AthkarApp.Models;
using AthkarApp.Services;
using Plugin.Maui.Audio;

namespace AthkarApp.Views;

public class SurahIndexModel
{
    public int SurahNumber { get; set; }
    public string SurahName { get; set; } = string.Empty;
    public string RevelationType { get; set; } = string.Empty;
    public int NumberOfAyahs { get; set; }
    public int StartPage { get; set; }
}

public class JuzIndexModel
{
    public int JuzNumber { get; set; }
    public string JuzName { get; set; } = string.Empty;
    public int StartPage { get; set; }
}

[QueryProperty(nameof(StartPage), "Page")]
public partial class MushafPage : ContentPage
{
    private readonly IMushafPageImageService _pageImageService;
    private readonly IQuranApiService _quranApiService;
    private readonly AchievementsService _achievementsService;
    private readonly IAudioManager _audioManager;

    private int _currentPage = 1;
    private bool _isNightMode = false;
    private bool _areToolbarsVisible = true;
    private bool _isKhatmahBannerActive = false;
    private bool _isPlayingAudio = false;
    private IAudioPlayer? _audioPlayer;
    private CancellationTokenSource? _audioCts;

    private List<Ayah> _currentPageAyahs = new();
    private Ayah? _selectedAyahForTafsir;
    private string _currentTafsirEdition = "ar.muyassar";
    private readonly HashSet<int> _readPagesToday = new();

    private readonly List<SurahIndexModel> _allSurahsList = new();
    private readonly List<JuzIndexModel> _allJuzsList = new();

    private const string LastReadPageKey = "Mushaf_LastReadPage";
    private const string BookmarkPageKey = "Mushaf_BookmarkPage";
    private const string NightModeKey = "Mushaf_IsNightMode";

    public MushafPage(
        IMushafPageImageService pageImageService,
        IQuranApiService quranApiService,
        AchievementsService achievementsService,
        IAudioManager audioManager)
    {
        InitializeComponent();

        _pageImageService = pageImageService;
        _quranApiService = quranApiService;
        _achievementsService = achievementsService;
        _audioManager = audioManager;

        InitIndexData();

        // استعادة الوضع الليلي المفضل
        _isNightMode = Preferences.Default.Get(NightModeKey, false);
        ApplyTheme(_isNightMode);

        // استعادة خيار التفسير المفضل
        _currentTafsirEdition = Preferences.Default.Get("Tafsir_SelectedEdition", "ar.muyassar");
        TafsirEditionPicker.SelectedIndex = GetEditionIndex(_currentTafsirEdition);

        // بدء القراءة من آخر صفحة توقف عندها المستخدم
        int savedPage = Preferences.Default.Get(LastReadPageKey, 1);
        if (savedPage < 1 || savedPage > 604) savedPage = 1;
        _currentPage = savedPage;

        LoadPage(_currentPage);
    }

    public string StartPage
    {
        set
        {
            if (int.TryParse(Uri.UnescapeDataString(value), out int pageNum))
            {
                if (pageNum >= 1 && pageNum <= 604)
                {
                    _currentPage = pageNum;
                    LoadPage(_currentPage);
                }
            }
        }
    }

    // ==================== تحميل وعرض الصفحة ====================

    private async void LoadPage(int pageNumber, bool forceReload = false)
    {
        if (pageNumber < 1) pageNumber = 1;
        if (pageNumber > 604) pageNumber = 604;
        _currentPage = pageNumber;

        // إيقاف أي تلاوة صوتية جارية عند تغيير الصفحة
        StopAudio();
        ResetZoom();

        // 1. تحديث بيانات الشريط العلوي وشارة الصفحة فوراً
        var pageInfo = _pageImageService.GetPageInfo(pageNumber);
        CurrentSurahLabel.Text = pageInfo.SurahName.StartsWith("سورة") ? pageInfo.SurahName : $"سورة {pageInfo.SurahName}";
        JuzLabel.Text = pageInfo.JuzName;
        PageNumberBadgeLabel.Text = pageNumber.ToString();
        TafsirSheetTitle.Text = $"📖 تفسير آيات صفحة {pageNumber} ({pageInfo.SurahName})";

        // تحديث حالة العلامة المرجعية
        int savedBookmark = Preferences.Default.Get(BookmarkPageKey, 0);
        BookmarkHeaderIcon.Opacity = (savedBookmark == pageNumber) ? 1.0 : 0.5;

        // حفظ الصفحة في الذاكرة لتسجيل آخر قراءة
        Preferences.Default.Set(LastReadPageKey, pageNumber);

        // تسجيل إنجاز القراءة اليومي
        if (!_readPagesToday.Contains(pageNumber))
        {
            _readPagesToday.Add(pageNumber);
            _achievementsService.AddQuranPage();
        }
        CheckKhatmahProgress();

        // 2. تحميل صورة الصفحة (محلياً أو تنزيلها مع كاش سريع)
        OfflineView.IsVisible = false;
        PageLoader.IsRunning = true;
        PageLoader.IsVisible = true;

        try
        {
            string? imagePath = await _pageImageService.GetPageImagePathAsync(pageNumber, _isNightMode);

            PageLoader.IsRunning = false;
            PageLoader.IsVisible = false;

            if (!string.IsNullOrEmpty(imagePath) && File.Exists(imagePath))
            {
                PageImageView.Source = ImageSource.FromFile(imagePath);
                OfflineView.IsVisible = false;
            }
            else
            {
                PageImageView.Source = null;
                OfflineView.IsVisible = true;
            }

            // تحميل الصفحات المجاورة في الخلفية لتسريع التقليب
            _pageImageService.PreloadAdjacentPages(pageNumber, _isNightMode);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Error loading page image: {ex.Message}");
            PageLoader.IsRunning = false;
            PageLoader.IsVisible = false;
            OfflineView.IsVisible = true;
        }

        // 3. جلب بيانات الآيات لهذه الصفحة للتفسير والتلاوة في الخلفية
        _ = LoadPageAyahsAsync(pageNumber);
    }

    private async Task LoadPageAyahsAsync(int pageNumber)
    {
        try
        {
            var data = await _quranApiService.GetPageAsync(pageNumber);
            if (data?.Ayahs != null && data.Ayahs.Any())
            {
                _currentPageAyahs = data.Ayahs;

                // تحديث اسم السورة الحقيقي من الآيات إن وجد
                var firstAyah = _currentPageAyahs.FirstOrDefault();
                if (firstAyah?.Surah != null && !string.IsNullOrEmpty(firstAyah.Surah.Name))
                {
                    string cleanName = firstAyah.Surah.Name;
                    cleanName = System.Text.RegularExpressions.Regex.Replace(cleanName, @"^سُ?و?ر?َ?ة?ُ?\s*", "").Trim();
                    CurrentSurahLabel.Text = $"سورة {cleanName}";
                }
            }
            else
            {
                _currentPageAyahs = new List<Ayah>();
            }
        }
        catch
        {
            _currentPageAyahs = new List<Ayah>();
        }
    }

    private void OnRetryDownloadClicked(object sender, EventArgs e)
    {
        LoadPage(_currentPage, true);
    }

    // ==================== التنقل والإيماءات والتكبير ====================

    private double _currentScale = 1;
    private double _startScale = 1;
    private double _xOffset = 0;
    private double _yOffset = 0;

    private void OnPagePinchUpdated(object? sender, PinchGestureUpdatedEventArgs e)
    {
        if (e.Status == GestureStatus.Started)
        {
            _startScale = PageImageView.Scale;
            PageImageView.AnchorX = 0.5;
            PageImageView.AnchorY = 0.5;
        }
        else if (e.Status == GestureStatus.Running)
        {
            _currentScale += (e.Scale - 1) * _startScale;
            _currentScale = Math.Clamp(_currentScale, 1.0, 3.5);
            PageImageView.Scale = _currentScale;
            ResetZoomBtn.IsVisible = _currentScale > 1.15;
        }
        else if (e.Status == GestureStatus.Completed)
        {
            if (_currentScale <= 1.05)
            {
                ResetZoom();
            }
        }
    }

    private void OnPagePanUpdated(object? sender, PanUpdatedEventArgs e)
    {
        if (PageImageView.Scale <= 1.05) return;

        if (e.StatusType == GestureStatus.Running)
        {
            PageImageView.TranslationX = _xOffset + e.TotalX;
            PageImageView.TranslationY = _yOffset + e.TotalY;
        }
        else if (e.StatusType == GestureStatus.Completed)
        {
            _xOffset = PageImageView.TranslationX;
            _yOffset = PageImageView.TranslationY;
        }
    }

    private async void OnPageDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (PageImageView.Scale > 1.15)
        {
            ResetZoom();
        }
        else
        {
            _currentScale = 2.0;
            ResetZoomBtn.IsVisible = true;
            await PageImageView.ScaleTo(2.0, 220, Easing.CubicOut);
        }
    }

    private void OnResetZoomClicked(object? sender, EventArgs e)
    {
        ResetZoom();
    }

    private void ResetZoom()
    {
        _currentScale = 1.0;
        _startScale = 1.0;
        _xOffset = 0;
        _yOffset = 0;
        ResetZoomBtn.IsVisible = false;
        PageImageView.ScaleTo(1.0, 150, Easing.CubicOut);
        PageImageView.TranslateTo(0, 0, 150, Easing.CubicOut);
    }

    private void OnSwipeLeft(object sender, SwipedEventArgs e)
    {
        if (PageImageView.Scale > 1.15) return;
        // سحب لليسار = الصفحة التالية في المصحف
        GoToNextPage();
    }

    private void OnSwipeRight(object sender, SwipedEventArgs e)
    {
        if (PageImageView.Scale > 1.15) return;
        // سحب لليمين = الصفحة السابقة في المصحف
        GoToPrevPage();
    }

    private void OnLeftPageTapped(object sender, TappedEventArgs e)
    {
        if (PageImageView.Scale > 1.15) return;
        // نقر الثلث الأيسر من الشاشة = الصفحة التالية
        GoToNextPage();
    }

    private void OnRightPageTapped(object sender, TappedEventArgs e)
    {
        if (PageImageView.Scale > 1.15) return;
        // نقر الثلث الأيمن من الشاشة = الصفحة السابقة
        GoToPrevPage();
    }

    private void OnCenterScreenTapped(object sender, TappedEventArgs e)
    {
        // نقر الثلث الأوسط من الشاشة = التبديل بين وضع القراءة الصافية (ملء الشاشة) ووضع الأشرطة
        ToggleToolbars();
    }

    private async void GoToNextPage()
    {
        if (_currentPage < 604)
        {
            await AnimatePageTransition(true);
            LoadPage(_currentPage + 1);
        }
    }

    private async void GoToPrevPage()
    {
        if (_currentPage > 1)
        {
            await AnimatePageTransition(false);
            LoadPage(_currentPage - 1);
        }
    }

    private async Task AnimatePageTransition(bool isNext)
    {
        try
        {
            // تأثير انتقال ناعم جداً
            await OuterPageBorder.FadeTo(0.4, 70);
            await OuterPageBorder.FadeTo(1.0, 100);
        }
        catch
        {
            // تجاهل أي خطأ في التحريك
        }
    }

    private void ToggleToolbars()
    {
        _areToolbarsVisible = !_areToolbarsVisible;

        HeaderUI.FadeTo(_areToolbarsVisible ? 1.0 : 0.0, 180);
        HeaderUI.IsVisible = _areToolbarsVisible;

        FloatingToolbarUI.FadeTo(_areToolbarsVisible ? 1.0 : 0.0, 180);
        FloatingToolbarUI.IsVisible = _areToolbarsVisible;

        PageBadgeUI.FadeTo(_areToolbarsVisible ? 1.0 : 0.0, 180);
        PageBadgeUI.IsVisible = _areToolbarsVisible;

        if (_isKhatmahBannerActive)
        {
            KhatmahBannerUI.FadeTo(_areToolbarsVisible ? 1.0 : 0.0, 180);
            KhatmahBannerUI.IsVisible = _areToolbarsVisible;
        }
        else
        {
            KhatmahBannerUI.IsVisible = false;
        }
    }

    // ==================== المظهر والوضع الليلي ====================

    private void OnNightModeTapped(object sender, TappedEventArgs e)
    {
        _isNightMode = !_isNightMode;
        Preferences.Default.Set(NightModeKey, _isNightMode);
        ApplyTheme(_isNightMode);
        LoadPage(_currentPage);
    }

    private void ApplyTheme(bool isNight)
    {
        Color pageBg = isNight ? Color.FromArgb("#121212") : Color.FromArgb("#FAF6EE");
        Color paperColor = isNight ? Color.FromArgb("#181818") : Color.FromArgb("#FFFDF8");
        Color frameBorder = isNight ? Color.FromArgb("#7A6230") : Color.FromArgb("#C5A059");
        Color innerFrameBorder = isNight ? Color.FromArgb("#5A4822") : Color.FromArgb("#D4B06A");
        Color headerBg = isNight ? Color.FromArgb("#192D1F") : Color.FromArgb("#1E6B37");
        Color toolbarBg = isNight ? Color.FromArgb("#2C2618") : Color.FromArgb("#D4A359");
        Color badgeBg = isNight ? Color.FromArgb("#192D1F") : Color.FromArgb("#1E6B37");
        Color sheetBg = isNight ? Color.FromArgb("#1E1E1E") : Color.FromArgb("#FFFFFF");
        Color textPrimary = isNight ? Color.FromArgb("#E0E0E0") : Color.FromArgb("#1A1A1A");
        Color textSecondary = isNight ? Color.FromArgb("#A0A0A0") : Color.FromArgb("#666666");
        Color cardBg = isNight ? Color.FromArgb("#2A2A2A") : Color.FromArgb("#F8F5EE");

        // 1. التعيين المباشر الصريح لجميع العناصر لمنع أي تداخل مع ثيم النظام الداكن
        BackgroundColor = pageBg;
        if (RootGrid != null) RootGrid.BackgroundColor = pageBg;
        if (OuterPageBorder != null)
        {
            OuterPageBorder.Background = new SolidColorBrush(paperColor);
            OuterPageBorder.Stroke = new SolidColorBrush(frameBorder);
        }
        if (InnerPageBorder != null)
        {
            InnerPageBorder.Background = new SolidColorBrush(paperColor);
            InnerPageBorder.Stroke = new SolidColorBrush(innerFrameBorder);
        }
        if (PageImageContainer != null)
        {
            PageImageContainer.BackgroundColor = paperColor;
        }

        if (HeaderUI != null) HeaderUI.BackgroundColor = headerBg;
        if (FloatingToolbarUI != null) FloatingToolbarUI.Background = new SolidColorBrush(toolbarBg);
        if (PageBadgeUI != null) PageBadgeUI.Background = new SolidColorBrush(badgeBg);

        if (NightModeIconLabel != null) NightModeIconLabel.Text = isNight ? "☀️" : "🌙";

        // 2. تحديث قواميس الموارد
        Resources["MushafPageBg"] = pageBg;
        Resources["MushafPagePaper"] = paperColor;
        Resources["MushafPagePaperBrush"] = new SolidColorBrush(paperColor);
        Resources["MushafFrameBorderBrush"] = new SolidColorBrush(frameBorder);
        Resources["MushafFrameInnerBorderBrush"] = new SolidColorBrush(innerFrameBorder);
        Resources["MushafHeaderBg"] = headerBg;
        Resources["MushafFrameBorder"] = frameBorder;
        Resources["MushafFrameInnerBorder"] = innerFrameBorder;
        Resources["MushafToolbarBg"] = toolbarBg;
        Resources["MushafBadgeBg"] = badgeBg;
        Resources["MushafSheetBg"] = sheetBg;
        Resources["MushafTextPrimary"] = textPrimary;
        Resources["MushafTextSecondary"] = textSecondary;
        Resources["MushafCardBg"] = cardBg;

        UpdateKhatmahBanner();
    }

    // ==================== لوحة التفسير (مطلب أساسي) ====================

    private async void OnTafsirTapped(object sender, EventArgs e)
    {
        TafsirOverlay.IsVisible = true;

        // التأكد من توفر آيات الصفحة
        if (!_currentPageAyahs.Any())
        {
            TafsirLoader.IsRunning = true;
            TafsirLoader.IsVisible = true;
            await LoadPageAyahsAsync(_currentPage);
            TafsirLoader.IsRunning = false;
            TafsirLoader.IsVisible = false;
        }

        PopulateAyahChips();
    }

    private void PopulateAyahChips()
    {
        AyahChipsLayout.Children.Clear();

        if (!_currentPageAyahs.Any())
        {
            SelectedAyahHeaderLabel.Text = "تنبيه";
            SelectedAyahTextLabel.Text = "لا توجد آيات محملة لهذه الصفحة حالياً. تأكد من اتصالك بالإنترنت.";
            TafsirContentLabel.Text = "";
            return;
        }

        foreach (var ayah in _currentPageAyahs)
        {
            var btn = new Button
            {
                Text = $"الآية {ayah.NumberInSurah}",
                FontSize = 12,
                CornerRadius = 14,
                HeightRequest = 32,
                Padding = new Thickness(12, 0),
                BackgroundColor = Color.FromArgb("#F0F0F0"),
                TextColor = Color.FromArgb("#333333"),
                BindingContext = ayah
            };

            btn.Clicked += (s, args) =>
            {
                if (s is Button b && b.BindingContext is Ayah clickedAyah)
                {
                    SelectAyahForTafsir(clickedAyah, b);
                }
            };

            AyahChipsLayout.Children.Add(btn);
        }

        // اختيار الآية الأولى افتراضياً
        if (AyahChipsLayout.Children.FirstOrDefault() is Button firstBtn && firstBtn.BindingContext is Ayah firstAyah)
        {
            SelectAyahForTafsir(firstAyah, firstBtn);
        }
    }

    private async void SelectAyahForTafsir(Ayah ayah, Button activeBtn)
    {
        _selectedAyahForTafsir = ayah;

        // تمييز الزر النشط
        foreach (var child in AyahChipsLayout.Children)
        {
            if (child is Button b)
            {
                b.BackgroundColor = (b == activeBtn) ? Color.FromArgb("#1E6B37") : Color.FromArgb("#F0F0F0");
                b.TextColor = (b == activeBtn) ? Colors.White : Color.FromArgb("#333333");
            }
        }

        string surahName = ayah.Surah?.Name ?? "";
        SelectedAyahHeaderLabel.Text = $"سورة {surahName} — الآية {ayah.NumberInSurah}";
        SelectedAyahTextLabel.Text = ayah.Text;

        // جلب نص التفسير
        TafsirLoader.IsRunning = true;
        TafsirLoader.IsVisible = true;
        TafsirContentLabel.Text = "";

        try
        {
            string result = await _quranApiService.GetAyahTranslationOrTafsirAsync(ayah.Number, _currentTafsirEdition);
            TafsirContentLabel.Text = result;
        }
        catch (Exception ex)
        {
            TafsirContentLabel.Text = "تعذر تحميل التفسير: " + ex.Message;
        }
        finally
        {
            TafsirLoader.IsRunning = false;
            TafsirLoader.IsVisible = false;
        }
    }

    private void OnTafsirEditionChanged(object sender, EventArgs e)
    {
        int index = TafsirEditionPicker.SelectedIndex;
        if (index < 0) return;

        _currentTafsirEdition = GetEditionIdFromIndex(index);
        Preferences.Default.Set("Tafsir_SelectedEdition", _currentTafsirEdition);

        if (_selectedAyahForTafsir != null)
        {
            var activeBtn = AyahChipsLayout.Children.OfType<Button>().FirstOrDefault(b => b.BindingContext == _selectedAyahForTafsir);
            if (activeBtn != null)
            {
                SelectAyahForTafsir(_selectedAyahForTafsir, activeBtn);
            }
        }
    }

    private string GetEditionIdFromIndex(int index) => index switch
    {
        0 => "ar.muyassar",
        1 => "ar.jalalayn",
        2 => "en.sahih",
        3 => "fr.hamidullah",
        4 => "ur.jandagarhi",
        _ => "ar.muyassar"
    };

    private int GetEditionIndex(string id) => id switch
    {
        "ar.muyassar" => 0,
        "ar.jalalayn" => 1,
        "en.sahih" => 2,
        "fr.hamidullah" => 3,
        "ur.jandagarhi" => 4,
        _ => 0
    };

    private async void OnPlaySingleAyahClicked(object sender, EventArgs e)
    {
        if (_selectedAyahForTafsir == null) return;

        try
        {
            string reciterId = Preferences.Default.Get("SelectedReciterId", "ar.alafasy");
            string audioUrl = _selectedAyahForTafsir.Audio;
            if (string.IsNullOrEmpty(audioUrl))
            {
                audioUrl = $"https://cdn.islamic.network/quran/audio/128/{reciterId}/{_selectedAyahForTafsir.Number}.mp3";
            }

            using var httpClient = new HttpClient();
            var audioBytes = await httpClient.GetByteArrayAsync(audioUrl);
            using var stream = new MemoryStream(audioBytes);

            _audioPlayer?.Stop();
            _audioPlayer?.Dispose();
            _audioPlayer = _audioManager.CreatePlayer(stream);
            _audioPlayer.Play();
        }
        catch (Exception ex)
        {
            await DisplayAlert("تنبيه", "تعذر تشغيل تلاوة الآية: " + ex.Message, "حسناً");
        }
    }

    private async void OnCopyTafsirClicked(object sender, EventArgs e)
    {
        if (_selectedAyahForTafsir == null) return;

        string copyText = $"﴿ {_selectedAyahForTafsir.Text} ﴾ [{SelectedAyahHeaderLabel.Text}]\n\nالتفسير:\n{TafsirContentLabel.Text}";
        await Clipboard.Default.SetTextAsync(copyText);
        await DisplayAlert("تم النسخ", "تم نسخ نص الآية مع تفسيرها إلى الحافظة بنجاح.", "حسناً");
    }

    private void OnCloseTafsirOverlay(object sender, EventArgs e)
    {
        TafsirOverlay.IsVisible = false;
    }

    private void OnTafsirPanelTapped(object sender, TappedEventArgs e)
    {
        // منع إغلاق اللوحة عند النقر على محتواها
    }

    // ==================== التلاوة الصوتية للصفحة ====================

    private async void OnAudioPlayTapped(object sender, TappedEventArgs e)
    {
        if (_isPlayingAudio)
        {
            StopAudio();
        }
        else
        {
            await StartPageAudioAsync();
        }
    }

    private async Task StartPageAudioAsync()
    {
        if (!_currentPageAyahs.Any())
        {
            await LoadPageAyahsAsync(_currentPage);
        }

        if (!_currentPageAyahs.Any())
        {
            await DisplayAlert("تنبيه", "تأكد من الاتصال بالإنترنت لبدء التلاوة الصوتية.", "حسناً");
            return;
        }

        _isPlayingAudio = true;
        AudioPlayIconLabel.Text = "⏸️";
        _audioCts?.Cancel();
        _audioCts = new CancellationTokenSource();
        var token = _audioCts.Token;

        _ = Task.Run(async () =>
        {
            string reciterId = Preferences.Default.Get("SelectedReciterId", "ar.alafasy");
            using var httpClient = new HttpClient();

            for (int i = 0; i < _currentPageAyahs.Count; i++)
            {
                if (token.IsCancellationRequested || !_isPlayingAudio) break;

                var ayah = _currentPageAyahs[i];
                string audioUrl = ayah.Audio;
                if (string.IsNullOrEmpty(audioUrl))
                {
                    audioUrl = $"https://cdn.islamic.network/quran/audio/128/{reciterId}/{ayah.Number}.mp3";
                }

                try
                {
                    var audioBytes = await httpClient.GetByteArrayAsync(audioUrl, token);
                    if (token.IsCancellationRequested) break;

                    var tcs = new TaskCompletionSource<bool>();

                    MainThread.BeginInvokeOnMainThread(() =>
                    {
                        try
                        {
                            var stream = new MemoryStream(audioBytes);
                            _audioPlayer?.Stop();
                            _audioPlayer?.Dispose();
                            _audioPlayer = _audioManager.CreatePlayer(stream);
                            _audioPlayer.PlaybackEnded += (s, args) => tcs.TrySetResult(true);
                            _audioPlayer.Play();
                        }
                        catch
                        {
                            tcs.TrySetResult(false);
                        }
                    });

                    await tcs.Task;
                }
                catch
                {
                    break;
                }
            }

            MainThread.BeginInvokeOnMainThread(() =>
            {
                StopAudio();
            });
        });
    }

    private void StopAudio()
    {
        _isPlayingAudio = false;
        AudioPlayIconLabel.Text = "▶️";
        _audioCts?.Cancel();
        _audioPlayer?.Stop();
        _audioPlayer?.Dispose();
        _audioPlayer = null;
    }

    // ==================== اختيار القارئ ====================

    private async void OnReciterTapped(object sender, EventArgs e)
    {
        var reciters = QuranReciter.GetPopularReciters();
        var options = reciters.Select(r => r.Name).ToArray();

        string currentReciterId = Preferences.Default.Get("SelectedReciterId", "ar.alafasy");
        var currentReciter = reciters.FirstOrDefault(r => r.Id == currentReciterId);

        string title = $"القارئ الحالي: {currentReciter?.Name ?? "مشاري العفاسي"}";
        string action = await DisplayActionSheet(title, "إلغاء", null, options);

        if (!string.IsNullOrEmpty(action) && action != "إلغاء")
        {
            var selected = reciters.FirstOrDefault(r => r.Name == action);
            if (selected != null && selected.Id != currentReciterId)
            {
                Preferences.Default.Set("SelectedReciterId", selected.Id);
                StopAudio();
                await DisplayAlert("تم التغيير", $"تم اختيار تلاوة الشيخ {selected.Name}.", "حسناً");
            }
        }
    }

    // ==================== الفواصل والعلامات المرجعية ====================

    private class CustomBookmarkItem
    {
        public int Page { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Note { get; set; } = string.Empty;
        public string Date { get; set; } = string.Empty;
    }

    private List<CustomBookmarkItem> GetCustomBookmarks()
    {
        try
        {
            string json = Preferences.Default.Get("Mushaf_BookmarksJson", "[]");
            return System.Text.Json.JsonSerializer.Deserialize<List<CustomBookmarkItem>>(json) ?? new();
        }
        catch { return new(); }
    }

    private void SaveCustomBookmarks(List<CustomBookmarkItem> list)
    {
        try
        {
            string json = System.Text.Json.JsonSerializer.Serialize(list);
            Preferences.Default.Set("Mushaf_BookmarksJson", json);
        }
        catch { }
    }

    private async void OnBookmarkTapped(object sender, EventArgs e)
    {
        int savedBookmark = Preferences.Default.Get(BookmarkPageKey, 0);
        var customList = GetCustomBookmarks();

        string action = await DisplayActionSheet("العلامات المرجعية والفواصل", "إلغاء", null,
            savedBookmark > 0 ? $"🔖 الانتقال للفاصلة السريعة (صفحة {savedBookmark})" : $"🔖 تعيين صفحة {_currentPage} كفاصلة سريعة",
            $"📝 حفظ صفحة {_currentPage} كفاصلة مخصصة بملاحظة",
            $"📋 استعراض الفواصل المحفوظة ({customList.Count})",
            savedBookmark == _currentPage ? "❌ إزالة الفاصلة السريعة من هذه الصفحة" : null);

        if (action != null && action.StartsWith("🔖 الانتقال للفاصلة السريعة"))
        {
            LoadPage(savedBookmark);
        }
        else if (action != null && action.StartsWith("🔖 تعيين صفحة"))
        {
            Preferences.Default.Set(BookmarkPageKey, _currentPage);
            BookmarkHeaderIcon.Opacity = 1.0;
            await DisplayAlert("تم الحفظ", $"تم تعيين صفحة {_currentPage} كفاصلة سريعة بنجاح.", "حسناً");
        }
        else if (action == $"📝 حفظ صفحة {_currentPage} كفاصلة مخصصة بملاحظة")
        {
            string title = await DisplayPromptAsync("اسم الفاصلة", "أدخل اسماً للفاصلة (مثال: ورد الحفظ، ورد التدبر):", "متابعة", "إلغاء", initialValue: "ورد القراءة");
            if (!string.IsNullOrWhiteSpace(title))
            {
                string note = await DisplayPromptAsync("ملاحظة", "أدخل ملاحظة أو فائدة حول الصفحة (اختياري):", "حفظ", "تخطي");
                customList.Add(new CustomBookmarkItem
                {
                    Page = _currentPage,
                    Title = title.Trim(),
                    Note = note?.Trim() ?? "",
                    Date = DateTime.Now.ToString("yyyy-MM-dd")
                });
                SaveCustomBookmarks(customList);
                BookmarkHeaderIcon.Opacity = 1.0;
                await DisplayAlert("تم", $"تمت إضافة فاصلة '{title}' لصفحة {_currentPage}.", "حسناً");
            }
        }
        else if (action != null && action.StartsWith("📋 استعراض الفواصل المحفوظة"))
        {
            if (customList.Count == 0)
            {
                await DisplayAlert("الفواصل المحفوظة", "لا توجد فواصل مخصصة محفوظة حالياً.", "حسناً");
                return;
            }

            var options = customList.Select(b => $"صفحة {b.Page} - {b.Title} ({b.Date})").ToArray();
            string selected = await DisplayActionSheet("اختر فاصلة للانتقال إليها:", "إلغاء", null, options);
            if (selected != null && selected != "إلغاء")
            {
                int idx = Array.IndexOf(options, selected);
                if (idx >= 0 && idx < customList.Count)
                {
                    var chosen = customList[idx];
                    string subAction = await DisplayActionSheet($"فاصلة: {chosen.Title}", "إلغاء", "حذف هذه الفاصلة", $"الانتقال لصفحة {chosen.Page}");
                    if (subAction == $"الانتقال لصفحة {chosen.Page}")
                    {
                        LoadPage(chosen.Page);
                    }
                    else if (subAction == "حذف هذه الفاصلة")
                    {
                        customList.RemoveAt(idx);
                        SaveCustomBookmarks(customList);
                        await DisplayAlert("تم", "تم حذف الفاصلة.", "حسناً");
                    }
                }
            }
        }
        else if (action == "❌ إزالة الفاصلة السريعة من هذه الصفحة")
        {
            Preferences.Default.Remove(BookmarkPageKey);
            BookmarkHeaderIcon.Opacity = 0.5;
            await DisplayAlert("تم", "تمت إزالة الفاصلة السريعة.", "حسناً");
        }
    }

    // ==================== الفهرس (السور والأجزاء) ====================

    private void InitIndexData()
    {
        _allSurahsList.Clear();
        foreach (var s in MushafPageImageService.AllSurahs)
        {
            _allSurahsList.Add(new SurahIndexModel
            {
                SurahNumber = s.SurahNumber,
                SurahName = s.SurahName,
                RevelationType = s.RevelationType,
                NumberOfAyahs = s.NumberOfAyahs,
                StartPage = s.StartPage
            });
        }

        _allJuzsList.Clear();
        for (int i = 1; i <= 30; i++)
        {
            var pInfo = _pageImageService.GetPageInfo(GetJuzStartPage(i));
            _allJuzsList.Add(new JuzIndexModel
            {
                JuzNumber = i,
                JuzName = $"الجزء {GetArabicJuzName(i)}",
                StartPage = GetJuzStartPage(i)
            });
        }
    }

    private static int GetJuzStartPage(int juz) => juz switch
    {
        1 => 1, 2 => 22, 3 => 42, 4 => 62, 5 => 82, 6 => 102, 7 => 121, 8 => 142,
        9 => 162, 10 => 182, 11 => 201, 12 => 222, 13 => 242, 14 => 262, 15 => 282,
        16 => 302, 17 => 322, 18 => 342, 19 => 362, 20 => 382, 21 => 402, 22 => 422,
        23 => 442, 24 => 462, 25 => 482, 26 => 502, 27 => 522, 28 => 542, 29 => 562,
        30 => 582, _ => 1
    };

    private static string GetArabicJuzName(int index)
    {
        string[] names = {
            "الأول", "الثاني", "الثالث", "الرابع", "الخامس",
            "السادس", "السابع", "الثامن", "التاسع", "العاشر",
            "الحادي عشر", "الثاني عشر", "الثالث عشر", "الرابع عشر", "الخامس عشر",
            "السادس عشر", "السابع عشر", "الثامن عشر", "التاسع عشر", "العشرون",
            "الحادي والعشرون", "الثاني والعشرون", "الثالث والعشرون", "الرابع والعشرون", "الخامس والعشرون",
            "السادس والعشرون", "السابع والعشرون", "الثامن والعشرون", "التاسع والعشرون", "الثلاثون"
        };
        if (index >= 1 && index <= 30) return names[index - 1];
        return index.ToString();
    }

    private void OnIndexTapped(object sender, EventArgs e)
    {
        IndexOverlay.IsVisible = true;
        SurahsCollectionView.ItemsSource = _allSurahsList;
        JuzsCollectionView.ItemsSource = _allJuzsList;
        SurahSearchBar.Text = "";
    }

    private void OnSurahSearchTextChanged(object sender, TextChangedEventArgs e)
    {
        string query = e.NewTextValue?.Trim() ?? "";
        if (string.IsNullOrEmpty(query))
        {
            SurahsCollectionView.ItemsSource = _allSurahsList;
        }
        else
        {
            SurahsCollectionView.ItemsSource = _allSurahsList
                .Where(s => s.SurahName.Contains(query, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }
    }

    private void OnSurahsTabClicked(object sender, EventArgs e)
    {
        SurahsTabBtn.BackgroundColor = Color.FromArgb("#1E6B37");
        SurahsTabBtn.TextColor = Colors.White;
        JuzsTabBtn.BackgroundColor = Color.FromArgb("#E0E0E0");
        JuzsTabBtn.TextColor = Color.FromArgb("#333333");

        SurahsCollectionView.IsVisible = true;
        JuzsCollectionView.IsVisible = false;
    }

    private void OnJuzsTabClicked(object sender, EventArgs e)
    {
        JuzsTabBtn.BackgroundColor = Color.FromArgb("#1E6B37");
        JuzsTabBtn.TextColor = Colors.White;
        SurahsTabBtn.BackgroundColor = Color.FromArgb("#E0E0E0");
        SurahsTabBtn.TextColor = Color.FromArgb("#333333");

        SurahsCollectionView.IsVisible = false;
        JuzsCollectionView.IsVisible = true;
    }

    private void OnSurahItemTapped(object sender, TappedEventArgs e)
    {
        if (e.Parameter is SurahIndexModel surah)
        {
            IndexOverlay.IsVisible = false;
            LoadPage(surah.StartPage);
        }
    }

    private void OnJuzItemTapped(object sender, TappedEventArgs e)
    {
        if (e.Parameter is JuzIndexModel juz)
        {
            IndexOverlay.IsVisible = false;
            LoadPage(juz.StartPage);
        }
    }

    private void OnCloseIndexOverlay(object sender, EventArgs e)
    {
        IndexOverlay.IsVisible = false;
    }

    // ==================== الانتقال السريع لصفحة ====================

    private void OnPageBadgeTapped(object sender, TappedEventArgs e)
    {
        ShowJumpDialog();
    }

    private async void OnSearchTapped(object sender, TappedEventArgs e)
    {
        string action = await DisplayActionSheet("البحث والانتقال في المصحف", "إلغاء", null,
            "🔢 الانتقال المباشر برقم الصفحة (1-604)",
            "🔍 البحث عن آية أو كلمة في القرآن",
            "📑 فهرس السور والأجزاء");

        if (action == "🔢 الانتقال المباشر برقم الصفحة (1-604)")
        {
            ShowJumpDialog();
        }
        else if (action == "🔍 البحث عن آية أو كلمة في القرآن")
        {
            string keyword = await DisplayPromptAsync("بحث في القرآن", "أدخل كلمة أو جزءاً من الآية للبحث:", "بحث", "إلغاء");
            if (!string.IsNullOrWhiteSpace(keyword))
            {
                var results = await _quranApiService.SearchAyahsAsync(keyword);
                if (results != null && results.Any())
                {
                    var options = results.Take(15).Select(a => $"({a.Surah?.Name ?? ("سورة " + a.SurahNumber)} - آية {a.NumberInSurah} - ص {a.Page}): {TruncateText(a.Text, 45)}").ToArray();
                    string picked = await DisplayActionSheet($"نتائج البحث ({results.Count}):", "إلغاء", null, options);
                    if (picked != null && picked != "إلغاء")
                    {
                        int index = Array.IndexOf(options, picked);
                        if (index >= 0 && index < results.Count)
                        {
                            LoadPage(results[index].Page);
                        }
                    }
                }
                else
                {
                    await DisplayAlert("نتائج البحث", "لم يتم العثور على آيات مطابقة. تأكد من مزامنة نصوص المصحف أوفلاين من شاشة السور.", "حسناً");
                }
            }
        }
        else if (action == "📑 فهرس السور والأجزاء")
        {
            IndexOverlay.IsVisible = true;
        }
    }

    private static string TruncateText(string text, int maxLen)
    {
        if (string.IsNullOrEmpty(text)) return "";
        return text.Length <= maxLen ? text : text.Substring(0, maxLen) + "...";
    }

    private void ShowJumpDialog()
    {
        JumpPageEntry.Text = _currentPage.ToString();
        JumpDialogOverlay.IsVisible = true;
        JumpPageEntry.Focus();
    }

    private void OnConfirmJumpClicked(object sender, EventArgs e)
    {
        if (int.TryParse(JumpPageEntry.Text, out int page) && page >= 1 && page <= 604)
        {
            JumpDialogOverlay.IsVisible = false;
            LoadPage(page);
        }
        else
        {
            DisplayAlert("تنبيه", "يرجى إدخال رقم صفحة صحيح بين 1 و 604.", "حسناً");
        }
    }

    private void OnCloseJumpDialog(object sender, EventArgs e)
    {
        JumpDialogOverlay.IsVisible = false;
    }

    // ==================== متابعة خطة الختمة ====================

    protected override void OnAppearing()
    {
        base.OnAppearing();
        UpdateKhatmahBanner();
    }

    private void UpdateKhatmahBanner()
    {
        if (KhatmahBannerUI == null || KhatmahBannerLabel == null || KhatmahBannerIcon == null)
            return;

        var snapshot = KhatmahProgressHelper.GetSnapshot();
        _isKhatmahBannerActive = snapshot.IsActive;

        if (!snapshot.IsActive)
        {
            KhatmahBannerUI.IsVisible = false;
            return;
        }

        Color accent = Color.FromArgb("#5EB670");
        try
        {
            if (!string.IsNullOrWhiteSpace(snapshot.ColorHex))
                accent = Color.FromArgb(snapshot.ColorHex);
        }
        catch { }

        KhatmahBannerUI.Stroke = new SolidColorBrush(accent);
        KhatmahBannerIcon.TextColor = accent;
        KhatmahBannerUI.BackgroundColor = _isNightMode ? Color.FromArgb("#1E1E1E") : Color.FromArgb("#FFFFFF");
        KhatmahBannerLabel.TextColor = _isNightMode ? Color.FromArgb("#E0E0E0") : Color.FromArgb("#1A1A1A");

        if (snapshot.IsCompleted)
        {
            KhatmahBannerLabel.Text = $"🎉 أتممت {snapshot.PlanName}";
        }
        else if (_currentPage >= snapshot.ExpectedPageToday)
        {
            KhatmahBannerLabel.Text = $"✅ أتممت ورد اليوم (ص {_currentPage} / {snapshot.ExpectedPageToday})";
        }
        else
        {
            int remaining = snapshot.ExpectedPageToday - _currentPage;
            KhatmahBannerLabel.Text = $"ورد اليوم: ص {_currentPage} من {snapshot.ExpectedPageToday} (متبقي {remaining})";
        }

        KhatmahBannerUI.IsVisible = _areToolbarsVisible;
    }

    private async void OnKhatmahBannerTapped(object sender, TappedEventArgs e)
    {
        await Shell.Current.GoToAsync("//KhatmahPage");
    }

    private async void CheckKhatmahProgress()
    {
        try
        {
            UpdateKhatmahBanner();

            var snapshot = KhatmahProgressHelper.GetSnapshot();
            if (!snapshot.IsActive || snapshot.IsCompleted)
                return;

            if (_currentPage >= snapshot.ExpectedPageToday)
            {
                string lastGoalDate = Preferences.Default.Get(KhatmahProgressHelper.LastGoalReachedDateKey, "");
                string todayStr = DateTime.Now.Date.ToString("yyyyMMdd");

                if (lastGoalDate != todayStr)
                {
                    Preferences.Default.Set(KhatmahProgressHelper.LastGoalReachedDateKey, todayStr);

                    if (_currentPage >= snapshot.EndPage)
                    {
                        bool finished = await DisplayAlert(
                            "تهانينا 🌟",
                            "لقد وصلت إلى آخر صفحة في ختمتك! هل أتممت قراءتها؟",
                            "نعم، أتممت الختمة",
                            "ليس بعد");

                        if (finished)
                        {
                            KhatmahProgressHelper.MarkCompleted();
                            UpdateKhatmahBanner();
                        }
                    }
                    else
                    {
                        await DisplayAlert("تهانينا 🌟", "لقد أتممت وردك اليومي من الختمة بنجاح! تقبل الله طاعتك.", "الحمد لله");
                    }
                }
            }
        }
        catch
        {
            // Ignore khatmah calculation errors
        }
    }

    // ==================== إدارة دورة الحياة والرجوع ====================

    private void OnFlyoutMenuTapped(object sender, TappedEventArgs e)
    {
        // فتح القائمة الجانبية للتطبيق (AppShell Flyout)
        Shell.Current.FlyoutIsPresented = true;
    }

    private async void OnHomeTapped(object sender, TappedEventArgs e)
    {
        // الرجوع للصفحة الرئيسية (الأذكار)
        await Shell.Current.GoToAsync("//AthkarPage");
    }

    private async void OnAutoScrollModeTapped(object? sender, TappedEventArgs e)
    {
        try
        {
            StopAudio();
            int surahNumber = 1;
            var surahMatch = MushafPageImageService.AllSurahs
                .Where(s => s.StartPage <= _currentPage)
                .OrderByDescending(s => s.StartPage)
                .FirstOrDefault();

            if (surahMatch.SurahNumber > 0)
            {
                surahNumber = surahMatch.SurahNumber;
            }

            await Shell.Current.GoToAsync($"{nameof(QuranUthmaniPage)}?SurahNumber={surahNumber}&PageNumber={_currentPage}");
        }
        catch (Exception ex)
        {
            await DisplayAlert("تنبيه", "تعذر الانتقال للقراءة التلقائية: " + ex.Message, "حسناً");
        }
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        StopAudio();
    }

    protected override bool OnBackButtonPressed()
    {
        // 1. إذا كانت أي نافذة منبثقة مفتوحة، نغلقها أولاً
        if (TafsirOverlay.IsVisible)
        {
            TafsirOverlay.IsVisible = false;
            return true;
        }
        if (IndexOverlay.IsVisible)
        {
            IndexOverlay.IsVisible = false;
            return true;
        }
        if (JumpDialogOverlay.IsVisible)
        {
            JumpDialogOverlay.IsVisible = false;
            return true;
        }

        // 2. إذا كانت الأشرطة مخفية (ملء الشاشة)، نظهرها أولاً
        if (!_areToolbarsVisible)
        {
            ToggleToolbars();
            return true;
        }

        // 3. إذا كان هناك صفحات في مسار التنقل نرجع للخلف
        if (Navigation.NavigationStack.Count > 1)
        {
            Navigation.PopAsync();
            return true;
        }

        // 4. الرجوع للصفحة الرئيسية في AppShell بدلاً من إغلاق التطبيق
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            await Shell.Current.GoToAsync("//AthkarPage");
        });
        return true;
    }
}
