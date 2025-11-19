export default function ServiceCard({ name }: { name: string }) {
  return (
    <div className="border rounded p-4 mb-2">
      <h3 className="font-semibold">{name}</h3>
      <button className="mt-2 px-4 py-1 bg-green-600 text-white rounded">Details</button>
    </div>
  );
}
