namespace PowerPlanner.Models;

public class Schedule
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public DateTime PeriodStart { get; set; }

    public ScheduleStatus Status { get; set; } = ScheduleStatus.Proposed;

    // weighting, limit and approval time are saved with the schedule (NFR15)
    public DateTime? ApprovedAt { get; set; }

    public Weighting Weighting { get; set; } = new Weighting();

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
