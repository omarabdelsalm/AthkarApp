using AthkarApp.Services;
using AthkarApp.Models;

namespace AthkarApp.Views;

public partial class AthkarPage : ContentPage
{
    private readonly AthkarService _athkarService;
    private readonly ISoundService _soundService;
    private readonly IStreakService _streakService;
    private readonly AchievementsService _achievementsService;
    private List<AthkarCategory> _categories;
    private List<ThikrItem> _currentAthkarList;
    private int _currentIndex;
    private int _currentCount;

    public AthkarPage(AthkarService athkarService, ISoundService soundService, IStreakService streakService, AchievementsService achievementsService)
    {
        InitializeComponent();
        _athkarService = athkarService;
        _soundService = soundService;
        _streakService = streakService;
        _achievementsService = achievementsService;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        
        AthkarLabel.FontSize = Preferences.Default.Get("AthkarFontSize", 22.0);

        await LoadCategoriesAsync();

        var streakInfo = await _streakService.CheckAndUpdateStreakAsync();
        StreakLabel.Text = streakInfo.Count.ToString();

        if (streakInfo.IsNewDay)
        {
            await DisplayAlert("سلسلة الأذكار 🔥", streakInfo.Message, "الحمد لله");
        }
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        StopAutoPlayAll();
    }

    private void OnIncreaseFontSize(object sender, EventArgs e)
    {
        double currentSize = AthkarLabel.FontSize;
        if (currentSize < 40)
        {
            AthkarLabel.FontSize = currentSize + 2;
            Preferences.Default.Set("AthkarFontSize", AthkarLabel.FontSize);
        }
    }

    private void OnDecreaseFontSize(object sender, EventArgs e)
    {
        double currentSize = AthkarLabel.FontSize;
        if (currentSize > 14)
        {
            AthkarLabel.FontSize = currentSize - 2;
            Preferences.Default.Set("AthkarFontSize", AthkarLabel.FontSize);
        }
    }

    private async Task LoadCategoriesAsync()
    {
        _categories = await _athkarService.GetAllCategoriesAsync();
        CategoriesCollectionView.ItemsSource = _categories;
    }


    private void SetCurrentCategory(AthkarCategory category)
    {
        _currentAthkarList = category.AthkarList;
        _currentIndex = 0;
        _currentCount = 0;
        CategoryTitleLabel.Text = category.Name;
        
        SelectionView.IsVisible = false;
        ThikrView.IsVisible = true;
        
        UpdateDisplay();
    }

    private void UpdateDisplay()
    {
        if (_currentAthkarList != null && _currentAthkarList.Any())
        {
            var item = _currentAthkarList[_currentIndex];
            AthkarLabel.Text = item.Text;
            
            // عرض المرجع والمصدر بشكل منفصل واحترافي
            ReferenceLabel.Text = item.Reference;
            HadithSourceLabel.Text = item.HadithSource;
            HadithSourceLabel.IsVisible = !string.IsNullOrEmpty(item.HadithSource);

            TargetCountLabel.Text = item.Count > 1 ? $"الهدف: {item.Count}" : "";
            CounterLabel.Text = _currentCount.ToString();
            ProgressLabel.Text = $"{_currentIndex + 1} / {_currentAthkarList.Count}";
            
            bool isLastItem = _currentIndex == _currentAthkarList.Count - 1;
            bool isSabahOrMasaa = CategoryTitleLabel.Text == "أذكار الصباح" || CategoryTitleLabel.Text == "أذكار المساء";
            
            if (isLastItem && isSabahOrMasaa)
                NextButton.Text = "إتمام الورد ✅";
            else if (isLastItem)
                NextButton.Text = "العودة للبداية ↺";
            else
                NextButton.Text = "الذكر التالي ➔";
        }
        else
        {
            AthkarLabel.Text = "لا توجد أذكار في هذا القسم";
            ReferenceLabel.Text = "";
            TargetCountLabel.Text = "";
        }
    }

    private void OnCategoryTapped(object sender, TappedEventArgs e)
    {
        if (e.Parameter is AthkarCategory selectedCategory)
        {
            SetCurrentCategory(selectedCategory);
        }
    }

    private void OnBackToSelection(object sender, EventArgs e)
    {
        StopAutoPlayAll();
        StopSpeech();
        ThikrView.IsVisible = false;
        SelectionView.IsVisible = true;
    }

    private async void OnIncrementCount(object sender, EventArgs e)
    {
        if (_currentAthkarList == null || !_currentAthkarList.Any()) return;

        var currentItem = _currentAthkarList[_currentIndex];
        
        if (_currentCount < currentItem.Count)
        {
            _currentCount++;
            CounterLabel.Text = _currentCount.ToString();
            
            await CounterLabel.ScaleTo(1.2, 50);
            await CounterLabel.ScaleTo(1.0, 50);

            if (_currentCount >= currentItem.Count && _currentIndex < _currentAthkarList.Count - 1)
            {
                await Task.Delay(300);
                OnNextAthkar(null, null);
            }
        }
    }

    private void OnDecrementCount(object sender, EventArgs e)
    {
        if (_currentCount > 0)
        {
            _currentCount--;
            CounterLabel.Text = _currentCount.ToString();
        }
    }

    private void OnResetCounter(object sender, EventArgs e)
    {
        _currentCount = 0;
        CounterLabel.Text = "0";
    }

    private async void OnNextAthkar(object sender, EventArgs e)
    {
        StopSpeech();
        try 
        {
            if (_currentAthkarList != null && _currentAthkarList.Any())
            {
                if (NextButton.Text == "إتمام الورد ✅")
                {
                    _achievementsService.MarkAthkarCompleted(CategoryTitleLabel.Text);
                    await DisplayAlert("تهانينا", $"تقبل الله منك قراءة {CategoryTitleLabel.Text}.", "آمين");
                    OnBackToSelection(null, null);
                    return;
                }

                _currentIndex = (_currentIndex + 1) % _currentAthkarList.Count;
                _currentCount = 0;
                
                UpdateDisplay();

                AthkarLabel.Opacity = 0;
                ReferenceLabel.Opacity = 0;
                await Task.WhenAll(
                    AthkarLabel.FadeTo(1, 400),
                    ReferenceLabel.FadeTo(1, 400)
                );
            }
        }
        catch (Exception ex)
        {
            await DisplayAlert("تنبيه", $"حدث خطأ أثناء الانتقال: {ex.Message}", "موافق");
        }
    }

    private async void OnShareAthkar(object sender, EventArgs e)
    {
        if (_currentAthkarList != null && _currentIndex < _currentAthkarList.Count)
        {
            var item = _currentAthkarList[_currentIndex];
            
            string action = await DisplayActionSheet("اختر طريقة المشاركة", "إلغاء", null, "مشاركة كصورة (بطاقة)", "مشاركة كنص");
            
            if (action == "مشاركة كنص")
            {
                string shareText = $"🌟 {item.Text}\n\n📖 {item.Reference}\n\nتمت المشاركة من تطبيق \"أذكار\"";
                await Share.Default.RequestAsync(new ShareTextRequest
                {
                    Title = "مشاركة ذكر",
                    Text = shareText
                });
            }
            else if (action == "مشاركة كصورة (بطاقة)")
            {
                await ShareAsImageAsync(item);
            }
        }
    }

    private async Task ShareAsImageAsync(ThikrItem item)
    {
        try
        {
            await CommunityToolkit.Maui.Alerts.Toast.Make("جارٍ تجهيز البطاقة الدعوية...").Show();

            // إعداد النص في بطاقة المشاركة المخصصة
            ShareAthkarLabel.Text = item.Text;
            ShareReferenceLabel.Text = item.Reference;

            IScreenshotResult? screenshot = null;

            try
            {
                // إظهار البطاقة وتوسيطها لالتقاطها بجودة عالية
                ShareCardView.TranslationX = 0;
                ShareCardView.IsVisible = true;
                await Task.Delay(100);

                screenshot = await ShareCardView.CaptureAsync();
            }
            catch
            {
                // في حال تعذر التقاط العنصر المباشر
                screenshot = null;
            }
            finally
            {
                // إعادة إخفاء البطاقة من واجهة المستخدم
                ShareCardView.IsVisible = false;
                ShareCardView.TranslationX = 5000;
            }

            // في حال تعذر التقاط بطاقة العنصر، اللجوء لالتقاط الشاشة كحل بديل
            screenshot ??= await Microsoft.Maui.Media.Screenshot.Default.CaptureAsync();
            
            if (screenshot == null)
            {
                await DisplayAlert("خطأ", "لم نتمكن من توليد صورة البطاقة.", "حسناً");
                return;
            }

            // حفظ الصورة في ملف مؤقت
            string tempFilePath = Path.Combine(FileSystem.CacheDirectory, $"athkar_card_{Guid.NewGuid():N}.png");
            
            using (var fileStream = File.Create(tempFilePath))
            {
                var stream = await screenshot.OpenReadAsync();
                await stream.CopyToAsync(fileStream);
            }

            // مشاركة الملف
            await Share.Default.RequestAsync(new ShareFileRequest
            {
                Title = "مشاركة بطاقة دعوية",
                File = new ShareFile(tempFilePath)
            });
        }
        catch (Exception ex)
        {
            await DisplayAlert("خطأ", $"فشل توليد البطاقة: {ex.Message}", "حسناً");
        }
    }

    private CancellationTokenSource _cts;

    private async void OnListenClicked(object sender, EventArgs e)
    {
        if (_currentAthkarList == null || _currentIndex >= _currentAthkarList.Count) return;

        var textToSpeak = _currentAthkarList[_currentIndex].Text;

        if (_cts != null && !_cts.IsCancellationRequested)
        {
            _cts.Cancel();
            ListenIconLabel.Text = "🔊";
            return;
        }

        try
        {
            _cts = new CancellationTokenSource();
            ListenIconLabel.Text = "🛑"; // تغيير الأيقونة أثناء القراءة
            
            await TextToSpeech.Default.SpeakAsync(textToSpeak, new SpeechOptions
            {
                Locale = (await TextToSpeech.Default.GetLocalesAsync()).FirstOrDefault(l => l.Language == "ar"),
                Pitch = 1.0f,
                Volume = 1.0f
            }, _cts.Token);
        }
        catch (Exception ex)
        {
        }
        finally
        {
            ListenIconLabel.Text = "🔊";
            _cts = null;
        }
    }

    private void StopSpeech()
    {
        if (_cts != null)
        {
            _cts.Cancel();
            _cts = null;
            ListenIconLabel.Text = "🔊";
        }
    }

    private bool _isAutoPlayingAll = false;

    private async void OnAutoPlayAllClicked(object? sender, EventArgs e)
    {
        if (_isAutoPlayingAll)
        {
            StopAutoPlayAll();
            return;
        }

        if (_currentAthkarList == null || !_currentAthkarList.Any()) return;

        _isAutoPlayingAll = true;
        AutoPlayIconLabel.Text = "⏹️";

        try
        {
            while (_isAutoPlayingAll && _currentIndex < _currentAthkarList.Count)
            {
                var item = _currentAthkarList[_currentIndex];

                // قراءة الذكر صوتياً في بداية كل ذكر
                try
                {
                    _cts = new CancellationTokenSource();
                    var locales = await TextToSpeech.Default.GetLocalesAsync();
                    var arLocale = locales.FirstOrDefault(l => l.Language == "ar");
                    await TextToSpeech.Default.SpeakAsync(item.Text, new SpeechOptions { Locale = arLocale }, _cts.Token);
                }
                catch { }

                if (!_isAutoPlayingAll) break;

                // إكمال عداد التكرارات تلقائياً بالتزامن مع اهتزازات ونغمات هادئة
                while (_currentCount < item.Count && _isAutoPlayingAll)
                {
                    await Task.Delay(400);
                    if (!_isAutoPlayingAll) break;

                    _currentCount++;
                    CounterLabel.Text = _currentCount.ToString();
                    try { HapticFeedback.Default.Perform(HapticFeedbackType.Click); } catch { }
                }

                if (!_isAutoPlayingAll) break;

                // اكتمال تكرارات الذكر الحالي بنجاح
                await _soundService.PlaySuccessAsync();
                await Task.Delay(700);

                if (_currentIndex < _currentAthkarList.Count - 1)
                {
                    OnNextAthkar(null, null);
                    await Task.Delay(500);
                }
                else
                {
                    // الوصول لآخر ذكر وإتمام الورد
                    if (CategoryTitleLabel.Text == "أذكار الصباح" || CategoryTitleLabel.Text == "أذكار المساء")
                    {
                        _achievementsService.MarkAthkarCompleted(CategoryTitleLabel.Text);
                        await DisplayAlert("تهانينا 🎉", $"تقبل الله منك إتمام {CategoryTitleLabel.Text}.", "آمين");
                    }
                    break;
                }
            }
        }
        catch (Exception)
        {
        }
        finally
        {
            StopAutoPlayAll();
        }
    }

    private void StopAutoPlayAll()
    {
        _isAutoPlayingAll = false;
        AutoPlayIconLabel.Text = "🔄";
        StopSpeech();
    }

    private async void OnSettingsClicked(object sender, EventArgs e)
    {
        try 
        {
            StopSpeech();
            await MainThread.InvokeOnMainThreadAsync(async () => {
                await Shell.Current.GoToAsync(nameof(SettingsPage));
            });
        }
        catch (Exception ex)
        {
            // Fallback for potential shell navigation issues on Android 15
            await MainThread.InvokeOnMainThreadAsync(async () => {
                await Navigation.PushAsync(new SettingsPage(
                    App.Current.Handler.MauiContext.Services.GetService<IAthkarNotificationService>(),
                    App.Current.Handler.MauiContext.Services.GetService<IQuranDownloadService>(),
                    App.Current.Handler.MauiContext.Services.GetService<IPrayerService>()
                ));
            });
        }
    }

    protected override bool OnBackButtonPressed()
    {
        if (ThikrView.IsVisible)
        {
            OnBackToSelection(null, null);
            return true;
        }
        return base.OnBackButtonPressed();
    }
}