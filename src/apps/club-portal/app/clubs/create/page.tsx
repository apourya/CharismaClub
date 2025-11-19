import { useState } from "react";

export default function CreateClubPage() {
  const [name, setName] = useState("");
  const [desc, setDesc] = useState("");
  const [submitted, setSubmitted] = useState(false);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState("");

  async function handleSubmit(e: React.FormEvent) {
    e.preventDefault();
    setLoading(true);
    setError("");
    try {
      const res = await fetch("http://localhost:5150/api/clubs", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ name, description: desc })
      });
      if (!res.ok) throw new Error("Failed to create club");
      setSubmitted(true);
    } catch {
      setError("Failed to create club. Try again.");
    } finally {
      setLoading(false);
    }
  }

  return (
    <main className="p-8 max-w-lg mx-auto">
      <h2 className="text-xl font-bold mb-4">Create Club</h2>
      {submitted ? (
        <div className="bg-green-100 text-green-800 p-4 rounded">Club created: {name}</div>
      ) : (
        <form onSubmit={handleSubmit} className="space-y-4 bg-white border rounded shadow p-6">
          <div>
            <label className="block font-semibold mb-1">Name</label>
            <input className="border rounded px-2 py-1 w-full focus:ring focus:border-blue-400" value={name} onChange={e => setName(e.target.value)} required disabled={loading} />
          </div>
          <div>
            <label className="block font-semibold mb-1">Description</label>
            <textarea className="border rounded px-2 py-1 w-full focus:ring focus:border-blue-400" value={desc} onChange={e => setDesc(e.target.value)} required disabled={loading} />
          </div>
          {error && <div className="text-red-600">{error}</div>}
          <button type="submit" className="bg-blue-600 text-white px-4 py-2 rounded disabled:opacity-50" disabled={loading}>{loading ? "Creating..." : "Create"}</button>
        </form>
      )}
    </main>
  );
}
}
