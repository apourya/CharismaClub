export default function OperatorDashboard() {
  const [stats, setStats] = React.useState<any>(null);
  const [loading, setLoading] = React.useState(true);
  const [error, setError] = React.useState("");

  React.useEffect(() => {
    fetch("http://localhost:5178/api/dashboard/stats")
      .then(res => res.json())
      .then(data => setStats(data))
      .catch(() => setError("Failed to load dashboard stats."))
      .finally(() => setLoading(false));
  }, []);

  return (
    <main className="p-8">
      <h2 className="text-xl font-bold mb-4">Operator Dashboard</h2>
      {loading ? (
        <div className="text-gray-500">Loading dashboard...</div>
      ) : error ? (
        <div className="text-red-600">{error}</div>
      ) : stats ? (
        <div className="grid grid-cols-1 md:grid-cols-3 gap-4">
          <div className="border rounded shadow p-6 flex flex-col items-center bg-green-100 text-green-800">
            <div className="text-lg font-semibold mb-2">Active Services</div>
            <div className="text-3xl font-bold">{stats.activeServices}</div>
          </div>
          <div className="border rounded shadow p-6 flex flex-col items-center bg-red-100 text-red-800">
            <div className="text-lg font-semibold mb-2">Incidents Today</div>
            <div className="text-3xl font-bold">{stats.incidentsToday}</div>
          </div>
          <div className="border rounded shadow p-6 flex flex-col items-center bg-yellow-100 text-yellow-800">
            <div className="text-lg font-semibold mb-2">Pending Alerts</div>
            <div className="text-3xl font-bold">{stats.pendingAlerts}</div>
          </div>
        </div>
      ) : null}
      <div className="mt-8">
        <h3 className="font-semibold mb-2">Quick Actions</h3>
        <div className="flex gap-4">
          <button className="bg-blue-600 text-white px-4 py-2 rounded">View Incidents</button>
          <button className="bg-yellow-500 text-white px-4 py-2 rounded">Alerts</button>
        </div>
      </div>
    </main>
  );
}
}
}
