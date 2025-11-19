using Charisma.Common.Extensions;
using Charisma.MemberService.Application.Members;
using Charisma.MemberService.Infrastructure.Projections;
using Elastic.Clients.Elasticsearch;
using Elastic.Transport;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace Charisma.MemberService.Infrastructure;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddMemberModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddCoreCommon();

        var connectionString = configuration.GetConnectionString("MemberDb");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            services.AddDbContext<MemberDbContext>(options => options.UseInMemoryDatabase("member-db"));
        }
        else
        {
            services.AddDbContext<MemberDbContext>(options => options.UseNpgsql(connectionString));
        }

        services.AddScoped<IMemberDocumentStorage, LocalMemberDocumentStorage>();
        services.AddSingleton<ITierEngine, DefaultTierEngine>();

        var projectionSection = configuration.GetSection("Projections:Members");
        services.Configure<MemberProjectionOptions>(projectionSection);
        var projectionOptions = projectionSection.Get<MemberProjectionOptions>() ?? new MemberProjectionOptions();

        if (projectionOptions.Enabled &&
            !string.IsNullOrWhiteSpace(projectionOptions.MongoConnectionString) &&
            !string.IsNullOrWhiteSpace(projectionOptions.ElasticUrl))
        {
            services.AddSingleton<IMongoClient>(_ => new MongoClient(projectionOptions.MongoConnectionString));
            services.AddSingleton(provider =>
            {
                var options = provider.GetRequiredService<IOptions<MemberProjectionOptions>>().Value;
                var client = provider.GetRequiredService<IMongoClient>();
                return client.GetDatabase(options.MongoDatabase).GetCollection<MemberSearchDocument>(options.MongoCollection);
            });

            services.AddSingleton(provider =>
            {
                var options = provider.GetRequiredService<IOptions<MemberProjectionOptions>>().Value;
                var settings = new ElasticsearchClientSettings(new Uri(options.ElasticUrl));
                return new ElasticsearchClient(settings);
            });

            services.AddSingleton<IMemberProjectionWriter, MemberProjectionWriter>();
        }
        else
        {
            services.AddSingleton<IMemberProjectionWriter, NullMemberProjectionWriter>();
        }

        return services;
    }
}

public interface IMemberDocumentStorage
{
    Task<string> SaveAsync(Guid memberId, string fileName, Stream stream, string contentType, CancellationToken cancellationToken);
    Task DeleteAsync(string storagePath, CancellationToken cancellationToken);
}

internal sealed class LocalMemberDocumentStorage : IMemberDocumentStorage
{
    private readonly IWebHostEnvironment _environment;

    public LocalMemberDocumentStorage(IWebHostEnvironment environment)
    {
        _environment = environment;
    }

    public async Task<string> SaveAsync(Guid memberId, string fileName, Stream stream, string contentType, CancellationToken cancellationToken)
    {
        var folder = Path.Combine(_environment.ContentRootPath, "member-docs", memberId.ToString("N"));
        Directory.CreateDirectory(folder);
        var extension = Path.GetExtension(fileName);
        var normalized = $"{Path.GetFileNameWithoutExtension(fileName)}-{Guid.NewGuid():N}{extension}";
        var path = Path.Combine(folder, normalized);
        await using var file = File.Create(path);
        await stream.CopyToAsync(file, cancellationToken);
        return Path.GetRelativePath(_environment.ContentRootPath, path).Replace("\\", "/");
    }

    public Task DeleteAsync(string storagePath, CancellationToken cancellationToken)
    {
        var path = Path.Combine(_environment.ContentRootPath, storagePath);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }
}

