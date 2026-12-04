using AthkarApp.Views;

namespace AthkarApp
{
    public partial class AppShell : Shell
    {
        public AppShell()
        {
            InitializeComponent();
            
            Routing.RegisterRoute(nameof(SettingsPage), typeof(SettingsPage));
            Routing.RegisterRoute(nameof(QuranUthmaniPage), typeof(QuranUthmaniPage));
            Routing.RegisterRoute(nameof(HadithDetailPage), typeof(HadithDetailPage));
            Routing.RegisterRoute("SharedKhatmahMushaf", typeof(MushafPage));
        }

        protected override async void OnAppearing()
        {
            base.OnAppearing();
            await HandleFirstRunAsync();
        }

        private async Task HandleFirstRunAsync()
        {
            bool isActivated = Preferences.Default.Get("IsAppActivated", false);
            if (isActivated)
                return;

            string installDateStr = Preferences.Default.Get("InstallDate", string.Empty);
            if (string.IsNullOrEmpty(installDateStr))
            {
                Preferences.Default.Set("InstallDate", DateTime.UtcNow.ToString("O"));
                return; // تطبيق جديد، ما زال في فترة السماح
            }

            if (DateTime.TryParse(installDateStr, out DateTime installDate))
            {
                var gracePeriodEnd = installDate.AddMonths(3);
                if (DateTime.UtcNow > gracePeriodEnd)
                {
                    // انتهت فترة السماح، طلب كود التفعيل
                    await PromptForActivationAsync();
                }
            }
        }

        private async Task PromptForActivationAsync()
        {
            while (true)
            {
                string code = await Current.DisplayPromptAsync("تفعيل التطبيق", 
                    "انتهت فترة السماح المجانية (3 شهور). يرجى إدخال كود التفعيل للاستمرار:", 
                    "تفعيل", "خروج");
                
                // جلب كود التفعيل من قاعدة البيانات كما ذكرت (يرجى التأكد من تعريف data)
                // var data = Handler?.MauiContext?.Services.GetService<YourDatabaseService>();
                // var regest = await data.GetRegestByIdAsync(1);
                // string expectedCode = regest?.ActivationCode ?? "omar75moh77ali84bkr87";
                string expectedCode = "omar75moh77ali84bkr87"; // الكود المعتمد

                if (code == expectedCode) 
                {
                    Preferences.Default.Set("IsAppActivated", true);
                    await Current.DisplayAlert("نجاح", "تم تفعيل التطبيق بنجاح، جزاكم الله خيراً!", "موافق");
                    break;
                }
                else if (code == null)
                {
                    // المستخدم ضغط إلغاء أو خروج
                    Application.Current?.Quit();
                    break;
                }
                else
                {
                    await Current.DisplayAlert("خطأ", "كود التفعيل غير صحيح.", "حاول مرة أخرى");
                }
            }
        }

        private async void OnSettingsClicked(object sender, EventArgs e)
        {
            Current.FlyoutIsPresented = false;
            await Navigation.PushAsync(new SettingsPage(
                Handler.MauiContext.Services.GetService<AthkarApp.Services.IAthkarNotificationService>(),
                Handler.MauiContext.Services.GetService<AthkarApp.Services.IQuranDownloadService>(),
                Handler.MauiContext.Services.GetService<AthkarApp.Services.IPrayerService>()
            ));
        }

        private async void OnUserGuideClicked(object sender, EventArgs e)
        {
            Current.FlyoutIsPresented = false;
            await Navigation.PushAsync(new UserGuidePage());
        }

        private async void OnPrivacyPolicyClicked(object sender, EventArgs e)
        {
            Current.FlyoutIsPresented = false;
            await Navigation.PushAsync(new PrivacyPolicyPage());
        }
    }
}
