namespace PowerPlanner.Models;

// An energy-intensive production process that has to run within a time window (FR1).
public class Process
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";

    // Power demand while the process runs, in kW.
    public double PowerDemandKw { get; set; }

    // How many whole hours the process runs.
    public int DurationHours { get; set; }

    // The process may not start before this time.
    public DateTime EarliestStart { get; set; }

    // The process must be finished at this time.
    public DateTime LatestFinish { get; set; }

    public int Priority { get; set; }

    // True if the process can be split across hours that are not next to each other.
    public bool IsInterruptible { get; set; }

    // Total energy used by the process, in kWh.
    public double EnergyDemandKwh()
    {
        return PowerDemandKw * DurationHours;
    }

    // How many hours the process can be moved within its time window.
    // Slack = latest finish - earliest start - duration. 0 means only one possible position.
    public int SlackHours()
    {
        int windowHours = (int)(LatestFinish - EarliestStart).TotalHours;
        return windowHours - DurationHours;
    }
}
