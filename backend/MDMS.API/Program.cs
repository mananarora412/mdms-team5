using MDMS.API.Middleware;
using MDMS.Infrastructure;
using MDMS.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddOpenApi();

var app = builder.Build();

if (args.Contains("--seed", StringComparer.OrdinalIgnoreCase))
{
    if (app.Environment.IsProduction())
    {
        Console.Error.WriteLine("Refusing to run development seed data in Production environment.");
        return;
    }

    using var scope = app.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
    var inserted = await MdmsDbSeeder.SeedAsync(dbContext);
    Console.WriteLine(inserted
        ? "MDMS Phase 1 sample data inserted successfully."
        : "MDMS demo data already exists. No rows were inserted.");
    return;
}

if (args.Contains("--verify-seed", StringComparer.OrdinalIgnoreCase))
{
    using var scope = app.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
    var result = await MdmsSeedValidator.ValidateAsync(dbContext);
    foreach (var line in result.SummaryLines)
    {
        Console.WriteLine(line);
    }

    if (!result.Passed)
    {
        foreach (var failure in result.Failures)
        {
            Console.Error.WriteLine($"FAIL: {failure}");
        }
        Environment.ExitCode = 1;
    }
    else
    {
        Console.WriteLine("MDMS Phase 1 seed validation PASSED.");
    }
    return;
}

app.UseMiddleware<ExceptionHandlingMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.UseAuthorization();
app.MapControllers();

app.Run();
