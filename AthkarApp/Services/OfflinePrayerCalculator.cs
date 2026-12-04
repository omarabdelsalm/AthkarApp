using System;
using System.Globalization;
using AthkarApp.Models;

namespace AthkarApp.Services;

public enum CalculationMethod
{
    Egyptian = 5,           // الهيئة المصرية العامة للمساحة (فجر 19.5، عشاء 17.5)
    UmmAlQura = 4,          // جامعة أم القرى بمكة المكرمة (فجر 18.5، عشاء بعد المغرب بـ 90 دقيقة)
    MuslimWorldLeague = 3,  // رابطة العالم الإسلامي (فجر 18، عشاء 17)
    Karachi = 1,            // جامعة العلوم الإسلامية بكراتشي (فجر 18، عشاء 18)
    ISNA = 2,               // الجمعية الإسلامية لأمريكا الشمالية (فجر 15، عشاء 15)
    Dubai = 8,              // دبي / الإمارات
    Kuwait = 9,             // الكويت
    Qatar = 10              // قطر
}

public enum JuristicMethod
{
    Standard = 1, // شافعي، مالكي، حنبلي (ظل المثل)
    Hanafi = 2    // حنفي (ظل المثلين)
}

public static class OfflinePrayerCalculator
{
    private static readonly string[] HijriMonthNamesAr = new[]
    {
        "محرّم", "صفر", "ربيع الأول", "ربيع الآخر",
        "جمادى الأولى", "جمادى الآخرة", "رجب", "شعبان",
        "رمضان", "شوّال", "ذو القعدة", "ذو الحجة"
    };

    private static readonly string[] HijriMonthNamesEn = new[]
    {
        "Muharram", "Safar", "Rabi' al-Awwal", "Rabi' al-Thani",
        "Jumada al-Ula", "Jumada al-Akhirah", "Rajab", "Sha'ban",
        "Ramadan", "Shawwal", "Dhu al-Qi'dah", "Dhu al-Hijjah"
    };

    /// <summary>
    /// حساب مواقيت الصلاة رياضياً وفلكياً بالكامل بدون الحاجة لأي اتصال بالإنترنت
    /// </summary>
    public static PrayerData Calculate(
        double latitude,
        double longitude,
        DateTime date,
        CalculationMethod method = CalculationMethod.Egyptian,
        JuristicMethod juristic = JuristicMethod.Standard,
        double? customTimeZoneOffset = null)
    {
        double timeZone = customTimeZoneOffset ?? TimeZoneInfo.Local.GetUtcOffset(date).TotalHours;

        // 1. حساب زوايا الفجر والعشاء حسب طريقة الحساب المعتمدة
        double fajrAngle = 19.5;
        double ishaAngle = 17.5;
        bool isIshaInterval = false;
        double ishaIntervalMinutes = 90;

        switch (method)
        {
            case CalculationMethod.UmmAlQura:
                fajrAngle = 18.5;
                isIshaInterval = true;
                ishaIntervalMinutes = 90;
                break;
            case CalculationMethod.MuslimWorldLeague:
                fajrAngle = 18.0;
                ishaAngle = 17.0;
                break;
            case CalculationMethod.Karachi:
                fajrAngle = 18.0;
                ishaAngle = 18.0;
                break;
            case CalculationMethod.ISNA:
                fajrAngle = 15.0;
                ishaAngle = 15.0;
                break;
            case CalculationMethod.Dubai:
                fajrAngle = 18.2;
                isIshaInterval = true;
                ishaIntervalMinutes = 90;
                break;
            case CalculationMethod.Kuwait:
                fajrAngle = 18.0;
                ishaAngle = 17.5;
                break;
            case CalculationMethod.Qatar:
                fajrAngle = 18.0;
                isIshaInterval = true;
                ishaIntervalMinutes = 90;
                break;
            case CalculationMethod.Egyptian:
            default:
                fajrAngle = 19.5;
                ishaAngle = 17.5;
                break;
        }

        // 2. الحسابات الفلكية لموقع الشمس (Jean Meeus / Astronomical Algorithms)
        double jd = GetJulianDate(date.Year, date.Month, date.Day);
        double d = jd - 2451545.0;

        // متوسط شذوذ الشمس ومتوسط خط الطول
        double g = FixAngle(357.529 + 0.98560028 * d);
        double q = FixAngle(280.459 + 0.98564736 * d);
        double l = FixAngle(q + 1.915 * Sin(g) + 0.020 * Sin(2 * g));

        // ميل دائرة البروج
        double e = 23.439 - 0.00000036 * d;

        // ميل الشمس (Declination)
        double declination = ArcSin(Sin(e) * Sin(l));

        // معادلة الوقت (Equation of Time) بالدقائق
        double ra = FixAngle(ArcTan2(Cos(e) * Sin(l), Cos(l))) / 15.0;
        double eqt = (q / 15.0 - ra) * 60.0;

        // وقت الزوال (الظهر)
        double dhuhrTime = 12.0 + timeZone - (longitude / 15.0) - (eqt / 60.0);

        // زاوية الشروق والغروب (مع الأخذ بالاعتبار انكسار الضوء ونصف قطر قرص الشمس: -0.833 درجة)
        double sunriseHourAngle = ComputeHourAngle(-0.833, latitude, declination);
        double sunriseTime = dhuhrTime - sunriseHourAngle;
        double sunsetTime = dhuhrTime + sunriseHourAngle;

        // الفجر
        double fajrHourAngle = ComputeHourAngle(-fajrAngle, latitude, declination);
        double fajrTime = dhuhrTime - fajrHourAngle;

        // العصر
        double asrShadowFactor = (juristic == JuristicMethod.Hanafi) ? 2.0 : 1.0;
        double asrAltitude = ArcCot(asrShadowFactor + Tan(Math.Abs(latitude - declination)));
        double asrHourAngle = ComputeHourAngle(asrAltitude, latitude, declination);
        double asrTime = dhuhrTime + asrHourAngle;

        // المغرب (مع دقيقة ونصف احتياط أمان)
        double maghribTime = sunsetTime + (1.5 / 60.0);

        // العشاء
        double ishaTime;
        if (isIshaInterval)
        {
            ishaTime = maghribTime + (ishaIntervalMinutes / 60.0);
        }
        else
        {
            double ishaHourAngle = ComputeHourAngle(-ishaAngle, latitude, declination);
            ishaTime = dhuhrTime + ishaHourAngle;
        }

        // 3. بناء كائن التاريخ الهجري باستخدام تقويم أم القرى الرسمي في دوت نت
        var hijriCal = new UmAlQuraCalendar();
        int hijriYear = hijriCal.GetYear(date);
        int hijriMonth = hijriCal.GetMonth(date);
        int hijriDay = hijriCal.GetDayOfMonth(date);

        string hijriMonthAr = (hijriMonth >= 1 && hijriMonth <= 12) ? HijriMonthNamesAr[hijriMonth - 1] : "";
        string hijriMonthEn = (hijriMonth >= 1 && hijriMonth <= 12) ? HijriMonthNamesEn[hijriMonth - 1] : "";

        return new PrayerData
        {
            Timings = new PrayerTimings
            {
                Fajr = FormatTime(fajrTime),
                Sunrise = FormatTime(sunriseTime),
                Dhuhr = FormatTime(dhuhrTime),
                Asr = FormatTime(asrTime),
                Maghrib = FormatTime(maghribTime),
                Isha = FormatTime(ishaTime)
            },
            Date = new PrayerDate
            {
                Readable = date.ToString("dd MMM yyyy", CultureInfo.InvariantCulture),
                Hijri = new HijriDate
                {
                    Date = $"{hijriDay:D2}-{hijriMonth:D2}-{hijriYear}",
                    Day = hijriDay.ToString(),
                    Year = hijriYear.ToString(),
                    Month = new HijriMonth
                    {
                        Number = hijriMonth,
                        Arabic = hijriMonthAr,
                        English = hijriMonthEn
                    }
                }
            },
            Meta = new PrayerMeta
            {
                Latitude = latitude,
                Longitude = longitude,
                Timezone = TimeZoneInfo.Local.DisplayName
            }
        };
    }

    private static double ComputeHourAngle(double targetAltitude, double latitude, double declination)
    {
        double cosHA = (Sin(targetAltitude) - Sin(latitude) * Sin(declination)) / (Cos(latitude) * Cos(declination));
        if (cosHA > 1.0) cosHA = 1.0;
        if (cosHA < -1.0) cosHA = -1.0;
        return ArcCos(cosHA) / 15.0;
    }

    private static string FormatTime(double hours)
    {
        if (double.IsNaN(hours) || double.IsInfinity(hours)) return "--:--";
        hours = FixHour(hours);
        int h = (int)Math.Floor(hours);
        int m = (int)Math.Round((hours - h) * 60.0);
        if (m >= 60)
        {
            h += 1;
            m -= 60;
        }
        h = h % 24;
        return $"{h:D2}:{m:D2}";
    }

    private static double GetJulianDate(int year, int month, int day)
    {
        if (month <= 2)
        {
            year -= 1;
            month += 12;
        }
        double a = Math.Floor(year / 100.0);
        double b = 2.0 - a + Math.Floor(a / 4.0);
        return Math.Floor(365.25 * (year + 4716)) + Math.Floor(30.6001 * (month + 1)) + day + b - 1524.5;
    }

    private static double FixAngle(double a) => (a % 360.0 + 360.0) % 360.0;
    private static double FixHour(double a) => (a % 24.0 + 24.0) % 24.0;

    private static double D2R(double d) => d * Math.PI / 180.0;
    private static double R2D(double r) => r * 180.0 / Math.PI;

    private static double Sin(double d) => Math.Sin(D2R(d));
    private static double Cos(double d) => Math.Cos(D2R(d));
    private static double Tan(double d) => Math.Tan(D2R(d));
    private static double ArcSin(double x) => R2D(Math.Asin(x));
    private static double ArcCos(double x) => R2D(Math.Acos(x));
    private static double ArcTan2(double y, double x) => R2D(Math.Atan2(y, x));
    private static double ArcCot(double x) => R2D(Math.PI / 2.0 - Math.Atan(x));
}
