namespace PowerPlanner.Models;

// A 24-hour schedule with the processes placed in it (UC2, UC3).
public class Schedule
{
    public Guid Id { get; set; } = Guid.NewGuid();

    // Start of the 24-hour planning period.
    public DateTime PeriodStart { get; set; }

    public ScheduleStatus Status { get; set; } = ScheduleStatus.Proposed;

    // Set when the Production Planner approves the schedule (NFR15).
    public DateTime? ApprovedAt { get; set; }

    // The weighting the schedule was made with, stored with it (NFR15).
    public Weighting Weighting { get; set; } = new Weighting();

    // The capacity limit the schedule was made with.
    public CapacityLimit CapacityLimit { get; set; } = new CapacityLimit();

    public List<ScheduledProcess> ScheduledProcesses { get; set; } = new List<ScheduledProcess>();

    public double TotalCostDkk()
    {
        double total = 0;
        foreach (ScheduledProcess sp in ScheduledProcesses)
        {
            total += sp.ExpectedCostDkk;
        }
        return total;
    }

    public double TotalCo2Kg()
    {
        double total = 0;
        foreach (ScheduledProcess sp in ScheduledProcesses)
        {
            total += sp.ExpectedCo2Kg;
        }
        return total;
    }

    public void Approve()
    {
        Status = ScheduleStatus.Approved;
        ApprovedAt = DateTime.Now;
    }

    public void Reject()
    {
        Status = ScheduleStatus.Rejected;
    }
}
