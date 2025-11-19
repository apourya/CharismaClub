using System.Text.Json;
using Charisma.Common;
using Charisma.NotificationService.Infrastructure;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.NotificationService.Application.Notifications;

public sealed record UpsertTemplateCommand(
    string Name,
    string Locale,
    string Channel,
    string Subject,
    string Body,
    string IdempotencyKey) : IRequest<Result<TemplateDto>>;

public sealed record DeleteTemplateCommand(
    string Name,
    string Locale,
    string IdempotencyKey) : IRequest<Result>;

public sealed record SendNotificationCommand(
    Guid MemberId,
    string TemplateName,
    string Locale,
    string Channel,
    IReadOnlyDictionary<string, string> Tokens,
    string IdempotencyKey) : IRequest<Result<NotificationDto>>;

public sealed record MarkNotificationReadCommand(
    Guid NotificationId,
    string IdempotencyKey) : IRequest<Result<NotificationDto>>;

public sealed record MarkNotificationUnreadCommand(
    Guid NotificationId,
    string IdempotencyKey) : IRequest<Result<NotificationDto>>;

public sealed record SubscribeChannelCommand(
    Guid MemberId,
    string Channel,
    bool Enabled,
    string IdempotencyKey) : IRequest<Result>;

public sealed record TemplateDto(
    Guid TemplateId,
    string Name,
    string Locale,
    string Channel,
    string Subject,
    string Body,
    DateTimeOffset UpdatedAt);

public sealed record NotificationDto(
    Guid NotificationId,
    Guid MemberId,
    string Channel,
    string TemplateName,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? SentAt,
    DateTimeOffset? ReadAt);

// Removed: now using shared NotificationSentEvent and NotificationReadEvent from Charisma.Contracts.SharedDtosAndEvents

public sealed class UpsertTemplateHandler : IRequestHandler<UpsertTemplateCommand, Result<TemplateDto>>
{
    private readonly NotificationDbContext _dbContext;
    private readonly IHasher _hasher;

    public UpsertTemplateHandler(NotificationDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<TemplateDto>> Handle(UpsertTemplateCommand request, CancellationToken cancellationToken)
    {
        var hash = _hasher.ComputeHash($"{request.Name}:{request.Locale}:{request.Channel}:{request.Subject}:{request.IdempotencyKey}:template");
        var existingIdempotent = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "notifications_template",
            cancellationToken);

        if (existingIdempotent is not null)
        {
            if (existingIdempotent.Hash != hash)
            {
                return Result<TemplateDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(existingIdempotent.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<TemplateDto>(existingIdempotent.ResponsePayload);
                if (dto is not null)
                {
                    return Result<TemplateDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "notifications_template",
                Hash = hash
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var template = await _dbContext.Templates.FirstOrDefaultAsync(
            x => x.Name == request.Name && x.Locale == request.Locale,
            cancellationToken);

        if (template is null)
        {
            template = new TemplateModel
            {
                Id = Guid.NewGuid(),
                Name = request.Name,
                Locale = request.Locale,
                Channel = request.Channel,
                Subject = request.Subject,
                Body = request.Body
            };
            await _dbContext.Templates.AddAsync(template, cancellationToken);
        }
        else
        {
            template.Channel = request.Channel;
            template.Subject = request.Subject;
            template.Body = request.Body;
            template.UpdatedAt = DateTimeOffset.UtcNow;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        var dtoResult = new TemplateDto(
            template.Id,
            template.Name,
            template.Locale,
            template.Channel,
            template.Subject,
            template.Body,
            template.UpdatedAt ?? template.CreatedAt);

        var record = await _dbContext.IdempotencyRecords.FirstAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "notifications_template",
            cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dtoResult);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<TemplateDto>.Success(dtoResult);
    }
}

public sealed class DeleteTemplateHandler : IRequestHandler<DeleteTemplateCommand, Result>
{
    private readonly NotificationDbContext _dbContext;
    private readonly IHasher _hasher;

    public DeleteTemplateHandler(NotificationDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result> Handle(DeleteTemplateCommand request, CancellationToken cancellationToken)
    {
        var hash = _hasher.ComputeHash($"{request.Name}:{request.Locale}:{request.IdempotencyKey}:template:delete");
        var existing = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "notifications_template_delete",
            cancellationToken);

        if (existing is not null)
        {
            if (existing.Hash != hash)
            {
                return Result.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(existing.ResponsePayload))
            {
                return Result.Success();
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "notifications_template_delete",
                Hash = hash
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var template = await _dbContext.Templates.FirstOrDefaultAsync(
            x => x.Name == request.Name && x.Locale == request.Locale,
            cancellationToken);
        if (template is null)
        {
            return Result.Failure(Error.NotFound("Template not found"));
        }

        _dbContext.Templates.Remove(template);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var record = await _dbContext.IdempotencyRecords.FirstAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "notifications_template_delete",
            cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = "{}";
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}

public sealed class SendNotificationHandler : IRequestHandler<SendNotificationCommand, Result<NotificationDto>>
{
    private readonly NotificationDbContext _dbContext;
    private readonly IHasher _hasher;

    public SendNotificationHandler(NotificationDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<NotificationDto>> Handle(SendNotificationCommand request, CancellationToken cancellationToken)
    {
        var hash = _hasher.ComputeHash($"{request.MemberId}:{request.TemplateName}:{request.Locale}:{request.Channel}:{request.IdempotencyKey}:send");
        var existingIdempotent = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "notifications_send",
            cancellationToken);

        if (existingIdempotent is not null)
        {
            if (existingIdempotent.Hash != hash)
            {
                return Result<NotificationDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(existingIdempotent.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<NotificationDto>(existingIdempotent.ResponsePayload);
                if (dto is not null)
                {
                    return Result<NotificationDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "notifications_send",
                Hash = hash
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var template = await _dbContext.Templates.FirstOrDefaultAsync(
            x => x.Name == request.TemplateName && x.Locale == request.Locale,
            cancellationToken);
        if (template is null)
        {
            return Result<NotificationDto>.Failure(Error.NotFound("Template not found"));
        }

        var preference = await _dbContext.Preferences.FirstOrDefaultAsync(
            x => x.MemberId == request.MemberId && x.Channel == request.Channel,
            cancellationToken);
        if (preference is { IsEnabled: false })
        {
            return Result<NotificationDto>.Failure(Error.Validation("Channel disabled by recipient"));
        }

        var notification = new NotificationModel
        {
            Id = Guid.NewGuid(),
            MemberId = request.MemberId,
            Channel = request.Channel,
            TemplateName = template.Name,
            Payload = JsonSerializer.Serialize(request.Tokens),
            Status = "SENT",
            CreatedAt = DateTimeOffset.UtcNow,
            SentAt = DateTimeOffset.UtcNow
        };

        await _dbContext.Notifications.AddAsync(notification, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var dtoResult = new NotificationDto(
            notification.Id,
            notification.MemberId,
            notification.Channel,
            notification.TemplateName,
            notification.Status,
            notification.CreatedAt,
            notification.SentAt,
            null);

        var record = await _dbContext.IdempotencyRecords.FirstAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "notifications_send",
            cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dtoResult);

        _dbContext.OutboxMessages.Add(new OutboxMessageModel
        {
            Id = Guid.NewGuid(),
            Topic = "notifications.sent",
            EventType = nameof(NotificationSentEvent),
            Payload = JsonSerializer.Serialize(new NotificationSentEvent(
                notification.Id,
                notification.MemberId,
                notification.Channel,
                notification.TemplateName,
                notification.SentAt!.Value)),
            OccurredAt = notification.SentAt!.Value,
            SchemaVersion = "1.0.0"
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
        return Result<NotificationDto>.Success(dtoResult);
    }
}

public sealed class MarkNotificationReadHandler : IRequestHandler<MarkNotificationReadCommand, Result<NotificationDto>>
{
    private readonly NotificationDbContext _dbContext;
    private readonly IHasher _hasher;

    public MarkNotificationReadHandler(NotificationDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<NotificationDto>> Handle(MarkNotificationReadCommand request, CancellationToken cancellationToken)
    {
        var hash = _hasher.ComputeHash($"{request.NotificationId}:{request.IdempotencyKey}:read");
        var idempotency = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "notifications_read",
            cancellationToken);

        if (idempotency is not null)
        {
            if (idempotency.Hash != hash)
            {
                return Result<NotificationDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(idempotency.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<NotificationDto>(idempotency.ResponsePayload);
                if (dto is not null)
                {
                    return Result<NotificationDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "notifications_read",
                Hash = hash
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var notification = await _dbContext.Notifications.FirstOrDefaultAsync(
            x => x.Id == request.NotificationId,
            cancellationToken);
        if (notification is null)
        {
            return Result<NotificationDto>.Failure(Error.NotFound("Notification not found"));
        }

        if (notification.ReadAt is not null)
        {
            return Result<NotificationDto>.Success(new NotificationDto(
                notification.Id,
                notification.MemberId,
                notification.Channel,
                notification.TemplateName,
                notification.Status,
                notification.CreatedAt,
                notification.SentAt,
                notification.ReadAt));
        }

        notification.ReadAt = DateTimeOffset.UtcNow;
        await _dbContext.SaveChangesAsync(cancellationToken);

        var dtoResult = new NotificationDto(
            notification.Id,
            notification.MemberId,
            notification.Channel,
            notification.TemplateName,
            notification.Status,
            notification.CreatedAt,
            notification.SentAt,
            notification.ReadAt);

        var record = await _dbContext.IdempotencyRecords.FirstAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "notifications_read",
            cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dtoResult);

        _dbContext.OutboxMessages.Add(new OutboxMessageModel
        {
            Id = Guid.NewGuid(),
            Topic = "notifications.read",
            EventType = nameof(NotificationReadEvent),
            Payload = JsonSerializer.Serialize(new NotificationReadEvent(
                notification.Id,
                notification.MemberId,
                notification.ReadAt!.Value)),
            OccurredAt = notification.ReadAt!.Value,
            SchemaVersion = "1.0.0"
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
        return Result<NotificationDto>.Success(dtoResult);
    }
}

public sealed class MarkNotificationUnreadHandler : IRequestHandler<MarkNotificationUnreadCommand, Result<NotificationDto>>
{
    private readonly NotificationDbContext _dbContext;
    private readonly IHasher _hasher;

    public MarkNotificationUnreadHandler(NotificationDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<NotificationDto>> Handle(MarkNotificationUnreadCommand request, CancellationToken cancellationToken)
    {
        var hash = _hasher.ComputeHash($"{request.NotificationId}:{request.IdempotencyKey}:unread");
        var idempotency = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "notifications_unread",
            cancellationToken);

        if (idempotency is not null)
        {
            if (idempotency.Hash != hash)
            {
                return Result<NotificationDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(idempotency.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<NotificationDto>(idempotency.ResponsePayload);
                if (dto is not null)
                {
                    return Result<NotificationDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "notifications_unread",
                Hash = hash
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var notification = await _dbContext.Notifications.FirstOrDefaultAsync(
            x => x.Id == request.NotificationId,
            cancellationToken);
        if (notification is null)
        {
            return Result<NotificationDto>.Failure(Error.NotFound("Notification not found"));
        }

        notification.ReadAt = null;
        await _dbContext.SaveChangesAsync(cancellationToken);

        var dtoResult = new NotificationDto(
            notification.Id,
            notification.MemberId,
            notification.Channel,
            notification.TemplateName,
            notification.Status,
            notification.CreatedAt,
            notification.SentAt,
            notification.ReadAt);

        var record = await _dbContext.IdempotencyRecords.FirstAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "notifications_unread",
            cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dtoResult);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<NotificationDto>.Success(dtoResult);
    }
}

public sealed class SubscribeChannelHandler : IRequestHandler<SubscribeChannelCommand, Result>
{
    private readonly NotificationDbContext _dbContext;
    private readonly IHasher _hasher;

    public SubscribeChannelHandler(NotificationDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result> Handle(SubscribeChannelCommand request, CancellationToken cancellationToken)
    {
        var hash = _hasher.ComputeHash($"{request.MemberId}:{request.Channel}:{request.Enabled}:{request.IdempotencyKey}:pref");
        var idempotency = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "notifications_pref",
            cancellationToken);

        if (idempotency is not null)
        {
            if (idempotency.Hash != hash)
            {
                return Result.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(idempotency.ResponsePayload))
            {
                return Result.Success();
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "notifications_pref",
                Hash = hash
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var preference = await _dbContext.Preferences.FirstOrDefaultAsync(
            x => x.MemberId == request.MemberId && x.Channel == request.Channel,
            cancellationToken);

        if (preference is null)
        {
            preference = new PreferenceModel
            {
                Id = Guid.NewGuid(),
                MemberId = request.MemberId,
                Channel = request.Channel,
                IsEnabled = request.Enabled,
                UpdatedAt = DateTimeOffset.UtcNow
            };
            await _dbContext.Preferences.AddAsync(preference, cancellationToken);
        }
        else
        {
            preference.IsEnabled = request.Enabled;
            preference.UpdatedAt = DateTimeOffset.UtcNow;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        var record = await _dbContext.IdempotencyRecords.FirstAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "notifications_pref",
            cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = "{}";
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}


