using PowerPlanner.DataAccess;
using PowerPlanner.Models;

namespace PowerPlanner.Services;

// The scheduling logic (UC2, UC3, UC4).
// KAN-6 (US4), KAN-7 (US5), KAN-8 (US6), KAN-15 (US11), KAN-16 (US12), KAN-18 (US15) and KAN-19 (US10).
//
// How it works, in short:
//   1. Every hour in the 24-hour period gets a score between 0 and 1 from its price and CO2.
//      Lower score = better hour to use power in.
//   2. The processes are put in order: least slack first (processes without slack come first),
//      and on equal slack the highest energy demand first.
//   3. Each process is placed in the hours with the lowest total score inside its time window.
//      If the capacity limit is on, an hour can only be used if there is power left in it.
//      A process that cannot be placed is marked Infeasible.
//   4. Expected cost and CO2 are calculated for every placed process.
//
// Hours without price or CO2 data are never used (UC2, extension 2a).
public class ScheduleService
{
    private readonly IPriceDataSource priceDataSource;

    public ScheduleService(IPriceDataSource priceDataSource)
    {
        this.priceDataSource = priceDataSource;
    }

    // Generates a proposed schedule for the 24 hours starting at periodStart.
    public Schedule GenerateSchedule(List<Process> processes, DateTime periodStart, Weighting weighting, CapacityLimit capacityLimit)
    {
        DateTime periodEnd = periodStart.AddHours(24);
        List<PriceDataPoint> hours = priceDataSource.GetData(periodStart, periodEnd);

        Schedule schedule = new Schedule();
        schedule.PeriodStart = periodStart;
        schedule.Weighting = weighting;
        schedule.CapacityLimit = capacityLimit;

        // Step 1: a score for every hour (US5).
        List<double> scores = CalculateHourScores(hours, weighting);

        // Step 2: the order the processes are placed in (US4, US5).
        List<Process> orderedProcesses = OrderProcesses(processes);

        // How much power is already used in each hour by the processes placed so far.
        // Only needed when the capacity limit is on.
        double[] usedKw = new double[hours.Count];

        // Step 3 and 4: place each process and calculate its cost and CO2 (US5, US6, US11).
        foreach (Process process in orderedProcesses)
        {
            ScheduledProcess scheduledProcess = new ScheduledProcess();
            scheduledProcess.Process = process;
            PlaceProcess(scheduledProcess, process, hours, scores, usedKw, capacityLimit);
            schedule.ScheduledProcesses.Add(scheduledProcess);
        }

        // Show the processes in the order they run. Infeasible processes have no start time and come first.
        schedule.ScheduledProcesses = schedule.ScheduledProcesses.OrderBy(sp => sp.StartTime()).ToList();

        return schedule;
    }

    // Places one process in its best hours, or marks it Infeasible if it does not fit (US5, US11).
    // "rules" is the process whose time window is used. It is normally the process itself,
    // but RunImmediately passes a copy with a later earliest start.
    private void PlaceProcess(ScheduledProcess scheduledProcess, Process rules, List<PriceDataPoint> hours,
        List<double> scores, double[] usedKw, CapacityLimit capacityLimit)
    {
        List<int> chosenHours;
        if (rules.IsInterruptible)
        {
            chosenHours = FindBestSeparateHours(rules, hours, scores, usedKw, capacityLimit);
        }
        else
        {
            chosenHours = FindBestBlock(rules, hours, scores, usedKw, capacityLimit);
        }

        scheduledProcess.AssignedHours = new List<DateTime>();
        if (chosenHours.Count == 0)
        {
            // No room for the process inside its time window (US11).
            scheduledProcess.Status = ScheduledProcessStatus.Infeasible;
            scheduledProcess.ExpectedCostDkk = 0;
            scheduledProcess.ExpectedCo2Kg = 0;
            return;
        }

        scheduledProcess.Status = ScheduledProcessStatus.Scheduled;
        foreach (int i in chosenHours)
        {
            scheduledProcess.AssignedHours.Add(hours[i].Timestamp);
            usedKw[i] += rules.PowerDemandKw;
        }
        CalculateCostAndCo2(scheduledProcess, hours);
    }

    // Gives every hour a score between 0 and 1. Lower is better (US5, FR4).
    // Price and CO2 are first normalized within the period: the lowest value becomes 0, the highest 1.
    // score = PriceWeight * normalized price + Co2Weight * normalized CO2
    public List<double> CalculateHourScores(List<PriceDataPoint> hours, Weighting weighting)
    {
        List<double> scores = new List<double>();
        if (hours.Count == 0)
        {
            return scores;
        }

        double minPrice = hours.Min(h => h.PriceDkkPerMwh);
        double maxPrice = hours.Max(h => h.PriceDkkPerMwh);
        double minCo2 = hours.Min(h => h.Co2GramsPerKwh);
        double maxCo2 = hours.Max(h => h.Co2GramsPerKwh);

        foreach (PriceDataPoint hour in hours)
        {
            double normalizedPrice = Normalize(hour.PriceDkkPerMwh, minPrice, maxPrice);
            double normalizedCo2 = Normalize(hour.Co2GramsPerKwh, minCo2, maxCo2);
            double score = weighting.PriceWeight * normalizedPrice + weighting.Co2Weight * normalizedCo2;
            scores.Add(score);
        }
        return scores;
    }

    // Min-max normalization. If all values are the same, every hour is equally good, so 0 is returned.
    private double Normalize(double value, double min, double max)
    {
        if (max == min)
        {
            return 0;
        }
        return (value - min) / (max - min);
    }

    // Least slack first, so the processes that are hardest to move get their hours first (US4).
    // Processes without slack therefore always come first.
    // On equal slack, the highest energy demand goes first (US5).
    public List<Process> OrderProcesses(List<Process> processes)
    {
        return processes
            .OrderBy(p => p.SlackHours())
            .ThenByDescending(p => p.EnergyDemandKwh())
            .ToList();
    }

    // Finds the block of consecutive hours with the lowest total score inside the process's time window.
    // Returns the positions (indexes) of the chosen hours, or an empty list if the process does not fit.
    // On equal scores the earliest block wins, because we only replace the best block when a new one is strictly lower.
    // A process without slack only fits in one block, so it is placed at its earliest start (US4).
    public List<int> FindBestBlock(Process process, List<PriceDataPoint> hours, List<double> scores,
        double[] usedKw, CapacityLimit capacityLimit)
    {
        List<int> bestBlock = new List<int>();
        double bestScore = double.MaxValue;

        for (int start = 0; start + process.DurationHours <= hours.Count; start++)
        {
            DateTime blockStart = hours[start].Timestamp;
            DateTime blockEnd = blockStart.AddHours(process.DurationHours);

            bool insideWindow = blockStart >= process.EarliestStart && blockEnd <= process.LatestFinish;

            // The last hour in the block must be exactly (duration - 1) hours after the first.
            // If not, there is a gap in the data inside the block, and the block cannot be used.
            bool noGap = hours[start + process.DurationHours - 1].Timestamp == blockEnd.AddHours(-1);

            if (!insideWindow || !noGap)
            {
                continue;
            }

            bool enoughRoom = true;
            double blockScore = 0;
            for (int i = start; i < start + process.DurationHours; i++)
            {
                if (!HasRoom(process, i, usedKw, capacityLimit))
                {
                    enoughRoom = false;
                }
                blockScore += scores[i];
            }
            if (!enoughRoom)
            {
                continue;
            }

            if (blockScore < bestScore)
            {
                bestScore = blockScore;
                bestBlock = new List<int>();
                for (int i = start; i < start + process.DurationHours; i++)
                {
                    bestBlock.Add(i);
                }
            }
        }

        return bestBlock;
    }

    // For an interruptible process (FR15): picks the hours with the lowest scores inside the time window.
    // The hours do not have to be next to each other. On equal scores the earliest hour wins.
    // Returns an empty list if there are not enough usable hours.
    public List<int> FindBestSeparateHours(Process process, List<PriceDataPoint> hours, List<double> scores,
        double[] usedKw, CapacityLimit capacityLimit)
    {
        List<int> usableHours = new List<int>();
        for (int i = 0; i < hours.Count; i++)
        {
            DateTime hourStart = hours[i].Timestamp;
            DateTime hourEnd = hourStart.AddHours(1);
            bool insideWindow = hourStart >= process.EarliestStart && hourEnd <= process.LatestFinish;
            if (insideWindow && HasRoom(process, i, usedKw, capacityLimit))
            {
                usableHours.Add(i);
            }
        }

        if (process.DurationHours <= 0 || usableHours.Count < process.DurationHours)
        {
            return new List<int>();
        }

        // Sort by score (lowest first), then by time (earliest first), and take as many hours as needed.
        List<int> chosen = usableHours
            .OrderBy(i => scores[i])
            .ThenBy(i => i)
            .Take(process.DurationHours)
            .OrderBy(i => i)
            .ToList();

        return chosen;
    }

    // True if the process can use hour number i without going over the capacity limit.
    // Always true when the limit is turned off.
    private bool HasRoom(Process process, int i, double[] usedKw, CapacityLimit capacityLimit)
    {
        if (!capacityLimit.IsEnabled)
        {
            return true;
        }
        return usedKw[i] + process.PowerDemandKw <= capacityLimit.MaxPowerKw;
    }

    // Expected cost and CO2 for a placed process (US6).
    //   cost (DKK) = power (kW) * price (DKK/MWh) / 1000, summed over the assigned hours
    //   CO2 (kg)   = power (kW) * CO2 (g/kWh) / 1000, summed over the assigned hours
    // Example: 100 kW for 2 hours at 500 DKK/MWh and 150 g/kWh = 100 DKK and 30 kg CO2.
    public void CalculateCostAndCo2(ScheduledProcess scheduledProcess, List<PriceDataPoint> hours)
    {
        double cost = 0;
        double co2 = 0;
        double powerKw = scheduledProcess.Process.PowerDemandKw;

        foreach (DateTime assignedHour in scheduledProcess.AssignedHours)
        {
            PriceDataPoint? hour = hours.FirstOrDefault(h => h.Timestamp == assignedHour);
            if (hour == null)
            {
                continue;
            }
            cost += powerKw * hour.PriceDkkPerMwh / 1000;
            co2 += powerKw * hour.Co2GramsPerKwh / 1000;
        }

        scheduledProcess.ExpectedCostDkk = cost;
        scheduledProcess.ExpectedCo2Kg = co2;
    }

    // Returns the hours in the 24-hour period that have no price or CO2 data (US10, FR11).
    public List<DateTime> FindMissingHours(DateTime periodStart)
    {
        List<PriceDataPoint> hours = priceDataSource.GetData(periodStart, periodStart.AddHours(24));
        List<DateTime> missing = new List<DateTime>();
        for (int h = 0; h < 24; h++)
        {
            DateTime hour = periodStart.AddHours(h);
            if (!hours.Any(p => p.Timestamp == hour))
            {
                missing.Add(hour);
            }
        }
        return missing;
    }

    // Moves a process to a new start time if it stays inside its time window and the planning day (US12).
    // The process then runs in consecutive hours from the new start. Cost and CO2 are recalculated.
    // The capacity limit is not checked here: a manual move is the planner's own decision.
    // Returns false if the move is not allowed, and then nothing is changed.
    public bool MoveProcess(Schedule schedule, ScheduledProcess scheduledProcess, DateTime newStart)
    {
        Process process = scheduledProcess.Process;
        DateTime newEnd = newStart.AddHours(process.DurationHours);
        DateTime periodEnd = schedule.PeriodStart.AddHours(24);

        bool insideWindow = newStart >= process.EarliestStart && newEnd <= process.LatestFinish;
        bool insidePeriod = newStart >= schedule.PeriodStart && newEnd <= periodEnd;
        if (!insideWindow || !insidePeriod)
        {
            return false;
        }

        scheduledProcess.AssignedHours = new List<DateTime>();
        for (int i = 0; i < process.DurationHours; i++)
        {
            scheduledProcess.AssignedHours.Add(newStart.AddHours(i));
        }
        scheduledProcess.Status = ScheduledProcessStatus.Scheduled;

        List<PriceDataPoint> hours = priceDataSource.GetData(schedule.PeriodStart, periodEnd);
        CalculateCostAndCo2(scheduledProcess, hours);
        return true;
    }

    // Runs a process immediately (US15, UC4).
    //   1. The urgent process runs from "now" in consecutive hours, even outside its time window.
    //   2. Processes that have already started (start before "now") keep their hours.
    //   3. All other processes are placed again with the normal rules, but only in hours from "now" on.
    //   4. The schedule goes back to Proposed, so it must be approved again.
    public void RunImmediately(Schedule schedule, ScheduledProcess urgent, DateTime now)
    {
        DateTime periodEnd = schedule.PeriodStart.AddHours(24);
        List<PriceDataPoint> hours = priceDataSource.GetData(schedule.PeriodStart, periodEnd);
        List<double> scores = CalculateHourScores(hours, schedule.Weighting);
        double[] usedKw = new double[hours.Count];

        // 1. The urgent process runs from now.
        urgent.AssignedHours = new List<DateTime>();
        for (int i = 0; i < urgent.Process.DurationHours; i++)
        {
            DateTime hour = now.AddHours(i);
            if (hour < periodEnd)
            {
                urgent.AssignedHours.Add(hour);
            }
        }
        urgent.Status = ScheduledProcessStatus.Scheduled;
        CalculateCostAndCo2(urgent, hours);
        AddUsedPower(urgent, hours, usedKw);

        // 2. Split the other processes into "already started" and "to place again".
        List<ScheduledProcess> toPlace = new List<ScheduledProcess>();
        foreach (ScheduledProcess sp in schedule.ScheduledProcesses)
        {
            if (sp == urgent)
            {
                continue;
            }

            bool alreadyStarted = sp.Status == ScheduledProcessStatus.Scheduled && sp.StartTime() < now;
            if (alreadyStarted)
            {
                AddUsedPower(sp, hours, usedKw);
            }
            else
            {
                toPlace.Add(sp);
            }
        }

        // 3. Place the rest again, in the normal order, from now on.
        List<Process> ordered = OrderProcesses(toPlace.Select(sp => sp.Process).ToList());
        foreach (Process process in ordered)
        {
            ScheduledProcess sp = toPlace.First(x => x.Process == process);

            // A copy of the process with a later earliest start, so no hours before "now" are used.
            Process rules = new Process
            {
                Name = process.Name,
                PowerDemandKw = process.PowerDemandKw,
                DurationHours = process.DurationHours,
                EarliestStart = process.EarliestStart > now ? process.EarliestStart : now,
                LatestFinish = process.LatestFinish,
                IsInterruptible = process.IsInterruptible
            };
            PlaceProcess(sp, rules, hours, scores, usedKw, schedule.CapacityLimit);
        }

        // 4. Back to Proposed: the changed schedule must be approved again.
        schedule.Status = ScheduleStatus.Proposed;
        schedule.ApprovedAt = null;
        schedule.ScheduledProcesses = schedule.ScheduledProcesses.OrderBy(sp => sp.StartTime()).ToList();
    }

    // Adds a placed process's power to the hours it runs in, so the capacity limit can see it.
    private void AddUsedPower(ScheduledProcess sp, List<PriceDataPoint> hours, double[] usedKw)
    {
        for (int i = 0; i < hours.Count; i++)
        {
            if (sp.AssignedHours.Contains(hours[i].Timestamp))
            {
                usedKw[i] += sp.Process.PowerDemandKw;
            }
        }
    }
}