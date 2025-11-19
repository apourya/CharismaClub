"use client";

import { useEffect, useState } from "react";
import { StatusPill, type StatusState } from "@/components/status-pill";

type ServiceStatus = {
  name: string;
  url: string;
  status: StatusState;
  latency: number | null;
  code: number | null;
  description: string;
  error?: string;
};

type StatusResponse = {
  generatedAt: string;
  services: ServiceStatus[];
};

export default function MonitoringHome() {
  const [data, setData] = useState<ServiceStatus[]>([]);
  const [generatedAt, setGeneratedAt] = useState<string | null>(null);
  const [isLoading, setIsLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const refresh = () => {
    setIsLoading(true);
    fetch("/api/status")
      .then((res) => res.json() as Promise<StatusResponse>)
      .then((payload) => {
        setData(payload.services);
        setGeneratedAt(payload.generatedAt);
        setIsLoading(false);
        setError(null);
      })
      .catch((err: Error) => {
        setError(err.message);
        setIsLoading(false);
      });
  };

  useEffect(() => {
    refresh();
    const interval = setInterval(refresh, 30_000);
    return () => clearInterval(interval);
  }, []);

  return (
    <main className="mx-auto max-w-6xl space-y-8 px-4 py-10">
      <header className="space-y-2">
        <p className="text-xs uppercase tracking-[0.4em] text-slate-400">Charisma observability</p>
        <h1 className="text-3xl font-bold">Service health snapshot</h1>
        <p className="text-slate-400">Aggregates API reachability, latency, and quick links into Grafana / Jaeger.</p>
      </header>

      <div className="flex items-center justify-between">
        <button
          onClick={refresh}
          className="rounded-md border border-slate-700 px-4 py-2 text-sm font-semibold transition hover:bg-slate-800"
          disabled={isLoading}
        >
          {isLoading ? "Refreshing…" : "Refresh now"}
        </button>
        <p className="text-xs text-slate-500">
          Last updated: {generatedAt ? new Date(generatedAt).toLocaleTimeString() : "—"}
        </p>
      </div>

      {error ? <p className="text-sm text-rose-300">{error}</p> : null}

      <div className="overflow-x-auto rounded-2xl border border-slate-800 bg-slate-900/40">
        <table className="min-w-full text-left text-sm">
          <thead className="bg-slate-900 text-xs uppercase text-slate-400">
            <tr>
              <th className="px-4 py-3">Service</th>
              <th className="px-4 py-3">Status</th>
              <th className="px-4 py-3">Latency (ms)</th>
              <th className="px-4 py-3">HTTP code</th>
              <th className="px-4 py-3">Notes</th>
            </tr>
          </thead>
          <tbody>
            {data.map((service) => (
              <tr key={service.name} className="border-t border-slate-800">
                <td className="px-4 py-4">
                  <div className="font-semibold">{service.name}</div>
                  <div className="text-xs text-slate-500">{service.description}</div>
                </td>
                <td className="px-4 py-4">
                  <StatusPill state={service.status} />
                </td>
                <td className="px-4 py-4 font-mono text-xs">
                  {service.latency !== null ? service.latency : "—"}
                </td>
                <td className="px-4 py-4 font-mono text-xs">
                  {service.code !== null ? service.code : "—"}
                </td>
                <td className="px-4 py-4 text-xs text-slate-400">
                  {service.error ? service.error : service.url}
                </td>
              </tr>
            ))}
            {data.length === 0 && !isLoading ? (
              <tr>
                <td className="px-4 py-6 text-center text-slate-500" colSpan={5}>
                  No services found. Adjust MONITORING_* env vars to add endpoints.
                </td>
              </tr>
            ) : null}
          </tbody>
        </table>
      </div>
    </main>
  );
}

