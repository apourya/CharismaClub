using System.Collections.Generic;
using System.Threading.Tasks;
using Charisma.Common;

namespace CoreFlow.Tests
{
    public class TestAuditLogger : IAuditLogger
    {
        public List<AuditLogEntry> Entries { get; } = new();
        public Task WriteAsync(AuditLogEntry entry)
        {
            Entries.Add(entry);
            return Task.CompletedTask;
        }
    }
}
