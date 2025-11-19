export default function ClubsPage() {
  const [clubs, setClubs] = React.useState([]);
  const [loading, setLoading] = React.useState(true);
  const [error, setError] = React.useState("");

  React.useEffect(() => {
    fetch("http://localhost:5150/api/clubs")
      .then(res => res.json())
      .then(data => setClubs(data))
      .catch(() => setError("Failed to load clubs."))
      .finally(() => setLoading(false));
  }, []);

  return (
    <main className="p-8">
      <h2 className="text-xl font-bold">Clubs</h2>
      {loading ? <p>Loading...</p> : error ? <p className="text-red-600">{error}</p> : (
        <div className="mt-4 grid gap-4">
          {clubs.map((club: any) => (
            <a key={club.id} href={`/clubs/${club.id}`} className="block border rounded p-4 hover:bg-gray-50">
              <span className="font-semibold">{club.name}</span>
            </a>
          ))}
        </div>
      )}
    </main>
  );
}
}
