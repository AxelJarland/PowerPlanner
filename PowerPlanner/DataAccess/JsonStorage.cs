using System.Text.Json;
using PowerPlanner.Models;

namespace PowerPlanner.DataAccess;

// Stores data as JSON files in a folder on disk.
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
        // If nothing has been saved yet, the default 50/50 weighting is used.
        return Load("weighting.json", new Weighting());
    }

    public void SaveCapacityLimit(CapacityLimit capacityLimit)
    {
        Save("capacity.json", capacityLimit);
    }

    public CapacityLimit LoadCapacityLimit()
    {
        // If nothing has been saved yet, the limit is turned off.
        return Load("capacity.json", new CapacityLimit());
    }

    // Writes any object to a JSON file.
    private void Save<T>(string fileName, T data)
    {
        string json = JsonSerializer.Serialize(data, options);
        File.WriteAllText(Path.Combine(folderPath, fileName), json);
    }

    // Reads a JSON file. Returns the default value if the file does not exist yet.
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
