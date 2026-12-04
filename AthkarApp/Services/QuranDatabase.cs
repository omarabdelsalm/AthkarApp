using SQLite;
using AthkarApp.Models;

namespace AthkarApp.Services;

public class QuranDatabase
{
    private SQLiteAsyncConnection _database;
    private readonly SemaphoreSlim _initSemaphore = new SemaphoreSlim(1, 1);
    private readonly SemaphoreSlim _writeSemaphore = new SemaphoreSlim(1, 1);

    private async Task Init()
    {
        if (_database is not null)
            return;

        await _initSemaphore.WaitAsync();
        try
        {
            if (_database is not null)
                return;

        var dbPath = Path.Combine(FileSystem.AppDataDirectory, "quran_v1.db3");
        _database = new SQLiteAsyncConnection(dbPath);

        await _database.CreateTableAsync<Surah>();
        await _database.CreateTableAsync<Ayah>();
        }
        finally
        {
            _initSemaphore.Release();
        }
    }

    public async Task<List<Surah>> GetSurahsAsync()
    {
        await Init();
        return await _database.Table<Surah>().OrderBy(s => s.Number).ToListAsync();
    }

    public async Task<List<Ayah>> GetPageAsync(int pageNumber)
    {
        await Init();
        var ayahs = await _database.Table<Ayah>()
                                   .Where(a => a.Page == pageNumber)
                                   .OrderBy(a => a.Number)
                                   .ToListAsync();
        
        // ربط السور يدوياً إذا لزم الأمر، أو نعتمد على SurahNumber المخزن
        if (ayahs.Any())
        {
            var surahs = await GetSurahsAsync();
            foreach (var ayah in ayahs)
            {
                ayah.Surah = surahs.FirstOrDefault(s => s.Number == ayah.SurahNumber);
            }
        }
        
        return ayahs;
    }

    public async Task<List<Ayah>> GetAyahsBySurahAsync(int surahNumber)
    {
        await Init();
        return await _database.Table<Ayah>()
                                   .Where(a => a.SurahNumber == surahNumber)
                                   .OrderBy(a => a.NumberInSurah)
                                   .ToListAsync();
    }

    public async Task<Ayah> GetAyahAsync(int ayahNumber)
    {
        await Init();
        return await _database.Table<Ayah>().Where(a => a.Number == ayahNumber).FirstOrDefaultAsync();
    }

    public async Task<List<Ayah>> SearchAyahsAsync(string query, int maxResults = 30)
    {
        await Init();
        if (string.IsNullOrWhiteSpace(query)) return new List<Ayah>();

        string cleanQuery = query.Trim();
        var results = await _database.Table<Ayah>()
                                     .Where(a => a.Text.Contains(cleanQuery))
                                     .Take(maxResults)
                                     .ToListAsync();

        if (results.Any())
        {
            var surahs = await GetSurahsAsync();
            foreach (var ayah in results)
            {
                ayah.Surah = surahs.FirstOrDefault(s => s.Number == ayah.SurahNumber);
            }
        }
        return results;
    }

    public async Task SaveSurahsAsync(List<Surah> surahs)
    {
        await Init();
        await _writeSemaphore.WaitAsync();
        try
        {
            await _database.InsertAllAsync(surahs, "OR REPLACE");
        }
        finally
        {
            _writeSemaphore.Release();
        }
    }

    public async Task SaveAyahsAsync(List<Ayah> ayahs)
    {
        await Init();
        await _writeSemaphore.WaitAsync();
        try
        {
            await _database.InsertAllAsync(ayahs, "OR REPLACE");
        }
        finally
        {
            _writeSemaphore.Release();
        }
    }

    public async Task UpdateAyahsInTransactionAsync(List<Ayah> ayahs)
    {
        await Init();
        await _writeSemaphore.WaitAsync();
        try
        {
            await _database.RunInTransactionAsync(conn =>
            {
                foreach (var ayah in ayahs)
                {
                    conn.Update(ayah);
                }
            });
        }
        finally
        {
            _writeSemaphore.Release();
        }
    }

    public async Task UpdateAyahAsync(Ayah ayah)
    {
        await Init();
        await _writeSemaphore.WaitAsync();
        try
        {
            await _database.UpdateAsync(ayah);
        }
        finally
        {
            _writeSemaphore.Release();
        }
    }

    public async Task<int> GetAyahCountAsync()
    {
        await Init();
        return await _database.Table<Ayah>().CountAsync();
    }

    public async Task ClearAllDataAsync()
    {
        await Init();
        await _database.DeleteAllAsync<Surah>();
        await _database.DeleteAllAsync<Ayah>();
    }
}
