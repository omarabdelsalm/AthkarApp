using System.Collections.ObjectModel;
using System.IO;
using AthkarApp.Models;
using AthkarApp.Services;
using Plugin.Maui.Audio;

namespace AthkarApp.Views;

public partial class SurahDetailPage : ContentPage
{
    private readonly IQuranApiService _quranApiService;
    private readonly IQuranDownloadService _quranDownloadService;
    private readonly Surah _surah;
    private bool _isAutoScrolling = false;
    private int  _scrollSpeed = 1;
    private int  _currentIndex = 0;
    private static readonly HttpClient _sharedHttpClient = new();
    private IAudioPlayer _audioPlayer;
    private bool _isPlaying;
    public System.Windows.Input.ICommand PlayAyahCommand { get; }


    public SurahDetailPage(IQuranApiService quranApiService, IQuranDownloadService quranDownloadService, Surah surah)
    {
        InitializeComponent();
        _quranApiService = quranApiService;
        _quranDownloadService = quranDownloadService;
        _surah = surah;
        PlayAyahCommand = new Command<Ayah>(async (ayah) => await PlayAyahAudio(ayah.Audio));
        BindingContext = this;

        SurahNameLabel.Text = $"{_surah.Name} ({_surah.EnglishName})";
        SurahInfoLabel.Text = $"عدد الآيات: {_surah.NumberOfAyahs} | {_surah.RevelationType}";

        UpdateDownloadStatus();
        ApplyReaderTheme(Preferences.Default.Get("Mushaf_ReaderTheme", "sepia"));
        LoadAyahs();
    }

    private void UpdateDownloadStatus()
    {
        _surah.IsDownloaded = _quranDownloadService.IsSurahDownloaded(_surah.Number);
        if (_surah.IsDownloaded)
        {
            DownloadButton.Text = "✓ تم التحميل (متاح بدون إنترنت)";
            DownloadButton.BackgroundColor = Color.FromArgb("#2C6E2C");
            DownloadButton.IsEnabled = false;
        }
    }

    private async void LoadAyahs()
    {
        try
        {
            var ayahs = await _quranApiService.GetAyahsAsync(_surah.Number);
            AyahsCollectionView.ItemsSource = ayahs;
        }
        catch (Exception ex)
        {
            await DisplayAlert("خطأ", $"فشل تحميل الآيات: {ex.Message}\nتأكد من الاتصال بالإنترنت.", "حسناً");
        }
    }


    private async Task PlayAyahAudio(string audioUrl)
    {
        try
        {
            if (string.IsNullOrEmpty(audioUrl)) return;

            // إيقاف أي تلاوة جارية
            if (_audioPlayer != null && _isPlaying)
            {
                _audioPlayer.Stop();
                _audioPlayer.Dispose();
            }

            // ملاحظة: تلاوة الآيات المنفردة لا تدعم حالياً التخزين المحلي الكامل لكل آية لتوفير المساحة
            // ولكن يتم تحميلها عند الحاجة. في حال الرغبة في دعم كامل، يمكن تعديل QuranDownloadService
            var audioBytes = await _sharedHttpClient.GetByteArrayAsync(audioUrl);
            var memoryStream = new MemoryStream(audioBytes);

            var audioManager = AudioManager.Current;
            _audioPlayer = audioManager.CreatePlayer(memoryStream);
            
            _audioPlayer.Play();
            _isPlaying = true;

            StopButton.IsEnabled = true;

            _audioPlayer.PlaybackEnded += (s, args) =>
            {
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    _isPlaying = false;
                    StopButton.IsEnabled = false;
                    memoryStream.Dispose();
                });
            };
        }
        catch (Exception ex)
        {
            await DisplayAlert("خطأ", $"فشل تشغيل آية: {ex.Message}\nتأكد من الاتصال بالإنترنت.", "حسناً");
        }
    }

    private async void OnPlayTafseer(object sender, EventArgs e)
    {
        try
        {
            // إيقاف أي تلاوة جارية
            if (_audioPlayer != null && _isPlaying)
            {
                _audioPlayer.Stop();
                _audioPlayer.Dispose();
                _audioPlayer = null;
            }

            Stream audioStream;

            if (_quranDownloadService.IsSurahDownloaded(_surah.Number))
            {
                // تشغيل من الملف المحلي
                var path = _quranDownloadService.GetSurahAudioPath(_surah.Number);
                audioStream = File.OpenRead(path);
            }
            else
            {
                // تحميل مؤقت وتشغيل من الرابط
                PlayButton.Text = "⏳ جاري التحميل...";
                PlayButton.IsEnabled = false;

                var folderName = Preferences.Default.Get("SelectedReciterFolder", "mishaari_raashid_al_3afaasee");
                var audioUrl = $"https://download.quranicaudio.com/quran/{folderName}/{_surah.Number:000}.mp3";
                var audioBytes = await _sharedHttpClient.GetByteArrayAsync(audioUrl);
                audioStream = new MemoryStream(audioBytes);
            }

            PlayButton.Text = "▶ تشغيل التلاوة";

            var audioManager = AudioManager.Current;
            _audioPlayer = audioManager.CreatePlayer(audioStream);

            _audioPlayer.Play();
            _isPlaying = true;

            PlayButton.IsEnabled = false;
            StopButton.IsEnabled = true;

            _audioPlayer.PlaybackEnded += (s, args) =>
            {
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    _isPlaying = false;
                    PlayButton.IsEnabled = true;
                    StopButton.IsEnabled = false;
                    audioStream.Dispose();
                });
            };
        }
        catch (Exception ex)
        {
            PlayButton.Text = "▶ تشغيل التلاوة";
            PlayButton.IsEnabled = true;
            await DisplayAlert("خطأ", $"فشل تشغيل التلاوة: {ex.Message}", "حسناً");
        }
    }

    private async void OnDownloadClicked(object sender, EventArgs e)
    {
        try
        {
            DownloadButton.IsVisible = false;
            DownloadProgressLayout.IsVisible = true;
            DownloadProgressBar.Progress = 0;
            DownloadStatusLabel.Text = "بدء التحميل...";

            await _quranDownloadService.DownloadSurahAsync(_surah, (progress) =>
            {
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    DownloadProgressBar.Progress = progress;
                    DownloadStatusLabel.Text = $"جاري التحميل... {progress:P0}";
                });
            });

            DownloadProgressLayout.IsVisible = false;
            DownloadButton.IsVisible = true;
            UpdateDownloadStatus();
            
            await DisplayAlert("تم بنجاح", "تم تحميل السورة بنجاح وهي الآن متاحة بدون إنترنت.", "حسناً");
        }
        catch (Exception ex)
        {
            DownloadProgressLayout.IsVisible = false;
            DownloadButton.IsVisible = true;
            await DisplayAlert("خطأ", $"فشل التحميل: {ex.Message}", "حسناً");
        }
    }

    private void OnStopTafseer(object sender, EventArgs e)
    {
        if (_audioPlayer != null && _isPlaying)
        {
            _audioPlayer.Stop();
            _audioPlayer.Dispose();
            _isPlaying = false;
        }

        PlayButton.IsEnabled = true;
        StopButton.IsEnabled = false;
    }

    // ===================== التحرك التلقائي (Auto-Scroll) =====================

    private void OnAutoScrollClicked(object sender, EventArgs e)
    {
        if (_isAutoScrolling) StopAutoScroll();
        else StartAutoScroll();
    }

    private void StartAutoScroll()
    {
        _isAutoScrolling = true;
        AutoScrollBtn.Text = "⏹️";
        SpeedControls.IsVisible = true;
        _currentIndex = 0;
        RunAutoScrollStep();
    }

    private void StopAutoScroll()
    {
        _isAutoScrolling = false;
        AutoScrollBtn.Text = "▶️";
        SpeedControls.IsVisible = false;
    }

    private void OnSpeedClicked(object sender, EventArgs e)
    {
        if (sender is Button btn && int.TryParse(btn.CommandParameter?.ToString(), out int speed))
        {
            _scrollSpeed = speed;
            foreach (var child in SpeedControls.Children)
            {
                if (child is Button b)
                    b.BackgroundColor = (b.CommandParameter?.ToString() == speed.ToString()) 
                        ? Color.FromArgb("#88FFFFFF") : Color.FromArgb("#44FFFFFF");
            }
        }
    }

    private async void RunAutoScrollStep()
    {
        if (!_isAutoScrolling) return;

        var ayahs = AyahsCollectionView.ItemsSource as System.Collections.Generic.IEnumerable<Ayah>;
        if (ayahs == null) return;
        
        int count = ayahs.Count();
        if (_currentIndex >= count)
        {
            StopAutoScroll();
            return;
        }

        // Scroll to the next Ayah
        AyahsCollectionView.ScrollTo(_currentIndex, position: ScrollToPosition.Center, animate: true);
        _currentIndex++;

        // Wait based on speed (slower speed = longer delay between Ayahs)
        // 1x = 3.5s per Ayah, 2x = 2.5s, 3x = 1.5s
        int delayMs = 3500 - ((_scrollSpeed - 1) * 1000);
        await Task.Delay(delayMs);

        if (_isAutoScrolling)
        {
            RunAutoScrollStep();
        }
    }

    // ===================== الإعدادات والمظهر =====================

    private async void OnThemeIconTapped(object sender, EventArgs e)
    {
        string title = "اختر مظهر المصحف:";
        
        string themeSepia = "📜 كلاسيكي (Sepia)";
        string themeDark = "🌙 مظلم (Dark)";
        string themeLight = "☀️ حديث (Light)";

        string action = await DisplayActionSheet(title, "إلغاء", null, themeSepia, themeDark, themeLight);

        if (action == themeSepia)
        {
            ApplyReaderTheme("sepia");
        }
        else if (action == themeDark)
        {
            ApplyReaderTheme("dark");
        }
        else if (action == themeLight)
        {
            ApplyReaderTheme("light");
        }
    }

    private void ApplyReaderTheme(string theme)
    {
        Preferences.Default.Set("Mushaf_ReaderTheme", theme);

        switch (theme)
        {
            case "dark":
                Resources["ReaderPageBg"] = Color.FromArgb("#121212");
                Resources["ReaderAyahBg"] = Color.FromArgb("#1E1E1E");
                Resources["ReaderAyahBorder"] = Color.FromArgb("#2E2E2E");
                Resources["ReaderAyahText"] = Color.FromArgb("#4CAF50"); // الأخضر المشع
                Resources["ReaderHeaderBg"] = Color.FromArgb("#1E1E1E");
                Resources["ReaderButtonsBg"] = Color.FromArgb("#121212");
                break;
            case "light":
                Resources["ReaderPageBg"] = Color.FromArgb("#FFFFFF");
                Resources["ReaderAyahBg"] = Color.FromArgb("#FFFFFF");
                Resources["ReaderAyahBorder"] = Color.FromArgb("#E0E0E0");
                Resources["ReaderAyahText"] = Color.FromArgb("#1A1A1A");
                Resources["ReaderHeaderBg"] = Color.FromArgb("#2C6E2C");
                Resources["ReaderButtonsBg"] = Color.FromArgb("#F5F5F5");
                break;
            case "sepia":
            default:
                Resources["ReaderPageBg"] = Color.FromArgb("#F5F5F0");
                Resources["ReaderAyahBg"] = Color.FromArgb("#FFFFFF");
                Resources["ReaderAyahBorder"] = Color.FromArgb("#E0DDD5");
                Resources["ReaderAyahText"] = Color.FromArgb("#2C6E2C");
                Resources["ReaderHeaderBg"] = Color.FromArgb("#2C6E2C");
                Resources["ReaderButtonsBg"] = Color.FromArgb("#F5F5F0");
                break;
        }
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        if (_audioPlayer != null)
        {
            try
            {
                if (_isPlaying) _audioPlayer.Stop();
                _audioPlayer.Dispose();
            }
            catch { }
            finally
            {
                _audioPlayer = null;
                _isPlaying = false;
            }
        }
    }
}