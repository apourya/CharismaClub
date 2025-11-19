var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseSerilogRequestLogging();
app.UseMiddleware<Charisma.Common.ExceptionHandlingMiddleware>();
app.UseHttpsRedirection();

// In-memory dashboard stats
app.MapGet("/api/dashboard/stats", () => new {
    activeServices = 12,
    incidentsToday = 1,
    pendingAlerts = 3
});

app.Run();
