namespace PowerPlanner.Models;

// a process placed in a schedule
public class ScheduledProcess
{
    public Process Process { get; set; } = new Process();

    // interruptible processes can have gaps (FR15)
    public List<DateTime> AssignedHours { get; set; } = new List<DateTime>();

    public ScheduledProcessStatus Status { get; set; } = ScheduledProcessStatus.Scheduled;

    public double ExpectedCostDkk { get; set; }
    public double ExpectedCo2Kg { get; set; }

    // MinValue if infeasible
    public DateTime StartTime()
    {
        if (AssignedHours.Count == 0)
        {
            return DateTime.MinValue;
        }
        return AssignedHours.Min();
    }
    // MinValue if infeasible
    public DateTime EndTime()
    {
        if (AssignedHours.Count == 0)
        {
            return DateTime.MinValue;
        }
        return AssignedHours.Max().AddHours(1);
    }
}
