using Microsoft.Maui.Controls;
using Microsoft.Maui.Storage;
using AthkarApp.Services;
using AthkarApp.Models;
using CommunityToolkit.Maui.Views;

namespace AthkarApp.Views;

public class KhatmahProgressDrawable : IDrawable
{
    public double Progress { get; set; }
    public Color TrackColor { get; set; } = Color.FromArgb("#E8E3D5");
    public Color ProgressColor { get; set; } = Color.FromArgb("#D4AF37");

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        float strokeWidth = 15f;
        float size = Math.Min(dirtyRect.Width, dirtyRect.Height) - strokeWidth - 10f;
        if (size <= 0) return;

        float x = (dirtyRect.Width - size) / 2f;
        float y = (dirtyRect.Height - size) / 2f;

        canvas.StrokeSize = strokeWidth;
        canvas.StrokeLineCap = LineCap.Round;

        // Background track
        canvas.StrokeColor = TrackColor;
        canvas.DrawEllipse(x, y, size, size);

        double clamped = Math.Clamp(Progress, 0.0, 1.0);
        if (clamped <= 0.001) return;

        canvas.StrokeColor = ProgressColor;
        if (clamped >= 0.999)
        {
            canvas.DrawEllipse(x, y, size, size);
        }
        else
        {
            float startAngle = 90f;
            float endAngle = startAngle - (float)(360.0 * clamped);
            canvas.DrawArc(x, y, size, size, startAngle, endAngle, clockwise: true, closed: false);
        }
    }
}

public partial class KhatmahPage : ContentPage
{
    private readonly IQuranApiService _quranApiService;
    private readonly IMushafPageImageService _pageImageService;
    private readonly IAthkarNotificationService _notificationService;
    private readonly KhatmahProgressDrawable _progressDrawable = new();
    private int _refreshVersion = 0;

    public KhatmahPage(
        IQuranApiService quranApiService,
        IMushafPageImageService pageImageService,
        IAthkarNotificationService notificationService)
    {
        InitializeComponent();
        _quranApiService = quranApiService;
        _pageImageService = pageImageService;
        _notificationService = notificationService;

        ProgressRingView.Drawable = _progressDrawable;
    }

    protected override bool OnBackButtonPressed()
    {
        if (Navigation.NavigationStack.Count > 1)
        {
            return base.OnBackButtonPressed();
        }

        Shell.Current.GoToAsync("//AthkarPage");
        return true;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        RefreshUI();
    }

    private async void RefreshUI()
    {
        int refreshId = ++_refreshVersion;
        var snapshot = KhatmahProgressHelper.GetSnapshot();

        if (!snapshot.IsActive)
        {
            NewPlanUI.IsVisible = true;
            ActivePlanUI.IsVisible = false;
            PlanBookmarkBadge.IsVisible = false;
            HeaderCardBorder.Stroke = Color.FromArgb("#D4AF37");
            StatusLabel.Text = "لا توجد خطة حالية";
            StatusLabel.TextColor = Colors.White;
            return;
        }

        NewPlanUI.IsVisible = false;
        ActivePlanUI.IsVisible = true;

        Color accentColor = ParseColorSafe(snapshot.ColorHex, Color.FromArgb("#D4AF37"));
        PlanBookmarkBadge.IsVisible = true;
        PlanBookmarkBadge.TextColor = accentColor;
        HeaderCardBorder.Stroke = accentColor;
        GoalCardBorder.Stroke = accentColor;

        _progressDrawable.Progress = snapshot.Progress;
        _progressDrawable.ProgressColor = snapshot.IsCompleted ? Color.FromArgb("#5EB670") : accentColor;
        ProgressRingView.Invalidate();

        ProgressPercentLabel.Text = $"{(snapshot.Progress * 100):0.1}%";
        PagesReadLabel.Text = snapshot.PagesRead.ToString();
        PagesLeftLabel.Text = snapshot.PagesLeft.ToString();
        PagesTotalLabel.Text = $"من {snapshot.TotalPages} صفحة";

        DaysPassedLabel.Text = $"اليوم {snapshot.CurrentDayNumber}";
        TotalDaysLabel.Text = $"من {snapshot.DurationDays}";

        CurrentPageLabel.Text = snapshot.CurrentReadPage.ToString();
        GoalPageLabel.Text = snapshot.ExpectedPageToday.ToString();

        // Populate Surah names synchronously from local index (works offline immediately)
        var currentLocalInfo = _pageImageService.GetPageInfo(snapshot.CurrentReadPage);
        var goalLocalInfo = _pageImageService.GetPageInfo(snapshot.ExpectedPageToday);
        CurrentSuraLabel.Text = currentLocalInfo.SurahName;
        GoalSuraLabel.Text = goalLocalInfo.SurahName;

        // Update action states
        CompleteKhatmahButton.IsVisible = snapshot.IsAtFinalPage;
        CompletionActionsLayout.IsVisible = snapshot.IsCompleted;
        ContinueReadingButton.IsVisible = !snapshot.IsCompleted;

        if (snapshot.IsCompleted)
        {
            StatusLabel.Text = $"{snapshot.PlanName} - مبارك إتمام الختمة! 🎉";
            StatusLabel.TextColor = Color.FromArgb("#D4AF37");
            TodayPortionSummaryLabel.Text = "تقبل الله منك ختم كتابه الكريم، وجعله نوراً وبركة في حياتك.";
        }
        else if (snapshot.IsAtFinalPage)
        {
            StatusLabel.Text = $"{snapshot.PlanName} - الصفحة الأخيرة من الختمة";
            StatusLabel.TextColor = Color.FromArgb("#D4AF37");
            TodayPortionSummaryLabel.Text = "وصلت إلى الصفحة الأخيرة من خطتك! عند الانتهاء من قراءتها اضغط تأكيد إتمام الختمة.";
            ContinueReadingButton.Text = "فتح الصفحة الأخيرة في المصحف";
        }
        else if (snapshot.IsTodayGoalMet)
        {
            StatusLabel.Text = $"{snapshot.PlanName} - أنت تسير حسب الخطة بشكل ممتاز.";
            StatusLabel.TextColor = Color.FromArgb("#D4AF37");
            TodayPortionSummaryLabel.Text = "رائع! لقد أتممت وردك اليومي بنجاح ✅";
            ContinueReadingButton.Text = "مواصلة القراءة (ورد إضافي)";
        }
        else
        {
            StatusLabel.Text = $"{snapshot.PlanName} - اليوم {snapshot.CurrentDayNumber} من {snapshot.DurationDays}";
            StatusLabel.TextColor = Colors.White;
            TodayPortionSummaryLabel.Text = $"متبقي لك {snapshot.RemainingToday} صفحة لتصل إلى هدف اليوم ({goalLocalInfo.SurahName}، صفحة {snapshot.ExpectedPageToday})";
            ContinueReadingButton.Text = $"اقرأ ورد اليوم (متبقي {snapshot.RemainingToday} صفحة)";

            // Optionally enrich summary with exact Ayah number if online
            var goalAyah = await LoadPageFirstAyahAsync(snapshot.ExpectedPageToday);
            if (refreshId == _refreshVersion && goalAyah != null)
            {
                string surahName = goalAyah.Surah?.Name ?? goalLocalInfo.SurahName;
                GoalSuraLabel.Text = surahName;
                TodayPortionSummaryLabel.Text = $"متبقي لك {snapshot.RemainingToday} صفحة لتصل إلى هدف اليوم ({surahName}، آية {goalAyah.NumberInSurah})";
            }
        }
    }

    private static Color ParseColorSafe(string? hex, Color fallback)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(hex))
                return Color.FromArgb(hex);
        }
        catch
        {
            // Ignore malformed color
        }
        return fallback;
    }

    private async Task<Ayah?> LoadPageFirstAyahAsync(int pageNumber)
    {
        try
        {
            var pageData = await _quranApiService.GetPageAsync(pageNumber);
            if (pageData?.Ayahs != null && pageData.Ayahs.Any())
            {
                return pageData.Ayahs.First();
            }
        }
        catch
        {
            // Offline or API error; local Surah name is already displayed
        }
        return null;
    }

    private async void OnContinueReadingClicked(object sender, EventArgs e)
    {
        int currentReadPage = Math.Clamp(Preferences.Default.Get(KhatmahProgressHelper.LastReadPageKey, 1), 1, 604);

        try
        {
            await Shell.Current.GoToAsync($"//MushafPage?Page={currentReadPage}");
        }
        catch
        {
            var mushafItem = Shell.Current.Items.FirstOrDefault(item => item.Title == "المصحف");
            if (mushafItem != null)
            {
                Shell.Current.CurrentItem = mushafItem;
            }
        }
    }

    private async void OnCompleteKhatmahClicked(object sender, EventArgs e)
    {
        KhatmahProgressHelper.MarkCompleted();
        await _notificationService.EnsureNotificationsScheduledAsync(true);
        RefreshUI();
        await DisplayAlert("مبارك 🌟", "تقبل الله طاعتك وأتمّ عليك نور القرآن الكريم.", "الحمد لله");
    }

    private async void OnShowKhatmahDuaClicked(object sender, EventArgs e)
    {
        const string duaText =
            "اللهم ارحمني بالقرآن واجعله لي إماماً ونوراً وهدى ورحمة.\n\n" +
            "اللهم ذكّرني منه ما نسيت، وعلّمني منه ما جهلت، وارزقني تلاوته آناء الليل وأطراف النهار، واجعله لي حجةً يا رب العالمين.\n\n" +
            "اللهم بارك لنا في القرآن العظيم، وانفعنا بما فيه من الآيات والذكر الحكيم.";

        await DisplayAlert("دعاء ختم القرآن الكريم 🤲", duaText, "آمين");
    }

    private async void OnStartNewAfterCompleteClicked(object sender, EventArgs e)
    {
        var popup = new CreateKhatmahPopup(null, 1);
        var result = await this.ShowPopupAsync(popup);

        if (result is KhatmahPlanConfig config)
        {
            await SavePlanAsync(config, isNewPlan: true);
        }
    }

    private async void OnEditPlanClicked(object sender, EventArgs e)
    {
        var existing = KhatmahProgressHelper.LoadConfig();
        int currentPage = Math.Clamp(Preferences.Default.Get(KhatmahProgressHelper.LastReadPageKey, existing.StartPage), 1, 604);

        var popup = new CreateKhatmahPopup(existing, currentPage);
        var result = await this.ShowPopupAsync(popup);

        if (result is KhatmahPlanConfig updated)
        {
            await SavePlanAsync(updated, isNewPlan: false);
        }
    }

    private async void OnCancelPlanClicked(object sender, EventArgs e)
    {
        bool confirm = await DisplayAlert("إلغاء الخطة", "هل أنت متأكد من رغبتك بإلغاء خطة الختمة الحالية؟", "نعم", "لا");
        if (confirm)
        {
            KhatmahProgressHelper.ClearPlan();
            await _notificationService.EnsureNotificationsScheduledAsync(true);
            RefreshUI();
        }
    }

    private async void OnOpenCreatePopupClicked(object sender, EventArgs e)
    {
        var popup = new CreateKhatmahPopup();
        var result = await this.ShowPopupAsync(popup);

        if (result is KhatmahPlanConfig config)
        {
            await SavePlanAsync(config, isNewPlan: true);
        }
    }

    private async Task SavePlanAsync(KhatmahPlanConfig config, bool isNewPlan)
    {
        KhatmahProgressHelper.SaveConfig(config, isNewPlan);
        await _notificationService.EnsureNotificationsScheduledAsync(true);
        RefreshUI();
    }
}
