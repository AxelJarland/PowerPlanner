using PowerPlanner.DataAccess;
using PowerPlanner.Models;

namespace PowerPlanner.Services;

// the scheduling logic
// 1. every hour gets a score from price and co2, lower is better
// 2. least slack first, then biggest energy use first
// 3. each process goes in the lowest scoring hours in its window
// 4. cost and co2 get calculated
public class ScheduleService
{
    private readonly IPriceDataSource priceDataSource;

    public ScheduleService(IPriceDataSource priceDataSource)
    {
        this.priceDataSource = priceDataSource;
    }

    public Schedule GenerateSchedule(List<Process> processes, DateTime periodStart, Weighting weighting, CapacityLimit capacityLimit)
    {
        DateTime periodEnd = periodStart.AddHours(24);
        List<PriceDataPoint> hours = priceDataSource.GetData(periodStart, periodEnd);

        Schedule schedule = new Schedule();
        schedule.PeriodStart = periodStart;
        schedule.Weighting = weighting;
        schedule.CapacityLimit = capacityLimit;

        List<double> scores = CalculateHourScores(hours, weighting);

        List<Process> orderedProcesses = OrderProcesses(processes);

        // power already used per hour, only matters with the capacity limit on
        double[] usedKw = new double[hours.Count];

        foreach (Process process in orderedProcesses)
        {
            ScheduledProcess scheduledProcess = new ScheduledProcess();
            scheduledProcess.Process = process;
            PlaceProcess(scheduledProcess, process, hours, scores, usedKw, capacityLimit);
            schedule.ScheduledProcesses.Add(scheduledProcess);
        }

        // sort by start time, infeasible ones end up first
        schedule.ScheduledProcesses = schedule.ScheduledProcesses.OrderBy(sp => sp.StartTime()).ToList();

        return schedule;
    }

    // rules is normally the process itself, RunImmediately passes a copy with a later earliest start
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
            // doesnt fit (US11)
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

    // min-max normalised within the day, lowest = 0, highest = 1
    // score = price weight * price + co2 weight * co2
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

    // all values the same means every hour is equal, so 0
    private double Normalize(double value, double min, double max)
    {
        if (max == min)
        {
            return 0;
        }
        return (value - min) / (max - min);
    }

    public List<Process> OrderProcesses(List<Process> processes)
    {
        return processes
            .OrderBy(p => p.SlackHours())
            .ThenByDescending(p => p.EnergyDemandKwh())
            .ToList();
    }

    // cheapest block of hours in a row, returns indexes or empty if it doesnt fit
    // ties go to the earliest block since we only swap on a strictly lower score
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

            // if the last hour isnt duration-1 hours after the first theres a gap in the data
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

    // interruptible processes, cheapest single hours in the window (FR15)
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

        // lowest score first, ties go to the earliest hour
        List<int> chosen = usableHours
            .OrderBy(i => scores[i])
            .ThenBy(i => i)
            .Take(process.DurationHours)
            .OrderBy(i => i)
            .ToList();

        return chosen;
    }

    // always true when the limit is off
    private bool HasRoom(Process process, int i, double[] usedKw, CapacityLimit capacityLimit)
    {
        if (!capacityLimit.IsEnabled)
        {
            return true;
        }
        return usedKw[i] + process.PowerDemandKw <= capacityLimit.MaxPowerKw;
    }

    // cost = kW * DKK/MWh / 1000, co2 = kW * g/kWh / 1000, summed over the hours (US6)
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

    // hours with no data (US10)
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

    // manual move (US12), capacity limit isnt checked since its the planners call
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

    // run now (US15): urgent process starts now, started ones stay, the rest gets planned again
    public void RunImmediately(Schedule schedule, ScheduledProcess urgent, DateTime now)
    {
        DateTime periodEnd = schedule.PeriodStart.AddHours(24);
        List<PriceDataPoint> hours = priceDataSource.GetData(schedule.PeriodStart, periodEnd);
        List<double> scores = CalculateHourScores(hours, schedule.Weighting);
        double[] usedKw = new double[hours.Count];

        // runs from now, even outside its window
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

        List<Process> ordered = OrderProcesses(toPlace.Select(sp => sp.Process).ToList());
        foreach (Process process in ordered)
        {
            ScheduledProcess sp = toPlace.First(x => x.Process == process);

            // copy with a later earliest start so nothing goes before now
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

        // has to be approved again
        schedule.Status = ScheduleStatus.Proposed;
        schedule.ApprovedAt = null;
        schedule.ScheduledProcesses = schedule.ScheduledProcesses.OrderBy(sp => sp.StartTime()).ToList();
    }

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