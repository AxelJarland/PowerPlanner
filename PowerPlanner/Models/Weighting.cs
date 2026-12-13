namespace PowerPlanner.Models;

// price vs co2, should add up to 1, default 50/50 (FR4)
public class Weighting
{
    public double PriceWeight { get; set; } = 0.5;
    public double Co2Weight { get; set; } = 0.5;
}
