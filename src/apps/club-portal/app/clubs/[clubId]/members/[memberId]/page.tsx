import React from "react";

export default function ClubMemberDetailsPage({ params }: { params: { clubId: string, memberId: string } }) {
  const [member, setMember] = React.useState<any>(null);
  const [loading, setLoading] = React.useState(true);
  const [error, setError] = React.useState("");

  React.useEffect(() => {
    // Cross-service: fetch member details from MemberService
    fetch(`http://localhost:5175/api/members/${params.memberId}`)
      .then(res => {
        if (!res.ok) throw new Error("Not found");
        return res.json();
      })
      .then(data => setMember(data))
      .catch(() => setError("Member not found."))
      .finally(() => setLoading(false));
  }, [params.memberId]);

  return (
    <main className="p-8">
      <h2 className="text-xl font-bold mb-4">Club Member Details</h2>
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
