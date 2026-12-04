namespace AthkarApp
{
    public partial class App : Application
    {
        private readonly Services.IAthkarNotificationService _notificationService;
        private readonly Services.IPrayerService _prayerService;

        public App(Services.IAthkarNotificationService notificationService, Services.IPrayerService prayerService)
        {
            InitializeComponent();
            _notificationService = notificationService;
            _prayerService = prayerService;

            bool isDarkMode = Preferences.Default.Get("IsDarkMode", false);
            Application.Current.UserAppTheme = isDarkMode ? AppTheme.Dark : AppTheme.Light;
        }

        protected override void OnStart()
        {
            base.OnStart();

            // تنفيذ طلبات الصلاحيات على الـ UI Thread
            MainThread.BeginInvokeOnMainThread(async () =>
            {
                await _notificationService.RequestPermissionsAsync();

                // نقل العمليات الثقيلة (جدولة + جلب مواقع + حفظ) إلى مسار خلفي
                // لتجنب تعليق الواجهة وخروج التطبيق (Skipped 264 frames/Crash)
                _ = Task.Run(async () =>
                {
                    try 
                    {
                        await _notificationService.EnsureNotificationsScheduledAsync();
                        
                        // جلب مواقيت الصلاة وجدولتها
                        var timings = await _prayerService.GetPrayerTimingsAsync();
                        if (timings != null)
                        {
                            await _prayerService.ScheduleAdhanNotificationsAsync(timings);
                        }
                    }
                    catch (Exception)
                    {
                    }
                });
            });
        }
       
        protected override Window CreateWindow(IActivationState? activationState)
        {
            var isFirstLaunch = Preferences.Default.Get("IsFirstLaunch", true);
            Window window;
            if (isFirstLaunch)
            {
                window = new Window(new NavigationPage(new Views.OnboardingPage()));
            }
            else
            {
                window = new Window(new AppShell());
            }

#if WINDOWS
            window.HandlerChanged += (s, e) =>
            {
                if (window.Handler?.PlatformView is Microsoft.UI.Xaml.Window winUIWindow)
                {
                    // الحل الجذري لمنع تداخل أزرار الإغلاق مع أزرار AppShell
                    winUIWindow.ExtendsContentIntoTitleBar = false;
                }
            };
#endif

            return window;
        }
    }
}