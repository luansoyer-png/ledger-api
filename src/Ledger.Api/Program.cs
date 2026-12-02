using System.Text.Json.Serialization;
using Ledger.Api.Data;
using Ledger.Api.Middleware;
using Ledger.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Ledger API",
        Version = "v1",
        Description = "Simulated financial ledger API demonstrating ACID transactions, optimistic concurrency, idempotency, reversals, and period statements."
    });
});

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Host=localhost;Port=5432;Database=ledger_db;Username=ledger_user;Password=ledger_dev_pass";

builder.Services.AddDbContext<LedgerDbContext>(options =>
    options.UseNpgsql(connectionString));

builder.Services.AddScoped<ILedgerService, LedgerService>();

var app = builder.Build();

app.UseMiddleware<GlobalExceptionMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "healthy", service = "ledger-api", timestampUtc = DateTime.UtcNow }));

app.Run();

public partial class Program { }
