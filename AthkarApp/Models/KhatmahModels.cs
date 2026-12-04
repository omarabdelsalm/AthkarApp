using Microsoft.Maui.Storage;

namespace AthkarApp.Models;

public class KhatmahPlanConfig
{
    public string Name { get; set; } = string.Empty;
    public int DurationDays { get; set; } = 30;
    public int StartPage { get; set; } = 1;
    public int EndPage { get; set; } = 604;
    public string ColorHex { get; set; } = "#5EB670";
    public bool ReminderEnabled { get; set; } = true;
    public TimeSpan ReminderTime { get; set; } = TimeSpan.FromHours(21);
    public int? UpdatedCurrentPage { get; set; }
}

public class KhatmahProgressSnapshot
{
    public bool IsActive { get; init; }
    public bool IsCompleted { get; init; }
    public bool IsAtFinalPage { get; init; }
    public string PlanName { get; init; } = "ختمتي";
    public int DurationDays { get; init; } = 30;
    public DateTime StartDate { get; init; } = DateTime.Now.Date;
    public int StartPage { get; init; } = 1;
    public int EndPage { get; init; } = 604;
    public string ColorHex { get; init; } = "#5EB670";
    public bool ReminderEnabled { get; init; } = true;
    public TimeSpan ReminderTime { get; init; } = TimeSpan.FromHours(21);
    public int CurrentReadPage { get; init; } = 1;
    public int TotalPages { get; init; } = 604;
    public int PagesRead { get; init; }
    public int PagesLeft { get; init; } = 604;
    public double Progress { get; init; }
    public int DaysPassed { get; init; }
    public int CurrentDayNumber { get; init; } = 1;
    public int TotalPagesPerDay { get; init; } = 20;
    public int ExpectedPageToday { get; init; } = 20;
    public int RemainingToday { get; init; }
    public bool IsTodayGoalMet { get; init; }
}

public static class KhatmahProgressHelper
{
    public const string PlanActiveKey = "Khatmah_PlanActive";
    public const string PlanNameKey = "Khatmah_PlanName";
    public const string PlanDurationKey = "Khatmah_PlanDuration";
    public const string PlanStartDateKey = "Khatmah_PlanStartDate";
    public const string PlanStartPageKey = "Khatmah_PlanStartPage";
    public const string PlanEndPageKey = "Khatmah_PlanEndPage";
    public const string PlanColorKey = "Khatmah_PlanColor";
    public const string PlanReminderEnabledKey = "Khatmah_PlanReminderEnabled";
    public const string PlanReminderTimeKey = "Khatmah_PlanReminderTime";
    public const string PlanCompletedKey = "Khatmah_PlanCompleted";
    public const string LastGoalReachedDateKey = "Khatmah_LastGoalReachedDate";
    public const string LastReadPageKey = "Mushaf_LastReadPage";

    public static KhatmahPlanConfig LoadConfig()
    {
        long reminderTicks = Preferences.Default.Get(PlanReminderTimeKey, TimeSpan.FromHours(21).Ticks);
        return new KhatmahPlanConfig
        {
            Name = Preferences.Default.Get(PlanNameKey, "ختمتي"),
            DurationDays = Math.Max(1, Preferences.Default.Get(PlanDurationKey, 30)),
            StartPage = Math.Clamp(Preferences.Default.Get(PlanStartPageKey, 1), 1, 604),
            EndPage = Math.Clamp(Preferences.Default.Get(PlanEndPageKey, 604), 1, 604),
            ColorHex = Preferences.Default.Get(PlanColorKey, "#5EB670"),
            ReminderEnabled = Preferences.Default.Get(PlanReminderEnabledKey, true),
            ReminderTime = TimeSpan.FromTicks(reminderTicks)
        };
    }

    public static void SaveConfig(KhatmahPlanConfig config, bool isNewPlan)
    {
        int startPage = Math.Clamp(config.StartPage, 1, 604);
        int endPage = Math.Clamp(config.EndPage, startPage, 604);
        int durationDays = Math.Max(1, config.DurationDays);

        Preferences.Default.Set(PlanActiveKey, true);
        Preferences.Default.Set(PlanNameKey, string.IsNullOrWhiteSpace(config.Name) ? "ختمتي" : config.Name.Trim());
        Preferences.Default.Set(PlanDurationKey, durationDays);
        if (isNewPlan)
        {
            Preferences.Default.Set(PlanStartDateKey, DateTime.Now.Date);
            Preferences.Default.Set(PlanCompletedKey, false);
            Preferences.Default.Remove(LastGoalReachedDateKey);
        }
        else
        {
            int currentPage = Math.Clamp(config.UpdatedCurrentPage ?? Preferences.Default.Get(LastReadPageKey, startPage), 1, 604);
            if (currentPage < endPage)
            {
                Preferences.Default.Set(PlanCompletedKey, false);
            }
        }

        Preferences.Default.Set(PlanStartPageKey, startPage);
        Preferences.Default.Set(PlanEndPageKey, endPage);
        Preferences.Default.Set(PlanColorKey, string.IsNullOrWhiteSpace(config.ColorHex) ? "#5EB670" : config.ColorHex);
        Preferences.Default.Set(PlanReminderEnabledKey, config.ReminderEnabled);
        Preferences.Default.Set(PlanReminderTimeKey, config.ReminderTime.Ticks);

        if (config.UpdatedCurrentPage.HasValue)
        {
            Preferences.Default.Set(LastReadPageKey, Math.Clamp(config.UpdatedCurrentPage.Value, 1, 604));
        }
    }

    public static void ClearPlan()
    {
        Preferences.Default.Remove(PlanActiveKey);
        Preferences.Default.Remove(PlanNameKey);
        Preferences.Default.Remove(PlanDurationKey);
        Preferences.Default.Remove(PlanStartDateKey);
        Preferences.Default.Remove(PlanStartPageKey);
        Preferences.Default.Remove(PlanEndPageKey);
        Preferences.Default.Remove(PlanColorKey);
        Preferences.Default.Remove(PlanReminderEnabledKey);
        Preferences.Default.Remove(PlanReminderTimeKey);
        Preferences.Default.Remove(PlanCompletedKey);
        Preferences.Default.Remove(LastGoalReachedDateKey);
    }

    public static void MarkCompleted()
    {
        Preferences.Default.Set(PlanCompletedKey, true);
    }

    public static KhatmahProgressSnapshot GetSnapshot()
    {
        bool isActive = Preferences.Default.Get(PlanActiveKey, false);
        if (!isActive)
        {
            return new KhatmahProgressSnapshot
            {
                IsActive = false,
                CurrentReadPage = Math.Clamp(Preferences.Default.Get(LastReadPageKey, 1), 1, 604)
            };
        }

        var config = LoadConfig();
        int startPage = config.StartPage;
        int endPage = Math.Max(startPage, config.EndPage);
        int durationDays = Math.Max(1, config.DurationDays);
        DateTime startDate = Preferences.Default.Get(PlanStartDateKey, DateTime.Now.Date);
        int currentReadPage = Math.Clamp(Preferences.Default.Get(LastReadPageKey, startPage), 1, 604);

        int totalPages = endPage - startPage + 1;
        bool isMarkedCompleted = Preferences.Default.Get(PlanCompletedKey, false);
        bool isCompleted = isMarkedCompleted || currentReadPage > endPage;
        bool isAtFinalPage = !isCompleted && currentReadPage >= endPage;

        int pagesRead = isCompleted
            ? totalPages
            : Math.Clamp(currentReadPage - startPage, 0, totalPages);

        int pagesLeft = Math.Max(0, totalPages - pagesRead);
        double progress = Math.Clamp((double)pagesRead / totalPages, 0.0, 1.0);

        int daysPassed = Math.Max(0, (DateTime.Now.Date - startDate.Date).Days);
        int totalPagesPerDay = (int)Math.Ceiling((double)totalPages / durationDays);
        int expectedPageToday = Math.Min(endPage, startPage - 1 + (daysPassed + 1) * totalPagesPerDay);
        int remainingToday = Math.Max(0, expectedPageToday - currentReadPage);
        bool isTodayGoalMet = isCompleted || currentReadPage >= expectedPageToday;

        return new KhatmahProgressSnapshot
        {
            IsActive = true,
            IsCompleted = isCompleted,
            IsAtFinalPage = isAtFinalPage,
            PlanName = config.Name,
            DurationDays = durationDays,
            StartDate = startDate,
            StartPage = startPage,
            EndPage = endPage,
            ColorHex = config.ColorHex,
            ReminderEnabled = config.ReminderEnabled,
            ReminderTime = config.ReminderTime,
            CurrentReadPage = currentReadPage,
            TotalPages = totalPages,
            PagesRead = pagesRead,
            PagesLeft = pagesLeft,
            Progress = progress,
            DaysPassed = daysPassed,
            CurrentDayNumber = daysPassed + 1,
            TotalPagesPerDay = totalPagesPerDay,
            ExpectedPageToday = expectedPageToday,
            RemainingToday = remainingToday,
            IsTodayGoalMet = isTodayGoalMet
        };
    }
}
