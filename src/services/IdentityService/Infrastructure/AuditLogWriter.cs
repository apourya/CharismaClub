
using Charisma.Common;
using System.Threading.Tasks;

namespace Charisma.IdentityService.Infrastructure;

public class AuditLogWriter : IAuditLogger
{
    public Task WriteAsync(AuditLogEntry entry)
    {
        // TODO: Persist to append-only store (e.g., DB, S3)
        return Task.CompletedTask;
    }
}
