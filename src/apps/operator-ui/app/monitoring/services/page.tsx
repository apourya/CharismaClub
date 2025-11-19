export default function ServicesPage() {
  const [services, setServices] = React.useState<any[]>([]);
  const [loading, setLoading] = React.useState(true);
  const [error, setError] = React.useState("");

  React.useEffect(() => {
    // TODO: Replace with real backend call
    setTimeout(() => {
      setServices([
        { id: 'identity', name: 'Identity Service', status: 'Healthy' },
        { id: 'member', name: 'Member Service', status: 'Healthy' },
        { id: 'ledger', name: 'Token Ledger Service', status: 'Degraded' },
      ]);
      setLoading(false);
    }, 500);
  }, []);

  return (
    <main className="p-8">
      <h2 className="text-xl font-bold">Services</h2>
      {loading ? <p>Loading...</p> : error ? <p className="text-red-600">{error}</p> : (
        <div className="mt-4 grid gap-4">
          {services.map(service => (
            <div key={service.id} className="border rounded p-4">
              <span className="font-semibold">{service.name}</span>
              <span className={`ml-2 px-2 py-1 rounded text-xs ${service.status === 'Healthy' ? 'bg-green-200 text-green-800' : 'bg-yellow-200 text-yellow-800'}`}>{service.status}</span>
            </div>
          ))}
        </div>
      )}
    </main>
  );
}
}
