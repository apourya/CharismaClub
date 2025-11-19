import React from "react";

export default function CrossServiceDashboard() {
  const [clubStats, setClubStats] = React.useState<any>(null);
  const [memberStats, setMemberStats] = React.useState<any>(null);
  const [loading, setLoading] = React.useState(true);
  const [error, setError] = React.useState("");

  React.useEffect(() => {
    Promise.all([
      fetch("http://localhost:5150/api/clubs").then(res => res.json()),
      fetch("http://localhost:5175/api/members").then(res => res.json())
    ])
      .then(([clubs, members]) => {
        setClubStats({ totalClubs: clubs.length });
        setMemberStats({ totalMembers: members.length });
      })
      .catch(() => setError("Failed to load cross-service data."))
      .finally(() => setLoading(false));
  }, []);

  return (
    <main className="p-8">
      <h2 className="text-xl font-bold mb-4">Cross-Service Dashboard</h2>
      {loading ? <p>Loading...</p> : error ? <p className="text-red-600">{error}</p> : (
        <ul className="space-y-2">
          <li><span className="font-semibold">Total Clubs:</span> {clubStats?.totalClubs}</li>
          <li><span className="font-semibold">Total Members:</span> {memberStats?.totalMembers}</li>
        </ul>
      )}
    </main>
  );
}
