"use client";

import { useEffect, useState } from "react";

const ADMIN_API = process.env.NEXT_PUBLIC_ADMIN_API_BASE ?? "http://localhost:5045";

interface Adjustment {
  adjustmentId: string;
  memberId: string;
  amount: number;
  currency: string;
  status: string;
  requestedAt: string;
  requestedBy: string;
}

export function AdjustmentList() {
  const [adjustments, setAdjustments] = useState<Adjustment[]>([]);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    fetch(`${ADMIN_API}/v1/admin/adjustments`)
      .then((res) => res.json())
      .then((data: Adjustment[]) => {
        setAdjustments(data);
        setLoading(false);
      })
      .catch(() => setLoading(false));
  }, []);

  if (loading) return <div className="text-sm text-slate-400">Loading...</div>;

  return (
    <div className="overflow-x-auto rounded-xl border border-slate-800">
      <table className="min-w-full text-left text-xs">
        <thead className="bg-slate-900 text-slate-400">
          <tr>
            <th className="px-3 py-2">ID</th>
            <th className="px-3 py-2">Member</th>
            <th className="px-3 py-2">Amount</th>
            <th className="px-3 py-2">Status</th>
            <th className="px-3 py-2">Requested</th>
          </tr>
        </thead>
        <tbody>
          {adjustments.map((adj) => (
            <tr key={adj.adjustmentId} className="border-t border-slate-800">
              <td className="px-3 py-2 font-mono text-[11px]">{adj.adjustmentId.slice(0, 8)}</td>
              <td className="px-3 py-2 font-mono text-[11px]">{adj.memberId.slice(0, 8)}</td>
              <td className="px-3 py-2">
                {adj.amount} {adj.currency}
              </td>
              <td className="px-3 py-2">
                <span
                  className={`rounded-full px-2 py-0.5 text-[11px] ${
                    adj.status === "APPROVED"
                      ? "bg-emerald-500/20 text-emerald-200"
                      : adj.status === "PENDING"
                      ? "bg-amber-500/20 text-amber-200"
                      : "bg-slate-700 text-slate-100"
                  }`}
                >
                  {adj.status}
                </span>
              </td>
              <td className="px-3 py-2 text-[11px] text-slate-400">
                {new Date(adj.requestedAt).toLocaleDateString()}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

