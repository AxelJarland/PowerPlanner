using System.Text.Json;
using PowerPlanner.Models;

namespace PowerPlanner.DataAccess;

public class JsonStorage : IStorage
{
    private readonly string folderPath;
    private readonly JsonSerializerOptions options = new JsonSerializerOptions { WriteIndented = true };

    public JsonStorage(string folderPath)
    {
        this.folderPath = folderPath;
        Directory.CreateDirectory(folderPath);
    }

    public void SaveProcesses(List<Process> processes)
    {
        Save("processes.json", processes);
    }

    public List<Process> LoadProcesses()
    {
        return Load("processes.json", new List<Process>());
    }

    public void SaveSchedules(List<Schedule> schedules)
    {
        Save("schedules.json", schedules);
    }

    public List<Schedule> LoadSchedules()
    {
        return Load("schedules.json", new List<Schedule>());
    }

    public void SaveWeighting(Weighting weighting)
    {
        Save("weighting.json", weighting);
    }

    public Weighting LoadWeighting()
    {
        // 50/50 if nothing is saved yet
        return Load("weighting.json", new Weighting());
    }

    public void SaveCapacityLimit(CapacityLimit capacityLimit)
    {
        Save("capacity.json", capacityLimit);
    }

    public CapacityLimit LoadCapacityLimit()
    {
        // off if nothing is saved yet
        return Load("capacity.json", new CapacityLimit());
    }

    private void Save<T>(string fileName, T data)
    {
        string json = JsonSerializer.Serialize(data, options);
        File.WriteAllText(Path.Combine(folderPath, fileName), json);
    }

    // default value if the file doesnt exist yet
    private T Load<T>(string fileName, T defaultValue)
    {
        string path = Path.Combine(folderPath, fileName);
        if (!File.Exists(path))
        {
            return defaultValue;
        }

        string json = File.ReadAllText(path);
        T? data = JsonSerializer.Deserialize<T>(json, options);
        if (data == null)
        {
            return defaultValue;
        }
        return data;
    }
}
