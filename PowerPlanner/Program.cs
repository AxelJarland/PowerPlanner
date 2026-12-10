using PowerPlanner.Components;
using PowerPlanner.DataAccess;
using PowerPlanner.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// ---------------- PowerPlanner services ----------------

// Price and CO2 data: read once from the CSV file at start-up (FR2).
// Replace test-prices.csv with Christoffer's real dataset when it is ready (KAN-2).
string dataFile = Path.Combine(builder.Environment.ContentRootPath, "Data", "test-prices.csv");
builder.Services.AddSingleton<IPriceDataSource>(new FilePriceDataSource(dataFile));

// Processes, schedules and weighting are stored as JSON files in the Storage folder (NFR6).
string storageFolder = Path.Combine(builder.Environment.ContentRootPath, "Storage");
builder.Services.AddSingleton<IStorage>(new JsonStorage(storageFolder));

// The scheduling logic. It gets IPriceDataSource through its constructor.
builder.Services.AddSingleton<ScheduleService>();

// --------------------------------------------------------

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();