import { useState } from "react";

export default function MemberSearchPage() {
  const [query, setQuery] = useState("");
  const [results, setResults] = useState<string[]>([]);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState("");

  async function handleSearch(e: React.FormEvent) {
    e.preventDefault();
    setLoading(true);
    setError("");
    try {
      const res = await fetch(`http://localhost:5175/api/members/search?name=${encodeURIComponent(query)}`);
      if (!res.ok) throw new Error("Failed to search");
      const data = await res.json();
      setResults(data.map((m: any) => `${m.firstName} ${m.lastName}`));
    } catch {
      setError("Failed to search members. Try again.");
    } finally {
      setLoading(false);
    }
  }

  return (
    <main className="p-8 max-w-lg mx-auto">
      <h2 className="text-xl font-bold mb-4">Search Members</h2>
      <form onSubmit={handleSearch} className="space-y-4 bg-white border rounded shadow p-6">
        <input className="border rounded px-2 py-1 w-full focus:ring focus:border-blue-400" value={query} onChange={e => setQuery(e.target.value)} placeholder="Enter member name..." disabled={loading} />
        {error && <div className="text-red-600">{error}</div>}
        <button type="submit" className="bg-blue-600 text-white px-4 py-2 rounded disabled:opacity-50" disabled={loading}>{loading ? "Searching..." : "Search"}</button>
      </form>
      <div className="mt-6">
        {loading ? (
          <p className="text-gray-500">Loading...</p>
        ) : results.length > 0 ? (
          <ul className="list-disc ml-6">
            {results.map((r, i) => <li key={i}>{r}</li>)}
          </ul>
        ) : (
          <p className="text-gray-500">No results.</p>
        )}
      </div>
    </main>
  );
}
}
