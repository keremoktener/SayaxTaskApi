using SayaxTaskApi;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.AllowAnyOrigin()
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});
var app = builder.Build();
app.UseCors();

static (BillingCalculator BillingCalculator, List<Meter> meters, List<Consumption> cons) Boot(string? path)
{
    var xlPath = string.IsNullOrWhiteSpace(path) ? "Sayax_Task_Veri.xlsx" : path;
    var loader = new ExcelLoader(xlPath);
    var (meters, consumptions, hourlyPtf, book) = loader.LoadAll();
    var calc = new BillingCalculator(hourlyPtf, book);
    return (calc, meters, consumptions);
}

app.MapGet("/api/invoices", (string? path) =>
{
    var (calc, meters, cons) = Boot(path);
    var results = new List<object>();
    foreach (var m in meters)
    {
        try
        {
            results.Add(calc.Calculate(m, cons));
        }
        catch (Exception ex)
        {
            results.Add(new { meter = m.MeterNo, error = ex.Message });
        }
    }

    return Results.Ok(results);
});

app.MapGet("/api/municipalities", (string? path) =>
{
    var (calc, meters, cons) = Boot(path);
    var list = new List<InvoiceBreakdown>();
    foreach (var m in meters)
    {
        try
        {
            list.Add(calc.Calculate(m, cons));
        }
        catch
        {
        }
    }

    var grouped = list
        .GroupBy(x => x.Municipality)
        .Select(g => new MunicipalityTotal { Municipality = g.Key, TotalBtv = g.Sum(x => x.Btv) })
        .OrderBy(x => x.Municipality)
        .ToList();

    return Results.Ok(grouped);
});

app.Run();