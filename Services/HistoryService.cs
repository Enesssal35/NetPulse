using System.Text.Json;
using NetPulse.Models;

namespace NetPulse.Services;

public sealed class HistoryService
{
    private const int MaxRecords = 25;
    private readonly string _filePath;

    public HistoryService()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string dir = Path.Combine(appData, "NetPulse");
        Directory.CreateDirectory(dir);
        _filePath = Path.Combine(dir, "history.json");
    }

    public List<SpeedTestRecord> Load()
    {
        try
        {
            if (!File.Exists(_filePath))
                return [];

            string json = File.ReadAllText(_filePath);
            return JsonSerializer.Deserialize<List<SpeedTestRecord>>(json) ?? [];
        }
        catch
        {
            return [];
        }
    }

    public void Save(List<SpeedTestRecord> records)
    {
        try
        {
            var trimmed = records.Take(MaxRecords).ToList();
            string json = JsonSerializer.Serialize(trimmed, new JsonSerializerOptions
            {
                WriteIndented = true
            });
            File.WriteAllText(_filePath, json);
        }
        catch
        {
            // Geçmiş yazılamasa bile hız testini engelleme
        }
    }

    public void Clear()
    {
        try
        {
            if (File.Exists(_filePath))
                File.Delete(_filePath);
        }
        catch { }
    }
}
