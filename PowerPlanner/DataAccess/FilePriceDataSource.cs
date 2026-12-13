using System.Globalization;
using PowerPlanner.Models;

namespace PowerPlanner.DataAccess;

// reads the csv once at start-up (FR2), format (NFR14):
// Timestamp,PriceDkkPerMwh,Co2GramsPerKwh
// 2026-11-01T00:00:00,1836.87,84.0
public class FilePriceDataSource : IPriceDataSource
{
    private readonly List<PriceDataPoint> dataPoints = new List<PriceDataPoint>();

    public FilePriceDataSource(string filePath)
    {
        string[] lines = File.ReadAllLines(filePath);

        // skip the header
        for (int i = 1; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line == "")
            {
                continue;
            }

            string[] parts = line.Split(',');

            PriceDataPoint point = new PriceDataPoint();
            point.Timestamp = DateTime.Parse(parts[0], CultureInfo.InvariantCulture);
            point.PriceDkkPerMwh = double.Parse(parts[1], CultureInfo.InvariantCulture);
            point.Co2GramsPerKwh = double.Parse(parts[2], CultureInfo.InvariantCulture);

            dataPoints.Add(point);
        }
    }

    public List<PriceDataPoint> GetData(DateTime from, DateTime to)
    {
        List<PriceDataPoint> result = new List<PriceDataPoint>();

        foreach (PriceDataPoint point in dataPoints)
        {
            if (point.Timestamp >= from && point.Timestamp < to)
            {
                result.Add(point);
            }
        }

        result.Sort((a, b) => a.Timestamp.CompareTo(b.Timestamp));
        return result;
    }
}
