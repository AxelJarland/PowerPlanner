using PowerPlanner.Models;

namespace PowerPlanner.DataAccess;

// the file can be swapped for an api later without changing ScheduleService (NFR11)
public interface IPriceDataSource
{
    // from is included, to is not
    List<PriceDataPoint> GetData(DateTime from, DateTime to);
}
