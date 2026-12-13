namespace PowerPlanner.Models;

// max total kW per hour, can be turned off (FR19)
public class CapacityLimit
{
    public bool IsEnabled { get; set; } = false;

    public double MaxPowerKw { get; set; } = 0;
}
