namespace PowerPlanner.Models;

// price and co2 for one hour (NFR14)
public class PriceDataPoint
{
    // start of the hour, danish time
    public DateTime Timestamp { get; set; }

    public double PriceDkkPerMwh { get; set; }

    public double Co2GramsPerKwh { get; set; }
}
