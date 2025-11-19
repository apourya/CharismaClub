export default function ClubDetailPage({ params }: { params: { id: string } }) {
  const [club, setClub] = React.useState<any>(null);
  const [loading, setLoading] = React.useState(true);
  const [error, setError] = React.useState("");

  React.useEffect(() => {
    fetch(`http://localhost:5150/api/clubs/${params.id}`)
      .then(res => {
        if (!res.ok) throw new Error("Not found");
        return res.json();
      })
      .then(data => setClub(data))
      .catch(() => setError("Club not found."))
      .finally(() => setLoading(false));
  }, [params.id]);

  return (
    <main className="p-8">
      {loading ? <p>Loading...</p> : error ? <p className="text-red-600">{error}</p> : club ? (
        <>
          <h2 className="text-xl font-bold">{club.name}</h2>
          <p className="mt-2">{club.description}</p>
          <p className="mt-4 text-gray-500">Club ID: {club.id}</p>
        </>
      ) : null}
    </main>
  );
}
}
