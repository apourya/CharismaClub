"use client";

import { useEffect, useState } from "react";
import { type RewardDto } from "@/lib/api";

const REWARDS_API = process.env.NEXT_PUBLIC_REWARDS_API_BASE ?? "http://localhost:5055";

export function RewardList() {
  const [rewards, setRewards] = useState<RewardDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    fetch(`${REWARDS_API}/rewards`)
      .then((res) => res.json())
      .then((data: RewardDto[]) => {
        setRewards(data);
        setLoading(false);
      })
      .catch((err: Error) => {
        setError(err.message);
        setLoading(false);
      });
  }, []);

  if (loading) {
    return <div className="text-sm text-slate-400">Loading rewards...</div>;
  }

  if (error) {
    return <div className="text-sm text-rose-200">Error: {error}</div>;
  }

  if (rewards.length === 0) {
    return <div className="text-sm text-slate-400">No rewards available</div>;
  }

  return (
    <div className="grid gap-4 md:grid-cols-2 lg:grid-cols-3">
      {rewards.map((reward) => (
        <div
          key={reward.rewardId}
          className="rounded-lg border border-slate-700 bg-slate-900/40 p-4"
        >
          <h3 className="font-semibold text-slate-100">{reward.name}</h3>
          <p className="mt-2 text-sm text-slate-300">
            {reward.cost} {reward.currency}
          </p>
          <p className="text-xs text-slate-500">
            {reward.inventory} in stock
          </p>
        </div>
      ))}
    </div>
  );
}

