using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using AthkarApp.Models;
using AthkarApp.Services;

namespace AthkarApp.Views
{
    [QueryProperty(nameof(SurahNumber), "SurahNumber")]
    [QueryProperty(nameof(TargetPage), "PageNumber")]
    public partial class QuranUthmaniPage : ContentPage
    {
        private readonly IQuranApiService _quranApiService;
        private int _surahNumber = 1;
        private int _targetPage = 1;
        private bool _isAutoScrolling = false;
        private double _scrollSpeed = 1.0;
        private int _startPage = 1;

        public int SurahNumber
        {
            get => _surahNumber;
            set
            {
                _surahNumber = Math.Clamp(value, 1, 114);
                _ = LoadSurahContentAsync();
            }
        }

        public int TargetPage
        {
            get => _targetPage;
            set
            {
                if (value >= 1 && value <= 604)
                {
                    _targetPage = value;
                }
            }
        }

        public QuranUthmaniPage(IQuranApiService quranApiService)
        {
            InitializeComponent();
            _quranApiService = quranApiService;
        }

        protected override void OnAppearing()
        {
            base.OnAppearing();
            if (_surahNumber >= 1 && _surahNumber <= 114)
            {
                _ = LoadSurahContentAsync();
            }
        }

        protected override void OnDisappearing()
        {
            base.OnDisappearing();
            StopAutoScroll();
        }

        private async Task LoadSurahContentAsync()
        {
            try
            {
                PageLoadingIndicator.IsRunning = true;
                PageLoadingIndicator.IsVisible = true;

                // 1. تحديد بيانات السورة
                var surahInfo = MushafPageImageService.AllSurahs.FirstOrDefault(s => s.SurahNumber == _surahNumber);
                string surahName = surahInfo.SurahName ?? $"السورة {_surahNumber}";
                string revelation = surahInfo.RevelationType ?? "";
                _startPage = surahInfo.StartPage > 0 ? surahInfo.StartPage : 1;

                if (_targetPage > 1 && _targetPage >= _startPage)
                {
                    _startPage = _targetPage;
                }

                SurahTitleLabel.Text = $"سورة {surahName}";
                SurahSubLabel.Text = $"{revelation} | عدد الآيات: {surahInfo.NumberOfAyahs} | ص {_startPage}";
                SwitchButtonLabel.Text = $"المصحف الورقي (ص {_startPage})";

                // 2. جلب آيات السورة
                var ayahs = await _quranApiService.GetAyahsAsync(_surahNumber);

                // 3. بناء صفحة HTML التفاعلية الفاخرة
                string htmlContent = GenerateQuranHtml(ayahs, surahName, revelation, _surahNumber, _startPage);

                var htmlSource = new HtmlWebViewSource
                {
                    Html = htmlContent
                };

#if ANDROID
                htmlSource.BaseUrl = "file:///android_asset/";
#endif

                QuranWebView.Source = htmlSource;

                PageLoadingIndicator.IsRunning = false;
                PageLoadingIndicator.IsVisible = false;

                // إعادة تعيين أزرار التمرير
                StopAutoScroll();
            }
            catch (Exception ex)
            {
                PageLoadingIndicator.IsRunning = false;
                PageLoadingIndicator.IsVisible = false;
                await DisplayAlert("خطأ", "تعذر تحميل السورة: " + ex.Message, "حسناً");
            }
        }

        private string GenerateQuranHtml(List<Ayah> ayahsList, string surahName, string revelation, int surahNum, int startPage)
        {
            string fontFaceCss = @"@font-face {
                font-family: 'KFGQPC Uthman Taha Naskh';
                src: url('UthmanicHafs.ttf') format('truetype');
            }";

            string surahNumberArabic = surahNum.ToString()
                .Replace("0", "٠").Replace("1", "١").Replace("2", "٢")
                .Replace("3", "٣").Replace("4", "٤").Replace("5", "٥")
                .Replace("6", "٦").Replace("7", "٧").Replace("8", "٨").Replace("9", "٩");

            StringBuilder ayahsHtml = new StringBuilder();

            if (ayahsList != null && ayahsList.Count > 0)
            {
                foreach (var ayah in ayahsList)
                {
                    string ayahText = ayah.Text ?? string.Empty;

                    // معالجة البسملة في الآية الأولى لغير الفاتحة والتوبة
                    if (ayah.NumberInSurah == 1 && surahNum != 1 && surahNum != 9)
                    {
                        string bismillahPattern1 = "ٱلرَّحِيمِ";
                        string bismillahPattern2 = "الرَّحِيمِ";

                        int idx1 = ayahText.IndexOf(bismillahPattern1);
                        int idx2 = ayahText.IndexOf(bismillahPattern2);
                        int matchIdx = -1;
                        int patternLen = 0;

                        if (idx1 > 0 && idx1 < 50) { matchIdx = idx1; patternLen = bismillahPattern1.Length; }
                        else if (idx2 > 0 && idx2 < 50) { matchIdx = idx2; patternLen = bismillahPattern2.Length; }

                        if (matchIdx != -1)
                        {
                            string extractedBismillah = ayahText.Substring(0, matchIdx + patternLen).Trim();
                            ayahText = ayahText.Substring(matchIdx + patternLen).Trim();
                            ayahsHtml.Append($"<div class='bismillah'>{extractedBismillah}</div>");
                        }
                        else
                        {
                            ayahsHtml.Append("<div class='bismillah'>بِسْمِ اللَّهِ الرَّحْمَٰنِ الرَّحِيمِ</div>");
                        }
                    }

                    string ayahNumArabic = ayah.NumberInSurah.ToString()
                        .Replace("0", "٠").Replace("1", "١").Replace("2", "٢")
                        .Replace("3", "٣").Replace("4", "٤").Replace("5", "٥")
                        .Replace("6", "٦").Replace("7", "٧").Replace("8", "٨").Replace("9", "٩");

                    ayahsHtml.Append($"{ayahText} <span class='ayah-number'>﴿{ayahNumArabic}﴾</span> ");
                }
            }
            else
            {
                ayahsHtml.Append("<div style='text-align:center; padding: 40px;'>جاري تحميل الآيات...</div>");
            }

            // روابط السورة السابقة والتالية
            string nextSurahLink = surahNum < 114 ? "<a href='mushaf://nextSurah' class='nav-btn'>السورة التالية ◀</a>" : "";
            string prevSurahLink = surahNum > 1 ? "<a href='mushaf://prevSurah' class='nav-btn'>▶ السورة السابقة</a>" : "";

            return $@"<!DOCTYPE html>
<html lang='ar' dir='rtl'>
<head>
    <meta charset='UTF-8'>
    <meta name='viewport' content='width=device-width, initial-scale=1.0, maximum-scale=1.0, user-scalable=no'>
    <style>
        {fontFaceCss}
        :root {{
            --primary-color: #1A1A1A;
            --bg-color: #FFFDF8;
            --border-color: #C5A059;
            --inner-border: #D4B06A;
            --accent-green: #1E6B37;
        }}
        * {{
            box-sizing: border-box;
            -webkit-tap-highlight-color: transparent;
        }}
        html, body {{
            background-color: var(--bg-color);
            margin: 0;
            padding: 0;
            width: 100%;
            overflow-x: hidden;
            font-family: 'KFGQPC Uthman Taha Naskh', 'Amiri', serif;
        }}
        body {{
            padding: 16px 12px 140px 12px;
            display: flex;
            justify-content: center;
        }}
        .mushaf-container {{
            max-width: 820px;
            width: 100%;
            border: 2px solid var(--border-color);
            border-radius: 14px;
            padding: 16px 14px;
            background-color: var(--bg-color);
            box-shadow: 0 4px 15px rgba(197, 160, 89, 0.15);
            position: relative;
        }}
        /* الإطار المزخرف لاسم السورة */
        .surah-header-container {{
            position: relative;
            display: flex;
            justify-content: space-between;
            align-items: center;
            border: 2px solid var(--inner-border);
            border-radius: 10px;
            margin-bottom: 22px;
            margin-top: 4px;
            background: linear-gradient(135deg, #FFF9ED 0%, #FDF4E2 100%);
            height: 48px;
            padding: 0 12px;
        }}
        .surah-header-badge {{
            font-size: 13px;
            color: var(--accent-green);
            font-weight: bold;
        }}
        .surah-header-center {{
            flex-grow: 1;
            text-align: center;
            font-size: 24px;
            font-weight: bold;
            color: var(--accent-green);
        }}
        .bismillah {{
            text-align: center;
            font-size: 26px;
            margin: 18px 0 24px 0;
            color: var(--accent-green);
            font-weight: bold;
        }}
        .ayahs-content {{
            font-size: 32px;
            line-height: 2.3;
            text-align: justify;
            text-justify: kashida;
            color: var(--primary-color);
            transition: font-size 0.15s ease, line-height 0.15s ease;
            word-spacing: 2px;
        }}
        .ayah-number {{
            color: var(--border-color);
            font-size: 0.85em;
            font-weight: bold;
            padding: 0 2px;
            display: inline-block;
        }}
        /* أزرار الانتقال بين السور أسفل الصفحة */
        .surah-navigation {{
            display: flex;
            justify-content: space-between;
            align-items: center;
            margin-top: 36px;
            padding-top: 20px;
            border-top: 1px dashed var(--inner-border);
        }}
        .nav-btn {{
            text-decoration: none;
            background-color: #1E6B37;
            color: #ffffff !important;
            padding: 10px 18px;
            border-radius: 20px;
            font-size: 14px;
            font-weight: bold;
            display: inline-block;
        }}
    </style>
</head>
<body>
    <div class='mushaf-container'>
        <div class='surah-header-container'>
            <div class='surah-header-badge'>رقمها: {surahNumberArabic}</div>
            <div class='surah-header-center'>سُورَةُ {surahName}</div>
            <div class='surah-header-badge'>{revelation}</div>
        </div>

        <div class='ayahs-content' id='ayahsText'>
            {ayahsHtml.ToString()}
        </div>

        <div class='surah-navigation'>
            {prevSurahLink}
            <span style='font-size: 13px; color: #888;'>الصفحة {startPage}</span>
            {nextSurahLink}
        </div>
    </div>

    <script>
        // ==================== حركة التمرير التلقائي السلسة للغاية (60fps/120fps) ====================
        let isAutoScrolling = false;
        let speedMultiplier = 1.0;
        let baseSpeed = 28; // بكسل في الثانية للسرعة 1x
        let lastTimestamp = 0;
        let preciseScrollY = window.pageYOffset || document.documentElement.scrollTop;
        let userInteracting = false;
        let resumeTimer = null;

        function startAutoScroll(speed) {{
            speedMultiplier = speed || speedMultiplier;
            if (isAutoScrolling) return;
            isAutoScrolling = true;
            lastTimestamp = performance.now();
            preciseScrollY = window.pageYOffset || document.documentElement.scrollTop;
            requestAnimationFrame(scrollAnimationLoop);
        }}

        function stopAutoScroll() {{
            isAutoScrolling = false;
        }}

        function setSpeed(speed) {{
            speedMultiplier = speed;
        }}

        function scrollAnimationLoop(now) {{
            if (!isAutoScrolling) return;

            if (lastTimestamp === 0) lastTimestamp = now;
            let delta = (now - lastTimestamp) / 1000;
            lastTimestamp = now;

            // حماية عند التبديل بين النوافذ
            if (delta > 0.1) delta = 0.016;

            if (!userInteracting) {{
                let pixelsToMove = baseSpeed * speedMultiplier * delta;
                preciseScrollY += pixelsToMove;
                window.scrollTo(0, preciseScrollY);

                let maxScroll = document.documentElement.scrollHeight - window.innerHeight;
                if (preciseScrollY >= maxScroll - 4) {{
                    stopAutoScroll();
                    window.location.href = 'mushaf://scrolledToEnd';
                    return;
                }}
            }} else {{
                // تزامن تلقائي دقيق عندما يقوم المستخدم باللمس أو التحريك اليدوي
                preciseScrollY = window.pageYOffset || document.documentElement.scrollTop;
            }}

            requestAnimationFrame(scrollAnimationLoop);
        }}

        // تفادي النط تماماً عند لمس المستخدم للشاشة
        window.addEventListener('touchstart', function() {{
            userInteracting = true;
            preciseScrollY = window.pageYOffset || document.documentElement.scrollTop;
        }}, {{ passive: true }});

        window.addEventListener('touchmove', function() {{
            preciseScrollY = window.pageYOffset || document.documentElement.scrollTop;
        }}, {{ passive: true }});

        window.addEventListener('touchend', function() {{
            preciseScrollY = window.pageYOffset || document.documentElement.scrollTop;
            clearTimeout(resumeTimer);
            resumeTimer = setTimeout(function() {{
                userInteracting = false;
                lastTimestamp = performance.now();
            }}, 250);
        }}, {{ passive: true }});

        window.addEventListener('scroll', function() {{
            if (userInteracting) {{
                preciseScrollY = window.pageYOffset || document.documentElement.scrollTop;
            }}
        }}, {{ passive: true }});

        // ==================== تكبير وتصغير حجم الخط ====================
        let currentFontSize = 32;
        function changeFontSize(delta) {{
            currentFontSize = Math.max(22, Math.min(54, currentFontSize + delta));
            const elem = document.getElementById('ayahsText');
            if (elem) {{
                elem.style.fontSize = currentFontSize + 'px';
                elem.style.lineHeight = (currentFontSize >= 38 ? '2.5' : '2.3');
            }}
        }}

        function scrollToTop() {{
            preciseScrollY = 0;
            window.scrollTo({{ top: 0, behavior: 'smooth' }});
        }}
    </script>
</body>
</html>";
        }

        // ===================== التحكم بالتمرير التلقائي =====================

        private void OnAutoScrollClicked(object sender, EventArgs e)
        {
            if (_isAutoScrolling)
            {
                StopAutoScroll();
            }
            else
            {
                StartAutoScroll();
            }
        }

        private void StartAutoScroll()
        {
            _isAutoScrolling = true;
            AutoScrollBtn.Text = "⏸️ إيقاف";
            AutoScrollBtn.BackgroundColor = Color.FromArgb("#C5A059");
            _ = QuranWebView.EvaluateJavaScriptAsync($"startAutoScroll({_scrollSpeed.ToString(System.Globalization.CultureInfo.InvariantCulture)});");
        }

        private void StopAutoScroll()
        {
            _isAutoScrolling = false;
            AutoScrollBtn.Text = "▶️ تلقائي";
            AutoScrollBtn.BackgroundColor = Color.FromArgb("#1E6B37");
            _ = QuranWebView.EvaluateJavaScriptAsync("stopAutoScroll();");
        }

        private void OnSpeedClicked(object sender, EventArgs e)
        {
            if (sender is Button btn && double.TryParse(btn.CommandParameter?.ToString(), System.Globalization.CultureInfo.InvariantCulture, out double speed))
            {
                _scrollSpeed = speed;

                // تحديث ألوان أزرار السرعة
                SpeedBtn05.BackgroundColor = (speed == 0.5) ? Color.FromArgb("#C5A059") : Color.FromArgb("#E0D2BD");
                SpeedBtn05.TextColor = (speed == 0.5) ? Colors.White : Color.FromArgb("#333");

                SpeedBtn1.BackgroundColor = (speed == 1.0) ? Color.FromArgb("#C5A059") : Color.FromArgb("#E0D2BD");
                SpeedBtn1.TextColor = (speed == 1.0) ? Colors.White : Color.FromArgb("#333");

                SpeedBtn15.BackgroundColor = (speed == 1.5) ? Color.FromArgb("#C5A059") : Color.FromArgb("#E0D2BD");
                SpeedBtn15.TextColor = (speed == 1.5) ? Colors.White : Color.FromArgb("#333");

                SpeedBtn2.BackgroundColor = (speed == 2.0) ? Color.FromArgb("#C5A059") : Color.FromArgb("#E0D2BD");
                SpeedBtn2.TextColor = (speed == 2.0) ? Colors.White : Color.FromArgb("#333");

                _ = QuranWebView.EvaluateJavaScriptAsync($"setSpeed({_scrollSpeed.ToString(System.Globalization.CultureInfo.InvariantCulture)});");
            }
        }

        private void OnDecreaseFontClicked(object sender, EventArgs e)
        {
            _ = QuranWebView.EvaluateJavaScriptAsync("changeFontSize(-2);");
        }

        private void OnIncreaseFontClicked(object sender, EventArgs e)
        {
            _ = QuranWebView.EvaluateJavaScriptAsync("changeFontSize(2);");
        }

        private void OnScrollToTopClicked(object sender, EventArgs e)
        {
            _ = QuranWebView.EvaluateJavaScriptAsync("scrollToTop();");
        }

        // ===================== التبديل والرجوع =====================

        private async void OnSwitchToMushafImageClicked(object? sender, EventArgs e)
        {
            StopAutoScroll();
            await Shell.Current.GoToAsync($"//MushafPage?Page={_startPage}");
        }

        private async void OnBackClicked(object? sender, EventArgs e)
        {
            StopAutoScroll();
            if (Navigation.NavigationStack.Count > 1)
            {
                await Navigation.PopAsync();
            }
            else
            {
                await Shell.Current.GoToAsync("..");
            }
        }

        private void OnWebViewNavigating(object? sender, WebNavigatingEventArgs e)
        {
            if (e.Url.StartsWith("mushaf://"))
            {
                e.Cancel = true;
                string action = e.Url.Replace("mushaf://", "");

                if (action == "nextSurah" && _surahNumber < 114)
                {
                    _surahNumber++;
                    _ = LoadSurahContentAsync();
                }
                else if (action == "prevSurah" && _surahNumber > 1)
                {
                    _surahNumber--;
                    _ = LoadSurahContentAsync();
                }
                else if (action == "scrolledToEnd")
                {
                    StopAutoScroll();
                }
            }
        }
    }
}
