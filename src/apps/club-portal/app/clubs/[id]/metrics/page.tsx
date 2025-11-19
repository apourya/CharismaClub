import React from "react";

export default function ClubMetricsPage({ params }: { params: { id: string } }) {
  const [metrics, setMetrics] = React.useState<any>(null);
  const [loading, setLoading] = React.useState(true);
  const [error, setError] = React.useState("");

  React.useEffect(() => {
    fetch(`http://localhost:5150/api/clubs/${params.id}/metrics`)
      .then(res => {
        if (!res.ok) throw new Error("Failed to fetch metrics");
        return res.json();
      })
      .then(data => setMetrics(data))
      .catch(() => setError("Failed to load metrics."))
      .finally(() => setLoading(false));
  }, [params.id]);

  return (
    <main className="p-8">
      <h2 className="text-xl font-bold mb-4">Club Metrics</h2>
      {loading ? <p>Loading...</p> : error ? <p className="text-red-600">{error}</p> : metrics ? (
        <ul className="space-y-2">
          <li><span className="font-semibold">Total Members:</span> {metrics.totalMembers}</li>
          <li><span className="font-semibold">Total Points:</span> {metrics.totalPoints}</li>
          <li><span className="font-semibold">Rewards Redeemed:</span> {metrics.rewardsRedeemed}</li>
        </ul>
      ) : null}
    </main>
  );
}
