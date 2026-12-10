namespace PowerPlanner.Models;

// How much the schedule should care about price versus CO2.
// The two weights should add up to 1. Default is 50/50 (FR4).
public class Weighting
{
    public double PriceWeight { get; set; } = 0.5;
    public double Co2Weight { get; set; } = 0.5;
}
