namespace PowerPlanner.Models;

// Electricity price and CO2 intensity for one hour (NFR14).
public class PriceDataPoint
{
    // Start of the hour, in Danish local time.
    public DateTime Timestamp { get; set; }

    // Electricity price in DKK per MWh.
    public double PriceDkkPerMwh { get; set; }

    // CO2 intensity of the grid in grams CO2e per kWh.
    public double Co2GramsPerKwh { get; set; }
}
