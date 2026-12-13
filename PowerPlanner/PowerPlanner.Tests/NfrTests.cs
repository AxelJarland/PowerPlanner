using Stopwatch = System.Diagnostics.Stopwatch;
using PowerPlanner.DataAccess;
using PowerPlanner.Models;
using PowerPlanner.Services;

namespace PowerPlanner.Tests;

// tests for the non-functional requirements (KAN-24)
public class NfrTests
{
    private static readonly DateTime Day = new DateTime(2026, 11, 1);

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

    // 24 hours with random price and co2
    private static List<PriceDataPoint> RandomDay(Random random)
    {
        List<PriceDataPoint> hours = new List<PriceDataPoint>();
        for (int h = 0; h < 24; h++)
        {
            hours.Add(new PriceDataPoint
            {
                Timestamp = Day.AddHours(h),
                PriceDkkPerMwh = random.Next(500, 3000),
                Co2GramsPerKwh = random.Next(20, 250)
            });
        }
        return hours;
    }

    // random process that always fits inside the day
    private static Process RandomProcess(Random random, int number)
    {
        int duration = random.Next(1, 7);
        int earliest = random.Next(0, 24 - duration + 1);
        int latest = random.Next(earliest + duration, 25);
        return new Process
        {
            Name = "P" + number,
            PowerDemandKw = random.Next(50, 1000),
            DurationHours = duration,
            EarliestStart = Day.AddHours(earliest),
            LatestFinish = Day.AddHours(latest),
            IsInterruptible = random.Next(0, 4) == 0
        };
    }

    private static List<Process> RandomProcesses(Random random, int count)
    {
        List<Process> processes = new List<Process>();
        for (int i = 0; i < count; i++)
        {
            processes.Add(RandomProcess(random, i));
        }
        return processes;
    }

    [Fact]
    public void Nfr4_SameInputGivesSameSchedule()
    {
        Random random = new Random(2);
        List<PriceDataPoint> hours = RandomDay(random);
        List<Process> processes = RandomProcesses(random, 20);
        ScheduleService service = new ScheduleService(new FakePriceDataSource(hours));

        Schedule first = service.GenerateSchedule(processes, Day, new Weighting(), new CapacityLimit());
        Schedule second = service.GenerateSchedule(processes, Day, new Weighting(), new CapacityLimit());

        for (int i = 0; i < first.ScheduledProcesses.Count; i++)
        {
            Assert.Equal(first.ScheduledProcesses[i].Process.Name, second.ScheduledProcesses[i].Process.Name);
            Assert.Equal(first.ScheduledProcesses[i].AssignedHours, second.ScheduledProcesses[i].AssignedHours);
        }
    }

    [Fact]
    public void Nfr5_NeverOutsideWindow_100Cases()
    {
        Random random = new Random(1);

        for (int test = 0; test < 100; test++)
        {
            List<PriceDataPoint> hours = RandomDay(random);
            List<Process> processes = RandomProcesses(random, random.Next(1, 11));
            CapacityLimit limit = new CapacityLimit { IsEnabled = random.Next(0, 2) == 0, MaxPowerKw = 2000 };
            ScheduleService service = new ScheduleService(new FakePriceDataSource(hours));

            Schedule schedule = service.GenerateSchedule(processes, Day, new Weighting(), limit);

            foreach (ScheduledProcess sp in schedule.ScheduledProcesses)
            {
                if (sp.Status == ScheduledProcessStatus.Infeasible)
                {
                    continue;
                }
                Assert.Equal(sp.Process.DurationHours, sp.AssignedHours.Count);
                Assert.All(sp.AssignedHours, h =>
                    Assert.True(h >= sp.Process.EarliestStart && h.AddHours(1) <= sp.Process.LatestFinish));
            }

            // with the limit on, no hour may use more than the limit
            if (limit.IsEnabled)
            {
                foreach (PriceDataPoint hour in hours)
                {
                    double used = schedule.ScheduledProcesses
                        .Where(sp => sp.AssignedHours.Contains(hour.Timestamp))
                        .Sum(sp => sp.Process.PowerDemandKw);
                    Assert.True(used <= limit.MaxPowerKw);
                }
            }
        }
    }

    [Fact]
    public void Nfr9_50ProcessesUnder5Seconds()
    {
        Random random = new Random(3);
        List<PriceDataPoint> hours = RandomDay(random);
        List<Process> processes = RandomProcesses(random, 50);
        ScheduleService service = new ScheduleService(new FakePriceDataSource(hours));
        CapacityLimit limit = new CapacityLimit { IsEnabled = true, MaxPowerKw = 5000 };

        Stopwatch watch = Stopwatch.StartNew();
        service.GenerateSchedule(processes, Day, new Weighting(), limit);
        watch.Stop();

        Assert.True(watch.ElapsedMilliseconds < 5000, "took " + watch.ElapsedMilliseconds + " ms");
    }

    [Fact]
    public void Nfr10_MoveUnder1Second()
    {
        Random random = new Random(4);
        List<PriceDataPoint> hours = RandomDay(random);
        ScheduleService service = new ScheduleService(new FakePriceDataSource(hours));
        Schedule schedule = service.GenerateSchedule(RandomProcesses(random, 50), Day, new Weighting(), new CapacityLimit());
        ScheduledProcess sp = schedule.ScheduledProcesses[0];

        Stopwatch watch = Stopwatch.StartNew();
        bool moved = service.MoveProcess(schedule, sp, sp.Process.EarliestStart);
        watch.Stop();

        Assert.True(moved);
        Assert.True(watch.ElapsedMilliseconds < 1000, "took " + watch.ElapsedMilliseconds + " ms");
    }
}