using PowerPlanner.DataAccess;
using PowerPlanner.Models;

namespace PowerPlanner.Services;

// The scheduling logic (UC2, UC3).
// This is the skeleton: the method bodies are filled in under KAN-6 (US4), KAN-7 (US5)
// and KAN-8 (US6), with unit tests under KAN-11.
public class ScheduleService
{
    private readonly IPriceDataSource priceDataSource;

    public ScheduleService(IPriceDataSource priceDataSource)
    {
        this.priceDataSource = priceDataSource;
    }

    // Generates a proposed schedule for the 24 hours starting at periodStart.
    public Schedule GenerateSchedule(List<Process> processes, DateTime periodStart, Weighting weighting)
    {
        DateTime periodEnd = periodStart.AddHours(24);
        List<PriceDataPoint> hours = priceDataSource.GetData(periodStart, periodEnd);

        Schedule schedule = new Schedule();
        schedule.PeriodStart = periodStart;
        schedule.Weighting = weighting;

        // TODO (US5): give every hour a score.
        //   1. Normalize price and CO2 to 0-1 within the period (lowest = 0, highest = 1).
        //   2. score = PriceWeight * normalized price + Co2Weight * normalized CO2. Lower is better.

        // TODO (US4): place processes without slack first, at their earliest start.

        // TODO (US5): sort the other processes by energy demand, highest first, and place each one
        //   in the block of consecutive hours with the lowest total score inside its time window.
        //   On equal scores, choose the earliest block.

        // TODO (US11): processes whose duration is longer than their time window get status Infeasible.

        // TODO (US6): calculate expected cost and CO2 for each placed process:
        //   cost (DKK)  = power (kW) * price (DKK/MWh) / 1000, summed over the assigned hours
        //   CO2 (kg)    = power (kW) * CO2 (g/kWh) / 1000, summed over the assigned hours

        return schedule;
    }

    // Moves a process to a new start time if it stays inside its time window (US12).
    // Returns false if the move is not allowed.
    public bool MoveProcess(Schedule schedule, ScheduledProcess scheduledProcess, DateTime newStart)
    {
        // TODO (US12)
        return false;
    }
}
