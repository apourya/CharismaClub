using Microsoft.AspNetCore.Authentication.JwtBearer;
using Ocelot.DependencyInjection;
using Ocelot.Middleware;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseSerilog((ctx, lc) => lc.ReadFrom.Configuration(ctx.Configuration));
builder.Services.AddOcelot();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.Authority = builder.Configuration["Jwt:Authority"] ?? "https://auth.charisma.ir";
        options.Audience = builder.Configuration["Jwt:Audience"] ?? "api-gateway";
        options.RequireHttpsMetadata = true;
    });

var app = builder.Build();
app.UseSerilogRequestLogging();
app.UseAuthentication();
app.UseOcelot().Wait();
app.Run();
