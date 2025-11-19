import React from "react";

export default function ClubLeaderboardPage({ params }: { params: { id: string } }) {
  const [leaderboard, setLeaderboard] = React.useState<any[]>([]);
  const [loading, setLoading] = React.useState(true);
  const [error, setError] = React.useState("");

  React.useEffect(() => {
    fetch(`http://localhost:5150/api/clubs/${params.id}/leaderboard`)
      .then(res => {
        if (!res.ok) throw new Error("Failed to fetch leaderboard");
        return res.json();
      })
      .then(data => setLeaderboard(data))
      .catch(() => setError("Failed to load leaderboard."))
      .finally(() => setLoading(false));
  }, [params.id]);

  return (
    <main className="p-8">
      <h2 className="text-xl font-bold mb-4">Club Leaderboard</h2>
      {loading ? <p>Loading...</p> : error ? <p className="text-red-600">{error}</p> : (
        <table className="min-w-full border rounded">
          <thead>
            <tr className="bg-gray-100">
              <th className="px-4 py-2">Rank</th>
              <th className="px-4 py-2">Name</th>
              <th className="px-4 py-2">Points</th>
            </tr>
          </thead>
          <tbody>
            {leaderboard.map((entry, i) => (
              <tr key={i} className="border-t">
                <td className="px-4 py-2">{entry.rank}</td>
                <td className="px-4 py-2">{entry.name}</td>
                <td className="px-4 py-2">{entry.points}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </main>
  );
}
