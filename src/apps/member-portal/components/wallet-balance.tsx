"use client";

import { useEffect, useState } from "react";
import { fetchWalletBalance } from "@/lib/api";

interface WalletBalanceProps {
  memberId: string;
  currency?: string;
}

export function WalletBalance({ memberId, currency = "POINT" }: WalletBalanceProps) {
  const [balance, setBalance] = useState<number | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!memberId) return;
    
    fetchWalletBalance(memberId, currency)
      .then((b) => {
        setBalance(b);
        setLoading(false);
      })
      .catch((err: Error) => {
        setError(err.message);
        setLoading(false);
      });
  }, [memberId, currency]);

  if (loading) {
    return (
      <div className="rounded-lg border border-slate-700 bg-slate-900/40 p-4">
        <p className="text-sm text-slate-400">Loading balance...</p>
      </div>
    );
  }

  if (error) {
    return (
      <div className="rounded-lg border border-rose-900 bg-rose-500/10 p-4">
        <p className="text-sm text-rose-200">Error: {error}</p>
      </div>
    );
  }

  return (
    <div className="rounded-lg border border-violet-600 bg-violet-700/20 p-6">
      <h3 className="text-sm font-semibold text-violet-200">Wallet Balance</h3>
      <p className="mt-2 text-3xl font-bold text-violet-100">
        {balance?.toLocaleString() || "0"} {currency}
      </p>
    </div>
  );
}

