using PowerPlanner.Models;

namespace PowerPlanner.DataAccess;

// Where hourly price and CO2 data come from.
// The prototype reads a file (FilePriceDataSource). A full product could add an
// ApiPriceDataSource for Energi Data Service without changing ScheduleService (NFR11).
public interface IPriceDataSource
{
    // Returns the data points from 'from' (included) up to 'to' (not included), sorted by time.
    List<PriceDataPoint> GetData(DateTime from, DateTime to);
}
