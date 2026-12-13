namespace PowerPlanner.Models;

// a process that has to run inside its time window (FR1)
public class Process
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";

    public double PowerDemandKw { get; set; }

    // whole hours
    public int DurationHours { get; set; }

    public DateTime EarliestStart { get; set; }

    public DateTime LatestFinish { get; set; }

    // can be split over hours that arent next to each other (FR15)
    public bool IsInterruptible { get; set; }

    public double EnergyDemandKwh()
    {
        return PowerDemandKw * DurationHours;
    }

    // slack = window - duration, 0 means it can only run one place
    public int SlackHours()
    {
        int windowHours = (int)(LatestFinish - EarliestStart).TotalHours;
        return windowHours - DurationHours;
    }

    // returns whats wrong with the input, empty list means its fine (US9)
    public List<string> Validate()
    {
        List<string> errors = new List<string>();
        if (Name.Trim() == "")
        {
            errors.Add("Name: enter a name.");
        }
        if (PowerDemandKw <= 0)
        {
            errors.Add("Power: must be more than 0 kW.");
        }
        if (DurationHours < 1)
        {
            errors.Add("Duration: must be at least 1 hour.");
        }
        if (LatestFinish <= EarliestStart)
        {
            errors.Add("Latest finish: must be after earliest start.");
        }
        return errors;
    }
}
