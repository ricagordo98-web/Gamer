using Microsoft.AspNetCore.StaticFiles;
using Gamer.Api.Data;
using Gamer.Api.Features.Auth;
using Gamer.Api.Features.Cart;
using Gamer.Api.Features.Deals;
using Gamer.Api.Features.Deals.Bundles;
using Gamer.Api.Features.Friends;
using Gamer.Api.Features.Games;
using Gamer.Api.Features.Import;
using Gamer.Api.Features.Library;
using Gamer.Api.Features.Platforms;
using Gamer.Api.Features.Sagas;
using Gamer.Api.Features.Suggestions;
using Gamer.Api.Features.Stats;
using Gamer.Api.Features.Steam;
using Gamer.Api.Features.Stores;
using Gamer.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory,
});

builder.Services.AddGamerData(builder.Configuration);
builder.Services.AddGamerFeatures();
builder.Services.AddPriceRefresh(builder.Configuration);
builder.Services.AddGamerAuthentication(builder.Configuration);
builder.Services.AddProblemDetails();
builder.Services.AddCors(cors => cors.AddDefaultPolicy(policy => policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));

WebApplication app = builder.Build();

await using (AsyncServiceScope scope = app.Services.CreateAsyncScope())
{
    GamerDbContext startupDb = scope.ServiceProvider.GetRequiredService<GamerDbContext>();
    await startupDb.Database.MigrateAsync();
    await LibraryMaintenance.TidyAsync(startupDb, CancellationToken.None);
    await SagaSeeder.SeedAsync(startupDb, CancellationToken.None);
}

app.UseExceptionHandler();
app.UseCors();
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions { ContentTypeProvider = CreateContentTypeProvider() });
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapGet("/health", () => Results.Ok());
app.MapAuthEndpoints();
app.MapPlatformEndpoints();
app.MapGameEndpoints();
app.MapImportEndpoints();
app.MapStoreEndpoints();
app.MapSteamEndpoints();
app.MapStatsEndpoints();
app.MapFriendsEndpoints();
app.MapSagaEndpoints();
app.MapSuggestionEndpoints();
app.MapLibraryEndpoints();
app.MapDealEndpoints();
app.MapPromotionEndpoints();
app.MapCatalogEndpoints();
app.MapBundleEndpoints();
app.MapCartEndpoints();
app.MapFallbackToFile("index.html");

await app.RunAsync();

static FileExtensionContentTypeProvider CreateContentTypeProvider()
{
    FileExtensionContentTypeProvider provider = new();
    provider.Mappings[".dat"] = "application/octet-stream";
    return provider;
}

public partial class Program;

