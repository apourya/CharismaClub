import React from "react";

export default function MemberActivityPage({ params }: { params: { id: string } }) {
  const [activities, setActivities] = React.useState<any[]>([]);
  const [loading, setLoading] = React.useState(true);
  const [error, setError] = React.useState("");

  React.useEffect(() => {
    // Simulate backend call for member activities
    setTimeout(() => {
      setActivities([
        { type: "Joined Club", club: "Chess Club", date: "2025-11-01" },
        { type: "Redeemed Reward", reward: "Free Book", date: "2025-11-10" }
      ]);
      setLoading(false);
    }, 500);
  }, [params.id]);

  return (
    <main className="p-8">
      <h2 className="text-xl font-bold mb-4">Member Activity</h2>
      {loading ? <p>Loading...</p> : error ? <p className="text-red-600">{error}</p> : (
        <ul className="list-disc ml-6">
          {activities.map((a, i) => (
            <li key={i}>
              <span className="font-semibold">{a.type}</span> {a.club ? `- ${a.club}` : ""} {a.reward ? `- ${a.reward}` : ""} <span className="text-gray-500">({a.date})</span>
            </li>
          ))}
        </ul>
      )}
    </main>
  );
}
