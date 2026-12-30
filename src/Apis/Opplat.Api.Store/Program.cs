using Opplat.Application.DependencyInjection;
using Opplat.Api.Store.Endpoints;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpplatApplication();
builder.Services.AddStoreRateLimiting();

var app = builder.Build();

app.UseRateLimiter();
app.MapStoreEndpoints();

app.Run();
