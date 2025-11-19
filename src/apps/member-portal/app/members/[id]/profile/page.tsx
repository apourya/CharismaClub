import React from "react";

export default function MemberProfilePage({ params }: { params: { id: string } }) {
  const [member, setMember] = React.useState<any>(null);
  const [loading, setLoading] = React.useState(true);
  const [error, setError] = React.useState("");

  React.useEffect(() => {
    fetch(`http://localhost:5175/api/members/${params.id}`)
      .then(res => {
        if (!res.ok) throw new Error("Not found");
        return res.json();
      })
      .then(data => setMember(data))
      .catch(() => setError("Member not found."))
      .finally(() => setLoading(false));
  }, [params.id]);

  return (
    <main className="p-8">
      <h2 className="text-xl font-bold mb-4">Member Profile</h2>
      {loading ? <p>Loading...</p> : error ? <p className="text-red-600">{error}</p> : member ? (
        <div className="space-y-2">
          <div><span className="font-semibold">Name:</span> {member.firstName} {member.lastName}</div>
          <div><span className="font-semibold">Email:</span> {member.email}</div>
          <div><span className="font-semibold">ID:</span> {member.id}</div>
        </div>
      ) : null}
    </main>
  );
}
