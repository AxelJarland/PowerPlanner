using PowerPlanner.Models;

namespace PowerPlanner.DataAccess;

// Saves and loads the application's data, so it survives a restart (NFR6).
public interface IStorage
{
    void SaveProcesses(List<Process> processes);
    List<Process> LoadProcesses();

    void SaveSchedules(List<Schedule> schedules);
    List<Schedule> LoadSchedules();

    void SaveWeighting(Weighting weighting);
    Weighting LoadWeighting();

    void SaveCapacityLimit(CapacityLimit capacityLimit);
    CapacityLimit LoadCapacityLimit();
}
