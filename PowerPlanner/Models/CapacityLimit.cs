namespace PowerPlanner.Models;

// An optional limit on how much power all processes together may use in one hour.
// When it is turned off, every process is placed on its own, without looking at the others.
public class CapacityLimit
{
    public bool IsEnabled { get; set; } = false;

    // The most power, in kW, all processes together may use in the same hour.
    public double MaxPowerKw { get; set; } = 0;
}
