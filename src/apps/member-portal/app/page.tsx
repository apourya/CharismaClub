"use client";

import { FormEvent, useState, useTransition } from "react";
import { FlowCard, type FlowCardStatus } from "@/components/flow-card";
import {
  awardWelcomeBonus,
  createReward,
  redeemReward,
  registerMember,
  reserveReward,
  startRedeemSaga,
  type MemberDto,
  type RewardDto,
  type RewardReservationDto,
  type SagaResultDto
} from "@/lib/api";

const rewardTemplate = {
  name: "Charisma Hoodie",
  inventory: 25,
  cost: 50,
  currency: "POINT"
} as const;

export default function MemberPortalHome() {
  const [memberForm, setMemberForm] = useState(() => {
    const seed = Date.now().toString(36);
    return {
      email: `member+${seed}@charisma.dev`,
      firstName: "Demo",
      lastName: "Member"
    };
  });
  const [member, setMember] = useState<MemberDto | null>(null);
  const [reward, setReward] = useState<RewardDto | null>(null);
  const [reservation, setReservation] = useState<RewardReservationDto | null>(null);
  const [quantity, setQuantity] = useState(1);
  const [registerStatus, setRegisterStatus] = useState<FlowCardStatus>("idle");
  const [inventoryStatus, setInventoryStatus] = useState<FlowCardStatus>("idle");
  const [redeemStatus, setRedeemStatus] = useState<FlowCardStatus>("idle");
  const [sagaStatus, setSagaStatus] = useState<FlowCardStatus>("idle");
  const [messages, setMessages] = useState<string[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [sagaResult, setSagaResult] = useState<SagaResultDto | null>(null);
  const [isPending, startTransition] = useTransition();

  const expiresAt = new Date(Date.now() + 60 * 60 * 1000).toISOString();
  const combinedRedeemStatus: FlowCardStatus =
    sagaStatus === "error" || redeemStatus === "error"
      ? "error"
      : sagaStatus === "success" || redeemStatus === "success"
      ? "success"
      : "idle";

  const disabledAward = !member;
  const canReserve = Boolean(member && reward);
  const canRedeem = Boolean(reservation);
  const canSagaRedeem = Boolean(member && reward);

  const pushMessage = (message: string) =>
    setMessages((prev) => [message, ...prev].slice(0, 6));

  const handleRegister = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setError(null);
    setRegisterStatus("idle");
    startTransition(() => {
      registerMember(memberForm, crypto.randomUUID())
        .then((result) => {
          setMember(result);
          setRegisterStatus("success");
          pushMessage(`Registered member ${result.email}`);
        })
        .catch((err: Error) => {
          setRegisterStatus("error");
          setError(err.message);
        });
    });
  };

  const handleAward = () => {
    if (!member) return;
    setError(null);
    setInventoryStatus("idle");
    startTransition(() => {
      awardWelcomeBonus(member.memberId, 150, crypto.randomUUID())
        .then(() => {
          setInventoryStatus("success");
          pushMessage("Awarded 150 welcome points");
        })
        .catch((err: Error) => {
          setInventoryStatus("error");
          setError(err.message);
        });
    });
  };

  const handleCreateReward = () => {
    setError(null);
    setInventoryStatus("idle");
    startTransition(() => {
      createReward(rewardTemplate, crypto.randomUUID())
        .then((dto) => {
          setReward(dto);
          setInventoryStatus("success");
          pushMessage(`Reward ready: ${dto.name}`);
        })
        .catch((err: Error) => {
          setInventoryStatus("error");
          setError(err.message);
        });
    });
  };

  const handleReserve = () => {
    if (!member || !reward) return;
    setError(null);
    setInventoryStatus("idle");
    startTransition(() => {
      reserveReward(
        reward.rewardId,
        {
          memberId: member.memberId,
          quantity,
          reason: `${reward.name} x${quantity}`,
          expiresAt
        },
        crypto.randomUUID()
      )
        .then((dto) => {
          setReservation(dto);
          setInventoryStatus("success");
          pushMessage(`Reserved ${dto.quantity} ${reward.name}(s)`);
        })
        .catch((err: Error) => {
          setInventoryStatus("error");
          setError(err.message);
        });
    });
  };

  const handleRedeem = () => {
    if (!reservation) return;
    setError(null);
    setRedeemStatus("idle");
    startTransition(() => {
      redeemReward(reservation.reservationId, crypto.randomUUID())
        .then((dto) => {
          setRedeemStatus("success");
          pushMessage(`Redeemed reservation ${dto.reservationId}`);
        })
        .catch((err: Error) => {
          setRedeemStatus("error");
          setError(err.message);
        });
    });
  };

  const handleRedeemWithSaga = () => {
    if (!member || !reward) return;
    setError(null);
    setSagaStatus("idle");
    startTransition(() => {
      startRedeemSaga(
        {
          memberId: member.memberId,
          rewardId: reward.rewardId,
          quantity,
          reason: `${reward.name} x${quantity}`
        },
        crypto.randomUUID()
      )
        .then((dto) => {
          setSagaResult(dto);
          setSagaStatus("success");
          pushMessage(`Saga ${dto.sagaId} ${dto.status.toLowerCase()}`);
        })
        .catch((err: Error) => {
          setSagaStatus("error");
          setError(err.message);
        });
    });
  };

  return (
    <main className="mx-auto max-w-6xl space-y-8 px-4 py-10">
      <header className="space-y-2">
        <p className="text-sm uppercase tracking-wide text-violet-400">Charisma Member Portal</p>
        <h1 className="text-3xl font-bold">Prototype Flow: register → award → redeem</h1>
        <p className="text-slate-400">
          Use this playground to drive the core loyalty flow end-to-end against the local microservices.
        </p>
      </header>

      {error ? (
        <div className="rounded-lg border border-rose-900 bg-rose-500/10 p-4 text-sm text-rose-200">
          {error}
        </div>
      ) : null}

      <div className="card-grid">
        <FlowCard
          title="1. Register member"
          description="Capture account data via Identity + Member service."
          status={registerStatus}
        >
          <form className="space-y-4" onSubmit={handleRegister}>
            <label className="block text-sm font-medium">
              Email
              <input
                className="mt-1 w-full rounded-md border border-slate-700 bg-slate-900 px-3 py-2 text-sm"
                type="email"
                required
                value={memberForm.email}
                onChange={(e) => setMemberForm((prev) => ({ ...prev, email: e.target.value }))}
              />
            </label>
            <div className="grid gap-4 md:grid-cols-2">
              <label className="block text-sm font-medium">
                First name
                <input
                  className="mt-1 w-full rounded-md border border-slate-700 bg-slate-900 px-3 py-2 text-sm"
                  type="text"
                  required
                  value={memberForm.firstName}
                  onChange={(e) =>
                    setMemberForm((prev) => ({ ...prev, firstName: e.target.value }))
                  }
                />
              </label>
              <label className="block text-sm font-medium">
                Last name
                <input
                  className="mt-1 w-full rounded-md border border-slate-700 bg-slate-900 px-3 py-2 text-sm"
                  type="text"
                  required
                  value={memberForm.lastName}
                  onChange={(e) =>
                    setMemberForm((prev) => ({ ...prev, lastName: e.target.value }))
                  }
                />
              </label>
            </div>
            <button
              type="submit"
              disabled={isPending}
              className="w-full rounded-lg bg-brand px-4 py-2 font-semibold text-brand-foreground transition hover:bg-brand/90 disabled:opacity-50"
            >
              {registerStatus === "success" ? "Registered" : "Register member"}
            </button>
          </form>
          {member ? (
            <p className="text-sm text-emerald-300">
              Member #{member.memberId.slice(0, 8)} on tier {member.tier}
            </p>
          ) : null}
        </FlowCard>

        <FlowCard
          title="2. Fund wallet & reserve reward"
          description="Award welcome points, create a catalog item, and reserve it."
          status={inventoryStatus}
        >
          <div className="space-y-3">
            <button
              type="button"
              onClick={handleAward}
              disabled={disabledAward || isPending}
              className="w-full rounded-lg border border-violet-600 bg-violet-700/40 px-4 py-2 text-sm font-semibold text-violet-100 transition hover:bg-violet-700 disabled:opacity-50"
            >
              Award 150 welcome points
            </button>
            <div className="rounded-lg border border-slate-800 p-3 text-sm text-slate-300">
              <p className="font-semibold">Reward template</p>
              <p>{rewardTemplate.name}</p>
              <p>
                Cost {rewardTemplate.cost} {rewardTemplate.currency} • Inventory {rewardTemplate.inventory}
              </p>
              <div className="mt-2 flex gap-2">
                <button
                  type="button"
                  onClick={handleCreateReward}
                  disabled={isPending}
                  className="rounded-md border border-amber-500/40 px-3 py-1 text-xs font-semibold text-amber-200 transition hover:bg-amber-500/10 disabled:opacity-50"
                >
                  Create reward
                </button>
                <button
                  type="button"
                  onClick={handleReserve}
                  disabled={!canReserve || isPending}
                  className="rounded-md border border-emerald-500/40 px-3 py-1 text-xs font-semibold text-emerald-200 transition hover:bg-emerald-500/10 disabled:opacity-50"
                >
                  Reserve reward
                </button>
              </div>
            </div>
            <label className="block text-sm font-medium">
              Quantity to reserve
              <input
                type="number"
                min={1}
                value={quantity}
                onChange={(e) => setQuantity(Number(e.target.value))}
                className="mt-1 w-full rounded-md border border-slate-700 bg-slate-900 px-3 py-2 text-sm"
              />
            </label>
          </div>
          {reward ? (
            <p className="text-sm text-slate-300">
              Reward ready: {reward.name} (inventory {reward.inventory})
            </p>
          ) : null}
          {reservation ? (
            <div className="rounded-md border border-emerald-900 bg-emerald-500/10 p-3 text-xs text-emerald-100">
              Reserved {reservation.quantity} units • Ledger reservation {reservation.ledgerReservationId.slice(0, 8)}
            </div>
          ) : null}
        </FlowCard>

        <FlowCard
          title="3. Redeem reward"
          description="Capture manually or start the RedeemRewardSaga orchestration."
          status={combinedRedeemStatus}
        >
          <div className="space-y-3">
            <p className="text-sm text-slate-300">
              Reservation expires at <span className="font-mono">{expiresAt}</span>
            </p>
            <button
              type="button"
              onClick={handleRedeem}
              disabled={!canRedeem || isPending}
              className="w-full rounded-lg bg-emerald-500 px-4 py-2 text-sm font-semibold text-emerald-950 transition hover:bg-emerald-400 disabled:opacity-50"
            >
              Capture reservation & redeem
            </button>
            <button
              type="button"
              onClick={handleRedeemWithSaga}
              disabled={!canSagaRedeem || isPending}
              className="w-full rounded-lg border border-indigo-400 px-4 py-2 text-sm font-semibold text-indigo-100 transition hover:bg-indigo-500/10 disabled:opacity-50"
            >
              Redeem via Saga host
            </button>
          </div>
          {redeemStatus === "success" && reservation ? (
            <p className="text-sm text-emerald-300">
              Captured journal {reservation.ledgerReservationId.slice(0, 10)}
            </p>
          ) : null}
          {sagaStatus === "success" && sagaResult ? (
            <div className="rounded-md border border-indigo-900 bg-indigo-500/10 p-3 text-xs text-indigo-100">
              Saga {sagaResult.sagaId.slice(0, 8)} • status {sagaResult.status}
              {sagaResult.captureJournalId ? (
                <p>Capture journal {sagaResult.captureJournalId.slice(0, 8)}</p>
              ) : null}
            </div>
          ) : null}
        </FlowCard>
      </div>

      <section className="rounded-2xl border border-slate-800 bg-slate-900/40 p-6">
        <h2 className="text-lg font-semibold">Activity log</h2>
        <ul className="mt-3 space-y-2 text-sm text-slate-300">
          {messages.length === 0 ? (
            <li className="text-slate-500">No events yet. Complete the flow to see updates.</li>
          ) : (
            messages.map((msg, idx) => (
              <li key={`${msg}-${idx}`} className="font-mono text-xs">
                {msg}
              </li>
            ))
          )}
        </ul>
      </section>
    </main>
  );
}

