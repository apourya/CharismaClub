using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Elastic.Clients.Elasticsearch;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace Charisma.MemberService.Infrastructure.Projections;

public interface IMemberProjectionWriter
{
    Task UpsertAsync(MemberModel member, IEnumerable<MemberAttributeModel> attributes, IEnumerable<MemberPreferenceModel> preferences, CancellationToken cancellationToken);
    Task DeleteAsync(Guid memberId, CancellationToken cancellationToken);
}

internal sealed class MemberProjectionWriter : IMemberProjectionWriter
{
    private readonly IMongoCollection<MemberSearchDocument> _mongoCollection;
    private readonly ElasticsearchClient _elasticClient;
    private readonly MemberProjectionOptions _options;
    private readonly ILogger<MemberProjectionWriter> _logger;

    public MemberProjectionWriter(
        IMongoCollection<MemberSearchDocument> mongoCollection,
        ElasticsearchClient elasticClient,
        IOptions<MemberProjectionOptions> options,
        ILogger<MemberProjectionWriter> logger)
    {
        _mongoCollection = mongoCollection;
        _elasticClient = elasticClient;
        _options = options.Value;
        _logger = logger;
    }

    public async Task UpsertAsync(MemberModel member, IEnumerable<MemberAttributeModel> attributes, IEnumerable<MemberPreferenceModel> preferences, CancellationToken cancellationToken)
    {
        if (!_options.Enabled)
        {
            return;
        }

        var document = MemberSearchDocument.From(member, attributes, preferences);

        await _mongoCollection.ReplaceOneAsync(
            x => x.MemberId == member.Id,
            document,
            new ReplaceOptions { IsUpsert = true },
            cancellationToken);

        var response = await _elasticClient.IndexAsync(document, idx => idx
            .Index(_options.ElasticIndex)
            .Id(member.Id.ToString()), cancellationToken);

        if (!response.IsValidResponse)
        {
            _logger.LogWarning("Failed to index member {MemberId} in Elasticsearch: {Reason}", member.Id, response.DebugInformation);
        }
    }

    public async Task DeleteAsync(Guid memberId, CancellationToken cancellationToken)
    {
        if (!_options.Enabled)
        {
            return;
        }

        await _mongoCollection.DeleteOneAsync(x => x.MemberId == memberId, cancellationToken);
        await _elasticClient.DeleteAsync<MemberSearchDocument>(memberId.ToString(), d => d.Index(_options.ElasticIndex), cancellationToken);
    }
}

internal sealed class NullMemberProjectionWriter : IMemberProjectionWriter
{
    public Task UpsertAsync(MemberModel member, IEnumerable<MemberAttributeModel> attributes, IEnumerable<MemberPreferenceModel> preferences, CancellationToken cancellationToken)
        => Task.CompletedTask;

    public Task DeleteAsync(Guid memberId, CancellationToken cancellationToken)
        => Task.CompletedTask;
}

public sealed record MemberProjectionOptions
{
    public bool Enabled { get; init; }
    public string MongoConnectionString { get; init; } = string.Empty;
    public string MongoDatabase { get; init; } = "charisma";
    public string MongoCollection { get; init; } = "members";
    public string ElasticUrl { get; init; } = "http://localhost:9200";
    public string ElasticIndex { get; init; } = "members";
}

public sealed class MemberSearchDocument
{
    [BsonId]
    public Guid MemberId { get; init; }
    public string Email { get; init; } = string.Empty;
    public string FullName { get; init; } = string.Empty;
    public string Tier { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public DateTimeOffset CreatedAt { get; init; }
    public string Locale { get; init; } = "en-US";
    public Guid? IdentityUserId { get; init; }
    public Guid? WalletAccountId { get; init; }
    public Dictionary<string, string> Attributes { get; init; } = new();
    public Dictionary<string, string> Preferences { get; init; } = new();

    public static MemberSearchDocument From(
        MemberModel member,
        IEnumerable<MemberAttributeModel> attributes,
        IEnumerable<MemberPreferenceModel> preferences)
    {
        return new MemberSearchDocument
        {
            MemberId = member.Id,
            Email = member.Email,
            FullName = $"{member.FirstName} {member.LastName}".Trim(),
            Tier = member.Tier,
            Status = member.Status,
            CreatedAt = member.CreatedAt,
            Locale = member.Locale,
            IdentityUserId = member.IdentityUserId,
            WalletAccountId = member.WalletAccountId,
            Attributes = attributes.ToDictionary(x => x.Key, x => x.Value),
            Preferences = preferences.ToDictionary(x => x.Key, x => x.Value)
        };
    }
}


