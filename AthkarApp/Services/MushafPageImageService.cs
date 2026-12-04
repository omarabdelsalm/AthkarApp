using System.Diagnostics;
using AthkarApp.Models;
using Force.Crc32;

namespace AthkarApp.Services;

public class QuranPageInfo
{
    public int PageNumber { get; set; }
    public int JuzNumber { get; set; }
    public string JuzName { get; set; } = string.Empty;
    public int SurahNumber { get; set; }
    public string SurahName { get; set; } = string.Empty;
}

public interface IMushafPageImageService
{
    Task<string?> GetPageImagePathAsync(int pageNumber, bool isNightMode = false, CancellationToken ct = default);
    void PreloadAdjacentPages(int currentPage, bool isNightMode = false);
    bool IsPageCached(int pageNumber, bool isNightMode = false);
    int GetCachedPagesCount();
    Task DownloadAllPagesAsync(Action<double, int> progressCallback, CancellationToken ct = default);
    QuranPageInfo GetPageInfo(int pageNumber);
}

public class MushafPageImageService : IMushafPageImageService
{
    private readonly HttpClient _httpClient;
    private readonly string _cacheDirectory;
    private static readonly SemaphoreSlim _downloadSemaphore = new(4, 4);

    public MushafPageImageService(HttpClient httpClient)
    {
        _httpClient = httpClient;
        _cacheDirectory = Path.Combine(FileSystem.AppDataDirectory, "mushaf_pages");
        if (!Directory.Exists(_cacheDirectory))
        {
            Directory.CreateDirectory(_cacheDirectory);
        }
    }

    public async Task<string?> GetPageImagePathAsync(int pageNumber, bool isNightMode = false, CancellationToken ct = default)
    {
        if (pageNumber < 1 || pageNumber > 604) return null;

        string dayFileName = $"page_{pageNumber:D3}.png";
        string dayFilePath = Path.Combine(_cacheDirectory, dayFileName);

        // 1. Ensure Day version exists
        if (!File.Exists(dayFilePath) || new FileInfo(dayFilePath).Length < 2000)
        {
            await _downloadSemaphore.WaitAsync(ct);
            try
            {
                if (!File.Exists(dayFilePath) || new FileInfo(dayFilePath).Length < 2000)
                {
                    string url = $"https://files.quran.app/hafs/madani/width_1024/page{pageNumber:D3}.png";
                    using var response = await _httpClient.GetAsync(url, ct);
                    if (!response.IsSuccessStatusCode)
                    {
                        return null;
                    }

                    byte[] bytes = await response.Content.ReadAsByteArrayAsync(ct);
                    if (bytes == null || bytes.Length < 1000)
                    {
                        return null;
                    }

                    string tempPath = dayFilePath + ".tmp";
                    await File.WriteAllBytesAsync(tempPath, bytes, ct);

                    if (File.Exists(dayFilePath)) File.Delete(dayFilePath);
                    File.Move(tempPath, dayFilePath);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error downloading page {pageNumber}: {ex.Message}");
                return null;
            }
            finally
            {
                _downloadSemaphore.Release();
            }
        }

        if (!isNightMode)
        {
            return dayFilePath;
        }

        // 2. Night mode version
        string nightFileName = $"page_{pageNumber:D3}_night.png";
        string nightFilePath = Path.Combine(_cacheDirectory, nightFileName);

        if (File.Exists(nightFilePath) && new FileInfo(nightFilePath).Length > 2000)
        {
            return nightFilePath;
        }

        try
        {
            byte[] dayBytes = await File.ReadAllBytesAsync(dayFilePath, ct);
            byte[]? nightBytes = GenerateNightModePng(dayBytes);
            if (nightBytes != null)
            {
                await File.WriteAllBytesAsync(nightFilePath, nightBytes, ct);
                return nightFilePath;
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Error generating night mode for page {pageNumber}: {ex.Message}");
        }

        // Fallback to day file if night generation fails
        return dayFilePath;
    }

    private static byte[]? GenerateNightModePng(byte[] pngBytes)
    {
        if (pngBytes == null || pngBytes.Length < 50) return null;

        // PNG signature check
        if (pngBytes[0] != 0x89 || pngBytes[1] != 0x50 || pngBytes[2] != 0x4E || pngBytes[3] != 0x47)
            return null;

        byte[] output = (byte[])pngBytes.Clone();

        // Search for PLTE chunk
        for (int i = 8; i < output.Length - 12; i++)
        {
            // "PLTE" in ASCII = 0x50, 0x4C, 0x54, 0x45
            if (output[i] == 0x50 && output[i + 1] == 0x4C && output[i + 2] == 0x54 && output[i + 3] == 0x45)
            {
                int length = (output[i - 4] << 24) | (output[i - 3] << 16) | (output[i - 2] << 8) | output[i - 1];
                if (length <= 0 || i + 4 + length + 4 > output.Length) break;

                int paletteStart = i + 4;
                for (int c = 0; c < length; c += 3)
                {
                    int colorIdx = c / 3;
                    if (colorIdx == 0)
                    {
                        // Color 0 is transparent background - leave it or set to dark transparent
                        continue;
                    }

                    // Invert font colors to bright light colors
                    output[paletteStart + c] = (byte)(255 - output[paletteStart + c]);         // R
                    output[paletteStart + c + 1] = (byte)(255 - output[paletteStart + c + 1]); // G
                    output[paletteStart + c + 2] = (byte)(255 - output[paletteStart + c + 2]); // B
                }

                // Recalculate CRC for PLTE chunk: CRC covers chunk type (4 bytes) + data (length bytes)
                uint newCrc = Crc32Algorithm.Compute(output, i, 4 + length);

                int crcOffset = paletteStart + length;
                output[crcOffset] = (byte)((newCrc >> 24) & 0xFF);
                output[crcOffset + 1] = (byte)((newCrc >> 16) & 0xFF);
                output[crcOffset + 2] = (byte)((newCrc >> 8) & 0xFF);
                output[crcOffset + 3] = (byte)(newCrc & 0xFF);

                return output;
            }
        }

        return null;
    }

    public void PreloadAdjacentPages(int currentPage, bool isNightMode = false)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                if (currentPage < 604 && !IsPageCached(currentPage + 1, isNightMode))
                {
                    await GetPageImagePathAsync(currentPage + 1, isNightMode);
                }
                if (currentPage > 1 && !IsPageCached(currentPage - 1, isNightMode))
                {
                    await GetPageImagePathAsync(currentPage - 1, isNightMode);
                }
                if (currentPage + 1 < 604 && !IsPageCached(currentPage + 2, isNightMode))
                {
                    await GetPageImagePathAsync(currentPage + 2, isNightMode);
                }
            }
            catch
            {
                // Background preloading ignore errors
            }
        });
    }

    public bool IsPageCached(int pageNumber, bool isNightMode = false)
    {
        string fileName = isNightMode ? $"page_{pageNumber:D3}_night.png" : $"page_{pageNumber:D3}.png";
        string filePath = Path.Combine(_cacheDirectory, fileName);
        return File.Exists(filePath) && new FileInfo(filePath).Length > 2000;
    }

    public int GetCachedPagesCount()
    {
        try
        {
            if (!Directory.Exists(_cacheDirectory)) return 0;
            var files = Directory.GetFiles(_cacheDirectory, "page_*.png");
            return files.Count(f => !f.Contains("_night") && new FileInfo(f).Length > 2000);
        }
        catch
        {
            return 0;
        }
    }

    public async Task DownloadAllPagesAsync(Action<double, int> progressCallback, CancellationToken ct = default)
    {
        int completed = 0;
        for (int p = 1; p <= 604; p++)
        {
            if (ct.IsCancellationRequested) break;

            if (IsPageCached(p))
            {
                completed++;
            }
            else
            {
                string? path = await GetPageImagePathAsync(p, false, ct);
                if (path != null) completed++;
            }

            progressCallback?.Invoke((double)completed / 604.0, completed);
        }
    }

    // ==================== بيانات السور والأجزاء لكل صفحة ====================

    public static readonly (int StartPage, string SurahName, int SurahNumber, string RevelationType, int NumberOfAyahs)[] AllSurahs = new[]
    {
        (1, "الفاتحة", 1, "مكية", 7),
        (2, "البقرة", 2, "مدنية", 286),
        (50, "آل عمران", 3, "مدنية", 200),
        (77, "النساء", 4, "مدنية", 176),
        (106, "المائدة", 5, "مدنية", 120),
        (128, "الأنعام", 6, "مكية", 165),
        (151, "الأعراف", 7, "مكية", 206),
        (177, "الأنفال", 8, "مدنية", 75),
        (187, "التوبة", 9, "مدنية", 129),
        (208, "يونس", 10, "مكية", 109),
        (221, "هود", 11, "مكية", 123),
        (235, "يوسف", 12, "مكية", 111),
        (249, "الرعد", 13, "مدنية", 43),
        (255, "إبراهيم", 14, "مكية", 52),
        (262, "الحجر", 15, "مكية", 99),
        (267, "النحل", 16, "مكية", 128),
        (282, "الإسراء", 17, "مكية", 111),
        (293, "الكهف", 18, "مكية", 110),
        (305, "مريم", 19, "مكية", 98),
        (312, "طه", 20, "مكية", 135),
        (322, "الأنبياء", 21, "مكية", 112),
        (332, "الحج", 22, "مدنية", 78),
        (342, "المؤمنون", 23, "مكية", 118),
        (350, "النور", 24, "مدنية", 64),
        (359, "الفرقان", 25, "مكية", 77),
        (367, "الشعراء", 26, "مكية", 227),
        (377, "النمل", 27, "مكية", 93),
        (385, "القصص", 28, "مكية", 88),
        (396, "العنكبوت", 29, "مكية", 69),
        (404, "الروم", 30, "مكية", 60),
        (411, "لقمان", 31, "مكية", 34),
        (415, "السجدة", 32, "مكية", 30),
        (418, "الأحزاب", 33, "مدنية", 73),
        (428, "سبأ", 34, "مكية", 54),
        (434, "فاطر", 35, "مكية", 45),
        (440, "يس", 36, "مكية", 83),
        (446, "الصافات", 37, "مكية", 182),
        (453, "ص", 38, "مكية", 88),
        (458, "الزمر", 39, "مكية", 75),
        (467, "غافر", 40, "مكية", 85),
        (477, "فصلت", 41, "مكية", 54),
        (483, "الشورى", 42, "مكية", 53),
        (489, "الزخرف", 43, "مكية", 89),
        (496, "الدخان", 44, "مكية", 59),
        (499, "الجاثية", 45, "مكية", 37),
        (502, "الأحقاف", 46, "مكية", 35),
        (507, "محمد", 47, "مدنية", 38),
        (511, "الفتح", 48, "مدنية", 29),
        (515, "الحجرات", 49, "مدنية", 18),
        (518, "ق", 50, "مكية", 45),
        (520, "الذاريات", 51, "مكية", 60),
        (523, "الطور", 52, "مكية", 49),
        (526, "النجم", 53, "مكية", 62),
        (528, "القمر", 54, "مكية", 55),
        (531, "الرحمن", 55, "مدنية", 78),
        (534, "الواقعة", 56, "مكية", 96),
        (537, "الحديد", 57, "مدنية", 29),
        (542, "المجادلة", 58, "مدنية", 22),
        (545, "الحشر", 59, "مدنية", 24),
        (549, "الممتحنة", 60, "مدنية", 13),
        (551, "الصف", 61, "مدنية", 14),
        (553, "الجمعة", 62, "مدنية", 11),
        (554, "المنافقون", 63, "مدنية", 11),
        (556, "التغابن", 64, "مدنية", 18),
        (558, "الطلاق", 65, "مدنية", 12),
        (560, "التحريم", 66, "مدنية", 12),
        (562, "الملك", 67, "مكية", 30),
        (564, "القلم", 68, "مكية", 52),
        (566, "الحاقة", 69, "مكية", 52),
        (568, "المعارج", 70, "مكية", 44),
        (570, "نوح", 71, "مكية", 28),
        (572, "الجن", 72, "مكية", 28),
        (574, "المزمل", 73, "مكية", 20),
        (575, "المدثر", 74, "مكية", 56),
        (577, "القيامة", 75, "مكية", 40),
        (578, "الإنسان", 76, "مدنية", 31),
        (580, "المرسلات", 77, "مكية", 50),
        (582, "النبأ", 78, "مكية", 40),
        (583, "النازعات", 79, "مكية", 46),
        (585, "عبس", 80, "مكية", 42),
        (586, "التكوير", 81, "مكية", 29),
        (587, "الانفطار", 82, "مكية", 19),
        (587, "المطففين", 83, "مكية", 36),
        (589, "الانشقاق", 84, "مكية", 25),
        (590, "البروج", 85, "مكية", 22),
        (591, "الطارق", 86, "مكية", 17),
        (591, "الأعلى", 87, "مكية", 19),
        (592, "الغاشية", 88, "مكية", 26),
        (593, "الفجر", 89, "مكية", 30),
        (594, "البلد", 90, "مكية", 20),
        (595, "الشمس", 91, "مكية", 15),
        (595, "الليل", 92, "مكية", 21),
        (596, "الضحى", 93, "مكية", 11),
        (596, "الشرح", 94, "مكية", 8),
        (597, "التين", 95, "مكية", 8),
        (597, "العلق", 96, "مكية", 19),
        (598, "القدر", 97, "مكية", 5),
        (598, "البينة", 98, "مدنية", 8),
        (599, "الزلزلة", 99, "مدنية", 8),
        (599, "العاديات", 100, "مكية", 11),
        (600, "القارعة", 101, "مكية", 11),
        (600, "التكاثر", 102, "مكية", 8),
        (601, "العصر", 103, "مكية", 3),
        (601, "الهمزة", 104, "مكية", 9),
        (601, "الفيل", 105, "مكية", 5),
        (602, "قريش", 106, "مكية", 4),
        (602, "الماعون", 107, "مكية", 7),
        (602, "الكوثر", 108, "مكية", 3),
        (603, "الكافرون", 109, "مكية", 6),
        (603, "النصر", 110, "مدنية", 3),
        (603, "المسد", 111, "مكية", 5),
        (604, "الإخلاص", 112, "مكية", 4),
        (604, "الفلق", 113, "مكية", 5),
        (604, "الناس", 114, "مكية", 6)
    };

    private static readonly int[] JuzStartPages = new[]
    {
        1,   // الجزء 1
        22,  // الجزء 2
        42,  // الجزء 3
        62,  // الجزء 4
        82,  // الجزء 5
        102, // الجزء 6
        121, // الجزء 7
        142, // الجزء 8
        162, // الجزء 9
        182, // الجزء 10
        201, // الجزء 11
        222, // الجزء 12
        242, // الجزء 13
        262, // الجزء 14
        282, // الجزء 15
        302, // الجزء 16
        322, // الجزء 17
        342, // الجزء 18
        362, // الجزء 19
        382, // الجزء 20
        402, // الجزء 21
        422, // الجزء 22
        442, // الجزء 23
        462, // الجزء 24
        482, // الجزء 25
        502, // الجزء 26
        522, // الجزء 27
        542, // الجزء 28
        562, // الجزء 29
        582  // الجزء 30
    };

    private static readonly string[] ArabicJuzNames = new[]
    {
        "الأول", "الثاني", "الثالث", "الرابع", "الخامس",
        "السادس", "السابع", "الثامن", "التاسع", "العاشر",
        "الحادي عشر", "الثاني عشر", "الثالث عشر", "الرابع عشر", "الخامس عشر",
        "السادس عشر", "السابع عشر", "الثامن عشر", "التاسع عشر", "العشرون",
        "الحادي والعشرون", "الثاني والعشرون", "الثالث والعشرون", "الرابع والعشرون", "الخامس والعشرون",
        "السادس والعشرون", "السابع والعشرون", "الثامن والعشرون", "التاسع والعشرون", "الثلاثون"
    };

    public QuranPageInfo GetPageInfo(int pageNumber)
    {
        if (pageNumber < 1) pageNumber = 1;
        if (pageNumber > 604) pageNumber = 604;

        int juzIndex = 0;
        for (int i = 0; i < JuzStartPages.Length; i++)
        {
            if (pageNumber >= JuzStartPages[i])
            {
                juzIndex = i;
            }
            else
            {
                break;
            }
        }

        int juzNum = juzIndex + 1;
        string juzName = $"الجزء {ArabicJuzNames[juzIndex]}";

        string surahName = "سورة الفاتحة";
        int surahNumber = 1;

        for (int i = 0; i < AllSurahs.Length; i++)
        {
            if (pageNumber >= AllSurahs[i].StartPage)
            {
                surahName = "سورة " + AllSurahs[i].SurahName;
                surahNumber = AllSurahs[i].SurahNumber;
            }
            else
            {
                break;
            }
        }

        return new QuranPageInfo
        {
            PageNumber = pageNumber,
            JuzNumber = juzNum,
            JuzName = juzName,
            SurahNumber = surahNumber,
            SurahName = surahName
        };
    }
}
