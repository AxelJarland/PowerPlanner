using PowerPlanner.DataAccess;
using PowerPlanner.Models;

namespace PowerPlanner.Services;

public class SavingsTestResult
{
    public int DaysTested { get; set; }
    public List<double> DkkPerMwh { get; set; } = new List<double>();
    public List<double> KgCo2PerMwh { get; set; } = new List<double>();
}

// optimized schedule vs random schedules (KAN-12)
public class SavingsTestService
{
    private readonly IPriceDataSource priceDataSource;
    private readonly ScheduleService scheduleService;

    public SavingsTestService(IPriceDataSource priceDataSource, ScheduleService scheduleService)
    {
        this.priceDataSource = priceDataSource;
        this.scheduleService = scheduleService;
    }

    // savings per MWh = (random - optimized) / energy of the processes with slack
    // processes are registered on firstDay, their windows get moved to each test day
    public SavingsTestResult Run(List<Process> processes, DateTime firstDay, int days, int runsPerDay, Weighting weighting)
    {
        SavingsTestResult result = new SavingsTestResult();
        Random random = new Random(42); // fixed seed, same result every time

        for (int d = 0; d < days; d++)
        {
            DateTime day = firstDay.AddDays(d);
            List<PriceDataPoint> hours = priceDataSource.GetData(day, day.AddHours(24));
            if (hours.Count < 24)
            {
                continue; // skip days with missing data
            }

            List<Process> dayProcesses = processes.Select(p => MoveToDay(p, d)).ToList();
            Schedule optimized = scheduleService.GenerateSchedule(dayProcesses, day, weighting, new CapacityLimit());

            // only placed processes with slack, the others run at the same time anyway
            List<ScheduledProcess> flexible = optimized.ScheduledProcesses
                .Where(sp => sp.Status == ScheduledProcessStatus.Scheduled && sp.Process.SlackHours() > 0)
                .ToList();

            double flexibleMwh = flexible.Sum(sp => sp.Process.EnergyDemandKwh()) / 1000;
            if (flexibleMwh == 0)
            {
                continue;
            }

            double optimizedCost = flexible.Sum(sp => sp.ExpectedCostDkk);
            double optimizedCo2 = flexible.Sum(sp => sp.ExpectedCo2Kg);
            result.DaysTested++;

            for (int r = 0; r < runsPerDay; r++)
            {
                double randomCost = 0;
                double randomCo2 = 0;
                foreach (ScheduledProcess sp in flexible)
                {
                    ScheduledProcess randomSp = PlaceRandomly(sp.Process, hours, random);
                    randomCost += randomSp.ExpectedCostDkk;
                    randomCo2 += randomSp.ExpectedCo2Kg;
                }
                result.DkkPerMwh.Add((randomCost - optimizedCost) / flexibleMwh);
                result.KgCo2PerMwh.Add((randomCo2 - optimizedCo2) / flexibleMwh);
            }
        }

        return result;
    }

    // random start inside the window, runs in one block like unplanned operation
    private ScheduledProcess PlaceRandomly(Process process, List<PriceDataPoint> hours, Random random)
    {
        ScheduledProcess sp = new ScheduledProcess { Process = process };

        List<int> possibleStarts = new List<int>();
        for (int start = 0; start + process.DurationHours <= hours.Count; start++)
        {
            DateTime blockStart = hours[start].Timestamp;
            DateTime blockEnd = blockStart.AddHours(process.DurationHours);
            if (blockStart >= process.EarliestStart && blockEnd <= process.LatestFinish)
            {
                possibleStarts.Add(start);
            }
        }
        if (possibleStarts.Count == 0)
        {
            return sp;
        }

        int chosen = possibleStarts[random.Next(possibleStarts.Count)];
        for (int i = 0; i < process.DurationHours; i++)
        {
            sp.AssignedHours.Add(hours[chosen + i].Timestamp);
        }
        scheduleService.CalculateCostAndCo2(sp, hours);
        return sp;
    }

    private Process MoveToDay(Process p, int dayOffset)
    {
        return new Process
        {
            Id = p.Id,
            Name = p.Name,
            PowerDemandKw = p.PowerDemandKw,
            DurationHours = p.DurationHours,
            EarliestStart = p.EarliestStart.AddDays(dayOffset),
            LatestFinish = p.LatestFinish.AddDays(dayOffset),
            IsInterruptible = p.IsInterruptible
        };
    }
}