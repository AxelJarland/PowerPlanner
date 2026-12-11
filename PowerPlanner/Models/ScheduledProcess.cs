namespace PowerPlanner.Models;

// One process placed in a schedule: which hours it runs in, and what it is expected to cost.
public class ScheduledProcess
{
    public Process Process { get; set; } = new Process();

    // The start of every hour the process runs in.
    // A normal process has consecutive hours; an interruptible process may have gaps (FR15).
    public List<DateTime> AssignedHours { get; set; } = new List<DateTime>();

    public ScheduledProcessStatus Status { get; set; } = ScheduledProcessStatus.Scheduled;

    public double ExpectedCostDkk { get; set; }
    public double ExpectedCo2Kg { get; set; }

    // The first hour the process runs in. Returns DateTime.MinValue if it has no hours (infeasible).
    public DateTime StartTime()
    {
        if (AssignedHours.Count == 0)
        {
            return DateTime.MinValue;
        }
        return AssignedHours.Min();
    }
    // The end of the last hour the process runs in. Returns DateTime.MinValue if it has no hours (infeasible).
    public DateTime EndTime()
    {
        if (AssignedHours.Count == 0)
        {
            return DateTime.MinValue;
        }
        return AssignedHours.Max().AddHours(1);
    }
}
