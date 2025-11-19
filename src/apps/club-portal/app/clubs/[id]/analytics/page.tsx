import { useState, useEffect } from "react";

export default function ClubAnalyticsDashboard({ params }: { params: { id: string } }) {
  const [analytics, setAnalytics] = useState<any>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");

  useEffect(() => {
    // Simulate cross-service analytics: fetch club metrics and dashboard stats
    Promise.all([
      fetch(`http://localhost:5150/api/clubs/${params.id}/metrics`).then(res => res.json()),
      fetch("http://localhost:5178/api/dashboard/stats").then(res => res.json())
    ])
      .then(([metrics, stats]) => {
        setAnalytics({
          ...metrics,
          activeServices: stats.activeServices,
          incidentsToday: stats.incidentsToday,
          pendingAlerts: stats.pendingAlerts
        });
      })
      .catch(() => setError("Failed to load analytics."))
      .finally(() => setLoading(false));
  }, [params.id]);

  return (
    <main className="p-8">
      <h2 className="text-xl font-bold mb-4">Club Analytics Dashboard</h2>
      {loading ? <p>Loading...</p> : error ? <p className="text-red-600">{error}</p> : analytics ? (
        <div className="grid grid-cols-1 md:grid-cols-2 gap-6">
          <div className="bg-white border rounded shadow p-6">
            <h3 className="font-semibold mb-2">Club Metrics</h3>
            <ul className="space-y-2">
              <li><span className="font-semibold">Total Members:</span> {analytics.totalMembers}</li>
              <li><span className="font-semibold">Total Points:</span> {analytics.totalPoints}</li>
              <li><span className="font-semibold">Rewards Redeemed:</span> {analytics.rewardsRedeemed}</li>
            </ul>
          </div>
          <div className="bg-white border rounded shadow p-6">
            <h3 className="font-semibold mb-2">System Stats</h3>
            <ul className="space-y-2">
              <li><span className="font-semibold">Active Services:</span> {analytics.activeServices}</li>
              <li><span className="font-semibold">Incidents Today:</span> {analytics.incidentsToday}</li>
              <li><span className="font-semibold">Pending Alerts:</span> {analytics.pendingAlerts}</li>
            </ul>
          </div>
        </div>
      ) : null}
    </main>
  );
}
