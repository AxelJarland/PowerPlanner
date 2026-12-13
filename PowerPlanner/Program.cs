using PowerPlanner.Components;
using PowerPlanner.DataAccess;
using PowerPlanner.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// price and CO2 data, read once at start-up
string dataFile = Path.Combine(builder.Environment.ContentRootPath, "Data", "prices-dk1-2026-11.csv");
builder.Services.AddSingleton<IPriceDataSource>(new FilePriceDataSource(dataFile));

// processes, schedules and settings are saved as JSON in the Storage folder
string storageFolder = Path.Combine(builder.Environment.ContentRootPath, "Storage");
builder.Services.AddSingleton<IStorage>(new JsonStorage(storageFolder));

builder.Services.AddSingleton<ScheduleService>();
builder.Services.AddSingleton<SavingsTestService>();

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