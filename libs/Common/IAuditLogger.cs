using System.Threading.Tasks;

namespace Charisma.Common
{
    public interface IAuditLogger
    {
        Task WriteAsync(AuditLogEntry entry);
    }
}
