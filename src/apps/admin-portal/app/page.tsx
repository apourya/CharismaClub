"use client";

import { FormEvent, useEffect, useState, useTransition } from "react";
import { FlowCard, type FlowCardStatus } from "@/components/flow-card";
import { captureReservation, fetchRecentSagas, manualMint, type SagaInstanceDto } from "@/lib/api";

const grafanaUrl = process.env.NEXT_PUBLIC_GRAFANA_URL ?? "http://localhost:3000";
const jaegerUrl = process.env.NEXT_PUBLIC_JAEGER_URL ?? "http://localhost:16686";
const seqUrl = process.env.NEXT_PUBLIC_SEQ_URL ?? "http://localhost:5341";

export default function AdminPortalHome() {
  const [mintForm, setMintForm] = useState({
    memberId: "",
    amount: 100,
    currency: "POINT",
    reason: "manual-adjustment"
  });
  const [reservationId, setReservationId] = useState("");
  const [mintStatus, setMintStatus] = useState<FlowCardStatus>("idle");
  const [captureStatus, setCaptureStatus] = useState<FlowCardStatus>("idle");
  const [message, setMessage] = useState<string | null>(null);
  const [errors, setErrors] = useState<string | null>(null);
  const [isPending, startTransition] = useTransition();
  const [sagas, setSagas] = useState<SagaInstanceDto[]>([]);
  const [sagaLoading, setSagaLoading] = useState(true);
  const [sagaError, setSagaError] = useState<string | null>(null);

  const refreshSagas = () => {
    setSagaLoading(true);
    fetchRecentSagas()
      .then((items) => {
        setSagas(items);
        setSagaError(null);
        setSagaLoading(false);
      })
      .catch((err: Error) => {
        setSagaError(err.message);
        setSagaLoading(false);
      });
  };

  useEffect(() => {
    refreshSagas();
    const interval = setInterval(refreshSagas, 30_000);
    return () => clearInterval(interval);
  }, []);

  const handleMint = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setErrors(null);
    startTransition(() => {
      manualMint(mintForm, crypto.randomUUID())
        .then((journal) => {
          setMintStatus("success");
          setMessage(`Journal ${journal.reference} posted for ${journal.totalAmount} ${journal.currency}`);
        })
        .catch((err: Error) => {
          setMintStatus("error");
          setErrors(err.message);
        });
    });
  };

  const handleCapture = () => {
    if (!reservationId) return;
    setErrors(null);
    startTransition(() => {
      captureReservation(reservationId, crypto.randomUUID())
        .then((journal) => {
          setCaptureStatus("success");
          setMessage(`Captured reservation → journal ${journal.reference}`);
        })
        .catch((err: Error) => {
          setCaptureStatus("error");
          setErrors(err.message);
        });
    });
  };

  return (
    <main className="mx-auto max-w-5xl space-y-8 px-4 py-10">
      <header className="space-y-2">
        <p className="text-xs uppercase tracking-[0.3em] text-amber-400">Charisma Admin Console</p>
        <h1 className="text-3xl font-bold">Manual controls & observability shortcuts</h1>
        <p className="text-slate-400">
          Use these guard-railed tools for emergency ledger adjustments, reservation captures, and quick hops into dashboards.
        </p>
      </header>

      {errors ? (
        <div className="rounded-lg border border-rose-900 bg-rose-500/10 p-4 text-sm text-rose-200">
          {errors}
        </div>
      ) : null}
      {message ? (
        <div className="rounded-lg border border-emerald-900 bg-emerald-500/10 p-4 text-sm text-emerald-200">
          {message}
        </div>
      ) : null}

      <div className="grid gap-6 md:grid-cols-2">
        <FlowCard title="Manual mint" subtitle="Post a journal entry directly to a member wallet" status={mintStatus}>
          <form className="space-y-3" onSubmit={handleMint}>
            <label className="block text-sm font-medium">
              Member ID
              <input
                className="mt-1 w-full rounded-md border border-slate-700 bg-slate-900 px-3 py-2 text-sm"
                required
                value={mintForm.memberId}
                onChange={(e) => setMintForm((prev) => ({ ...prev, memberId: e.target.value }))}
              />
            </label>
            <div className="grid gap-3 md:grid-cols-2">
              <label className="block text-sm font-medium">
                Amount
                <input
                  type="number"
                  min={1}
                  className="mt-1 w-full rounded-md border border-slate-700 bg-slate-900 px-3 py-2 text-sm"
                  value={mintForm.amount}
                  onChange={(e) => setMintForm((prev) => ({ ...prev, amount: Number(e.target.value) }))}
                />
              </label>
              <label className="block text-sm font-medium">
                Currency
                <input
                  className="mt-1 w-full rounded-md border border-slate-700 bg-slate-900 px-3 py-2 text-sm uppercase tracking-wide"
                  value={mintForm.currency}
                  onChange={(e) => setMintForm((prev) => ({ ...prev, currency: e.target.value.toUpperCase() }))}
                />
              </label>
            </div>
            <label className="block text-sm font-medium">
              Reason / reference
              <input
                className="mt-1 w-full rounded-md border border-slate-700 bg-slate-900 px-3 py-2 text-sm"
                value={mintForm.reason}
                onChange={(e) => setMintForm((prev) => ({ ...prev, reason: e.target.value }))}
              />
            </label>
            <button
              type="submit"
              disabled={isPending}
              className="w-full rounded-lg bg-amber-500 px-4 py-2 font-semibold text-amber-950 transition hover:bg-amber-400 disabled:opacity-50"
            >
              Post journal entry
            </button>
          </form>
        </FlowCard>

        <FlowCard
          title="Reservation capture"
          subtitle="Force capture of a ledger reservation (use sparingly)"
          status={captureStatus}
        >
          <label className="block text-sm font-medium">
            Reservation ID
            <input
              className="mt-1 w-full rounded-md border border-slate-700 bg-slate-900 px-3 py-2 text-sm font-mono"
              value={reservationId}
              onChange={(e) => setReservationId(e.target.value)}
              placeholder="00000000-0000-0000-0000-000000000000"
            />
          </label>
          <button
            type="button"
            onClick={handleCapture}
            disabled={!reservationId || isPending}
            className="w-full rounded-lg bg-emerald-500 px-4 py-2 text-sm font-semibold text-emerald-950 transition hover:bg-emerald-400 disabled:opacity-50"
          >
            Capture now
          </button>
          <p className="text-xs text-slate-500">
            The ledger enforces idempotency; repeated clicks reuse the provided reservation ID with a new key.
          </p>
        </FlowCard>

        <FlowCard title="Runbook shortcuts" subtitle="Jump directly to your favorite dashboards">
          <ul className="space-y-2 text-sm text-slate-300">
            <li>
              <a className="text-amber-300 underline" href={grafanaUrl} target="_blank" rel="noreferrer">
                Grafana (SLO dashboards)
              </a>
            </li>
            <li>
              <a className="text-amber-300 underline" href={jaegerUrl} target="_blank" rel="noreferrer">
                Jaeger (trace explorer)
              </a>
            </li>
            <li>
              <a className="text-amber-300 underline" href={seqUrl} target="_blank" rel="noreferrer">
                Seq (structured logs)
              </a>
            </li>
            <li>
              <a className="text-amber-300 underline" href="/docs/runbooks" target="_blank" rel="noreferrer">
                Runbooks (ledger freeze, DLQ replay, hotfix)
              </a>
            </li>
          </ul>
          <p className="text-xs text-slate-500">
            Need to replay DLQ messages? Use the AdminService API once it ships (`/admin/dlq/{topic}/replay`).
          </p>
        </FlowCard>

        <FlowCard
          title="RedeemReward sagas"
          subtitle="Latest orchestration attempts and their status"
          status={sagaError ? "error" : "idle"}
        >
          <div className="flex items-center justify-between text-sm">
            <button
              type="button"
              onClick={refreshSagas}
              disabled={sagaLoading}
              className="rounded-md border border-slate-700 px-4 py-2 font-semibold transition hover:bg-slate-800 disabled:opacity-50"
            >
              {sagaLoading ? "Refreshing…" : "Refresh table"}
            </button>
            <p className="text-xs text-slate-500">{sagaLoading ? "Loading data…" : "Auto-refresh every 30s"}</p>
          </div>
          {sagaError ? <p className="text-xs text-rose-300">{sagaError}</p> : null}
          <div className="overflow-x-auto rounded-xl border border-slate-800">
            <table className="min-w-full text-left text-xs">
              <thead className="bg-slate-900 text-slate-400">
                <tr>
                  <th className="px-3 py-2 font-semibold">Saga</th>
                  <th className="px-3 py-2 font-semibold">Status</th>
                  <th className="px-3 py-2 font-semibold">Member</th>
                  <th className="px-3 py-2 font-semibold">Reward</th>
                  <th className="px-3 py-2 font-semibold">Notes</th>
                </tr>
              </thead>
              <tbody>
                {sagas.map((saga) => (
                  <tr key={saga.sagaId} className="border-t border-slate-800">
                    <td className="px-3 py-2 font-mono text-[11px]">{saga.sagaId.slice(0, 10)}…</td>
                    <td className="px-3 py-2">
                      <span
                        className={`rounded-full px-2 py-0.5 text-[11px] font-semibold ${
                          saga.status === "SUCCEEDED"
                            ? "bg-emerald-500/20 text-emerald-200"
                            : saga.status === "COMPENSATED"
                            ? "bg-amber-500/20 text-amber-200"
                            : saga.status === "RUNNING"
                            ? "bg-slate-700 text-slate-100"
                            : "bg-rose-500/20 text-rose-200"
                        }`}
                      >
                        {saga.status}
                      </span>
                    </td>
                    <td className="px-3 py-2 font-mono text-[11px]">{saga.memberId.slice(0, 8)}</td>
                    <td className="px-3 py-2 font-mono text-[11px]">
                      {saga.rewardId.slice(0, 8)} • qty {saga.quantity}
                    </td>
                    <td className="px-3 py-2 text-[11px] text-slate-400">
                      {saga.lastError
                        ? saga.lastError
                        : saga.captureJournalId
                        ? `Captured ${saga.captureJournalId.slice(0, 8)}`
                        : saga.reservationId
                        ? `Reservation ${saga.reservationId.slice(0, 8)}`
                        : "Pending workflow"}
                    </td>
                  </tr>
                ))}
                {sagas.length === 0 && !sagaLoading ? (
                  <tr>
                    <td colSpan={5} className="px-3 py-4 text-center text-slate-500">
                      No saga executions yet.
                    </td>
                  </tr>
                ) : null}
              </tbody>
            </table>
          </div>
        </FlowCard>
      </div>
    </main>
  );
}

