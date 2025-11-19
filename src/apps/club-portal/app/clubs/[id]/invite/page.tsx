import React from "react";

export default function InviteMemberPage({ params }: { params: { id: string } }) {
  const [email, setEmail] = React.useState("");
  const [loading, setLoading] = React.useState(false);
  const [error, setError] = React.useState("");
  const [success, setSuccess] = React.useState(false);

  async function handleInvite(e: React.FormEvent) {
    e.preventDefault();
    setLoading(true);
    setError("");
    setSuccess(false);
    try {
      // Simulate backend call
      const res = await fetch(`http://localhost:5150/api/clubs/${params.id}/invite`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ email })
      });
      if (!res.ok) throw new Error("Failed to invite");
      setSuccess(true);
    } catch {
      setError("Failed to send invite.");
    } finally {
      setLoading(false);
    }
  }

  return (
    <main className="p-8 max-w-lg mx-auto">
      <h2 className="text-xl font-bold mb-4">Invite Member</h2>
      <form onSubmit={handleInvite} className="space-y-4 bg-white border rounded shadow p-6">
        <input className="border rounded px-2 py-1 w-full" value={email} onChange={e => setEmail(e.target.value)} placeholder="Enter member email..." disabled={loading} required />
        {error && <div className="text-red-600">{error}</div>}
        {success && <div className="text-green-600">Invite sent!</div>}
        <button type="submit" className="bg-blue-600 text-white px-4 py-2 rounded disabled:opacity-50" disabled={loading}>{loading ? "Inviting..." : "Send Invite"}</button>
      </form>
    </main>
  );
}
