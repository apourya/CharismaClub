import React from "react";

export default function ClubMembersPage({ params }: { params: { id: string } }) {
  const [members, setMembers] = React.useState<any[]>([]);
  const [loading, setLoading] = React.useState(true);
  const [error, setError] = React.useState("");

  React.useEffect(() => {
    // Simulate backend call: fetch club members by club id
    fetch(`http://localhost:5150/api/clubs/${params.id}/members`)
      .then(res => {
        if (!res.ok) throw new Error("Failed to fetch members");
        return res.json();
      })
      .then(data => setMembers(data))
      .catch(() => setError("Failed to load members."))
      .finally(() => setLoading(false));
  }, [params.id]);

  return (
    <main className="p-8">
      <h2 className="text-xl font-bold mb-4">Club Members</h2>
      {loading ? <p>Loading...</p> : error ? <p className="text-red-600">{error}</p> : (
        <ul className="list-disc ml-6">
          {members.map((m: any) => (
            <li key={m.id}>{m.firstName} {m.lastName} ({m.email})</li>
          ))}
        </ul>
      )}
    </main>
  );
}
