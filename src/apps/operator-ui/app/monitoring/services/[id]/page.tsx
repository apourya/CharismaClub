export default function ServiceDetailPage({ params }: { params: { id: string } }) {
  // Simulate fetching service details
  const serviceDetails: Record<string, { name: string; status: string; metrics: { uptime: string; errors: number } }> = {
    identity: {
      name: 'Identity Service',
      status: 'Healthy',
      metrics: { uptime: '99.99%', errors: 0 },
    },
    member: {
      name: 'Member Service',
      status: 'Healthy',
      metrics: { uptime: '99.95%', errors: 1 },
    },
    ledger: {
      name: 'Token Ledger Service',
      status: 'Degraded',
      metrics: { uptime: '97.50%', errors: 5 },
    },
  };

  const details = serviceDetails[params.id] || {
    name: params.id,
    status: 'Unknown',
    metrics: { uptime: 'N/A', errors: 0 },
  };

  return (
    <main className="p-8">
      <h2 className="text-xl font-bold">{details.name}</h2>
      <div className="mt-2">
        <span className={`px-2 py-1 rounded text-xs ${details.status === 'Healthy' ? 'bg-green-200 text-green-800' : details.status === 'Degraded' ? 'bg-yellow-200 text-yellow-800' : 'bg-gray-200 text-gray-800'}`}>{details.status}</span>
      </div>
      <div className="mt-4">
        <h3 className="font-semibold">Metrics</h3>
        <ul className="list-disc ml-6">
          <li>Uptime: {details.metrics.uptime}</li>
          <li>Errors: {details.metrics.errors}</li>
        </ul>
      </div>
    </main>
  );
}
