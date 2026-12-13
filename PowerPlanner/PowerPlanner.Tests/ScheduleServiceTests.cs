using PowerPlanner.DataAccess;
using PowerPlanner.Models;
using PowerPlanner.Services;

namespace PowerPlanner.Tests;

// unit tests for the scheduling (KAN-11), small made-up days so the answer can be worked out by hand
public class ScheduleServiceTests
{
    private static readonly DateTime Day = new DateTime(2026, 1, 15);

    // ---------- Helpers ----------

    // fake data source so the tests dont need the csv
    private class FakePriceDataSource : IPriceDataSource
    {
        private readonly List<PriceDataPoint> data;

        public FakePriceDataSource(List<PriceDataPoint> data)
        {
            this.data = data;
        }

        public List<PriceDataPoint> GetData(DateTime from, DateTime to)
        {
            return data.Where(d => d.Timestamp >= from && d.Timestamp < to).ToList();
        }
    }

    // 24 hours at 500 DKK/MWh and 150 g/kWh, tests change the hours they need
    private static List<PriceDataPoint> FlatDay()
    {
        List<PriceDataPoint> hours = new List<PriceDataPoint>();
        for (int h = 0; h < 24; h++)
        {
            hours.Add(new PriceDataPoint { Timestamp = Day.AddHours(h), PriceDkkPerMwh = 500, Co2GramsPerKwh = 150 });
        }
        return hours;
    }

    private static Process MakeProcess(string name, double kw, int duration, int earliestHour, int latestHour, bool interruptible = false)
    {
        return new Process
        {
            Name = name,
            PowerDemandKw = kw,
            DurationHours = duration,
            EarliestStart = Day.AddHours(earliestHour),
            LatestFinish = Day.AddHours(latestHour),
            IsInterruptible = interruptible
        };
    }

    private static Schedule Run(List<PriceDataPoint> hours, List<Process> processes, CapacityLimit? capacityLimit = null)
    {
        ScheduleService service = new ScheduleService(new FakePriceDataSource(hours));
        return service.GenerateSchedule(processes, Day, new Weighting(), capacityLimit ?? new CapacityLimit());
    }

    private static ScheduledProcess Find(Schedule schedule, string name)
    {
        return schedule.ScheduledProcesses.First(sp => sp.Process.Name == name);
    }

    // ---------- Zero / empty ----------

    [Fact]
    public void NoProcesses_GivesEmptySchedule()
    {
        Schedule schedule = Run(FlatDay(), new List<Process>());

        Assert.Empty(schedule.ScheduledProcesses);
        Assert.Equal(0, schedule.TotalCostDkk());
    }

    // ---------- Scores (US5) ----------

    [Fact]
    public void Scores_AreNormalizedAndWeighted()
    {
        // prices 100, 200, 300 become 0, 0.5, 1, co2 is the same so its 0
        // with 50/50 that gives 0, 0.25, 0.5
        List<PriceDataPoint> hours = new List<PriceDataPoint>
        {
            new PriceDataPoint { Timestamp = Day, PriceDkkPerMwh = 100, Co2GramsPerKwh = 150 },
            new PriceDataPoint { Timestamp = Day.AddHours(1), PriceDkkPerMwh = 200, Co2GramsPerKwh = 150 },
            new PriceDataPoint { Timestamp = Day.AddHours(2), PriceDkkPerMwh = 300, Co2GramsPerKwh = 150 }
        };
        ScheduleService service = new ScheduleService(new FakePriceDataSource(hours));

        List<double> scores = service.CalculateHourScores(hours, new Weighting());

        Assert.Equal(0, scores[0], 3);
        Assert.Equal(0.25, scores[1], 3);
        Assert.Equal(0.5, scores[2], 3);
    }

    [Fact]
    public void PriceOnlyWeighting_IgnoresCo2()
    {
        // hour 2 is cheapest, hour 5 cleanest, with 100 % price hour 2 should win
        List<PriceDataPoint> hours = FlatDay();
        hours[2].PriceDkkPerMwh = 100;
        hours[5].Co2GramsPerKwh = 10;
        ScheduleService service = new ScheduleService(new FakePriceDataSource(hours));
        Weighting priceOnly = new Weighting { PriceWeight = 1, Co2Weight = 0 };

        Schedule schedule = service.GenerateSchedule(
            new List<Process> { MakeProcess("A", 100, 1, 0, 24) }, Day, priceOnly, new CapacityLimit());

        Assert.Equal(Day.AddHours(2), Find(schedule, "A").StartTime());
    }

    // ---------- One process ----------

    [Fact]
    public void Process_IsPlacedInCheapestBlock()
    {
        List<PriceDataPoint> hours = FlatDay();
        hours[3].PriceDkkPerMwh = 100;
        hours[4].PriceDkkPerMwh = 100;

        Schedule schedule = Run(hours, new List<Process> { MakeProcess("A", 100, 2, 0, 24) });

        Assert.Equal(Day.AddHours(3), Find(schedule, "A").StartTime());
    }

    [Fact]
    public void EqualScores_EarliestBlockWins()
    {
        // all hours equal so the first block should win (NFR4)
        Schedule schedule = Run(FlatDay(), new List<Process> { MakeProcess("A", 100, 2, 6, 20) });

        Assert.Equal(Day.AddHours(6), Find(schedule, "A").StartTime());
    }

    [Fact]
    public void ProcessWithoutSlack_IsPlacedAtEarliestStart()
    {
        // window 8-10 and 2 hours means no slack, cheap hours elsewhere shouldnt matter (US4)
        List<PriceDataPoint> hours = FlatDay();
        hours[1].PriceDkkPerMwh = 50;

        Schedule schedule = Run(hours, new List<Process> { MakeProcess("A", 100, 2, 8, 10) });

        Assert.Equal(Day.AddHours(8), Find(schedule, "A").StartTime());
    }

    [Fact]
    public void ProcessLongerThanWindow_IsInfeasible()
    {
        // 5 hours in a 3 hour window (US11)
        Schedule schedule = Run(FlatDay(), new List<Process> { MakeProcess("A", 100, 5, 8, 11) });

        ScheduledProcess a = Find(schedule, "A");
        Assert.Equal(ScheduledProcessStatus.Infeasible, a.Status);
        Assert.Empty(a.AssignedHours);
        Assert.Equal(0, a.ExpectedCostDkk);
    }

    [Fact]
    public void InterruptibleProcess_UsesSeparateCheapHours()
    {
        // hours 2 and 7 are cheap but not next to each other (FR15)
        List<PriceDataPoint> hours = FlatDay();
        hours[2].PriceDkkPerMwh = 100;
        hours[7].PriceDkkPerMwh = 100;

        Schedule schedule = Run(hours, new List<Process> { MakeProcess("A", 100, 2, 0, 24, interruptible: true) });

        List<DateTime> assigned = Find(schedule, "A").AssignedHours;
        Assert.Equal(new List<DateTime> { Day.AddHours(2), Day.AddHours(7) }, assigned);
    }

    // ---------- Cost and CO2 (US6) ----------

    [Fact]
    public void CostAndCo2_MatchHandCalculation()
    {
        // 100 kW for 2 hours at 500 DKK/MWh and 150 g/kWh = 100 DKK and 30 kg
        Schedule schedule = Run(FlatDay(), new List<Process> { MakeProcess("A", 100, 2, 0, 24) });

        Assert.Equal(100, Find(schedule, "A").ExpectedCostDkk, 3);
        Assert.Equal(30, Find(schedule, "A").ExpectedCo2Kg, 3);
    }

    // ---------- Many processes and the capacity limit ----------

    [Fact]
    public void Order_LeastSlackFirst_ThenHighestEnergy()
    {
        Process noSlack = MakeProcess("NoSlack", 10, 2, 8, 10);     // slack 0
        Process small = MakeProcess("Small", 10, 1, 0, 24);         // slack 23, 10 kWh
        Process big = MakeProcess("Big", 500, 1, 0, 24);            // slack 23, 500 kWh
        ScheduleService service = new ScheduleService(new FakePriceDataSource(FlatDay()));

        List<Process> ordered = service.OrderProcesses(new List<Process> { small, big, noSlack });

        Assert.Equal(new List<string> { "NoSlack", "Big", "Small" }, ordered.Select(p => p.Name).ToList());
    }

    [Fact]
    public void CapacityLimitOff_ProcessesCanShareTheCheapestHour()
    {
        List<PriceDataPoint> hours = FlatDay();
        hours[3].PriceDkkPerMwh = 100;
        List<Process> processes = new List<Process> { MakeProcess("A", 300, 1, 0, 24), MakeProcess("B", 300, 1, 0, 24) };

        Schedule schedule = Run(hours, processes);

        Assert.Equal(Day.AddHours(3), Find(schedule, "A").StartTime());
        Assert.Equal(Day.AddHours(3), Find(schedule, "B").StartTime());
    }

    [Fact]
    public void CapacityLimitOn_SecondProcessMovesToNextHour()
    {
        // limit 500 kW, A and B are 300 kW each so they cant share hour 3
        // hour 4 is second cheapest so B goes there
        List<PriceDataPoint> hours = FlatDay();
        hours[3].PriceDkkPerMwh = 100;
        hours[4].PriceDkkPerMwh = 200;
        List<Process> processes = new List<Process> { MakeProcess("A", 300, 1, 0, 24), MakeProcess("B", 300, 1, 0, 24) };
        CapacityLimit limit = new CapacityLimit { IsEnabled = true, MaxPowerKw = 500 };

        Schedule schedule = Run(hours, processes, limit);

        List<DateTime> starts = schedule.ScheduledProcesses.Select(sp => sp.StartTime()).ToList();
        Assert.Contains(Day.AddHours(3), starts);
        Assert.Contains(Day.AddHours(4), starts);
    }

    [Fact]
    public void CapacityLimitOn_ProcessBiggerThanLimit_IsInfeasible()
    {
        CapacityLimit limit = new CapacityLimit { IsEnabled = true, MaxPowerKw = 500 };

        Schedule schedule = Run(FlatDay(), new List<Process> { MakeProcess("A", 800, 1, 0, 24) }, limit);

        Assert.Equal(ScheduledProcessStatus.Infeasible, Find(schedule, "A").Status);
    }
    // ---------- Manual move (US12) ----------

    [Fact]
    public void MoveProcess_InsideWindow_MovesAndRecalculates()
    {
        // hour 10 is expensive so we move it there by hand
        List<PriceDataPoint> hours = FlatDay();
        hours[10].PriceDkkPerMwh = 1000;
        ScheduleService service = new ScheduleService(new FakePriceDataSource(hours));
        Schedule schedule = service.GenerateSchedule(
            new List<Process> { MakeProcess("A", 100, 1, 0, 24) }, Day, new Weighting(), new CapacityLimit());
        ScheduledProcess a = Find(schedule, "A");

        bool moved = service.MoveProcess(schedule, a, Day.AddHours(10));

        Assert.True(moved);
        Assert.Equal(Day.AddHours(10), a.StartTime());
        Assert.Equal(100, a.ExpectedCostDkk, 3);   // 100 kW * 1000 DKK/MWh / 1000 = 100 DKK
    }

    [Fact]
    public void MoveProcess_OutsideWindow_IsRejected()
    {
        // window 06-12, starting at 11 would end at 13
        ScheduleService service = new ScheduleService(new FakePriceDataSource(FlatDay()));
        Schedule schedule = service.GenerateSchedule(
            new List<Process> { MakeProcess("A", 100, 2, 6, 12) }, Day, new Weighting(), new CapacityLimit());
        ScheduledProcess a = Find(schedule, "A");
        DateTime oldStart = a.StartTime();

        bool moved = service.MoveProcess(schedule, a, Day.AddHours(11));

        Assert.False(moved);
        Assert.Equal(oldStart, a.StartTime());
    }
    // ---------- Validation (US9) and missing data (US10) ----------

    [Fact]
    public void Validate_LatestFinishBeforeEarliestStart_GivesError()
    {
        Process p = MakeProcess("A", 100, 2, 10, 8);

        List<string> errors = p.Validate();

        Assert.Single(errors);
        Assert.Contains("Latest finish", errors[0]);
    }

    [Fact]
    public void FindMissingHours_ListsHoursWithoutData()
    {
        // 6 of 24 hours missing (18-23), like in US10
        List<PriceDataPoint> hours = FlatDay().Take(18).ToList();
        ScheduleService service = new ScheduleService(new FakePriceDataSource(hours));

        List<DateTime> missing = service.FindMissingHours(Day);

        Assert.Equal(6, missing.Count);
        Assert.Equal(Day.AddHours(18), missing[0]);
    }
    // ---------- Run immediately (US15) ----------

    [Fact]
    public void RunImmediately_PlacesUrgentNowAndReplansTheRest()
    {
        // limit 150 kW, two 100 kW processes, hour 2 cheapest, hour 20 second
        // A gets 02 and B 20, then B runs now at 02 so A gets pushed to 20
        List<PriceDataPoint> hours = FlatDay();
        hours[2].PriceDkkPerMwh = 100;
        hours[20].PriceDkkPerMwh = 200;
        CapacityLimit limit = new CapacityLimit { IsEnabled = true, MaxPowerKw = 150 };
        ScheduleService service = new ScheduleService(new FakePriceDataSource(hours));
        Schedule schedule = service.GenerateSchedule(
            new List<Process> { MakeProcess("A", 100, 1, 0, 24), MakeProcess("B", 100, 1, 0, 24) },
            Day, new Weighting(), limit);
        schedule.Approve();

        service.RunImmediately(schedule, Find(schedule, "B"), Day.AddHours(2));

        Assert.Equal(Day.AddHours(2), Find(schedule, "B").StartTime());
        Assert.Equal(Day.AddHours(20), Find(schedule, "A").StartTime());
        Assert.Equal(ScheduleStatus.Proposed, schedule.Status);
    }
    // ---------- Savings test (KAN-12) ----------

    [Fact]
    public void SavingsTest_PriceOnly_NeverWorseThanRandom()
    {
        // with 100 % price weight the optimized cost is the lowest possible, so savings are never negative
        List<PriceDataPoint> hours = FlatDay();
        hours[3].PriceDkkPerMwh = 100;
        hours[15].PriceDkkPerMwh = 900;
        FakePriceDataSource data = new FakePriceDataSource(hours);
        SavingsTestService savings = new SavingsTestService(data, new ScheduleService(data));
        Weighting priceOnly = new Weighting { PriceWeight = 1, Co2Weight = 0 };

        SavingsTestResult result = savings.Run(
            new List<Process> { MakeProcess("A", 100, 2, 0, 24) }, Day, 1, 50, priceOnly);

        Assert.Equal(50, result.DkkPerMwh.Count);
        Assert.All(result.DkkPerMwh, s => Assert.True(s >= 0));
    }
}
