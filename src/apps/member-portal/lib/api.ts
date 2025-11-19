const MEMBER_API = process.env.NEXT_PUBLIC_MEMBER_API_BASE ?? "http://localhost:5010";
const REWARDS_API = process.env.NEXT_PUBLIC_REWARDS_API_BASE ?? "http://localhost:5055";
const SAGA_API = process.env.NEXT_PUBLIC_SAGA_API_BASE ?? "http://localhost:5075";
const LEDGER_API = process.env.NEXT_PUBLIC_LEDGER_API_BASE ?? "http://localhost:5088";

const defaultHeaders = (idempotencyKey: string) => ({
  "Content-Type": "application/json",
  "idempotency-key": idempotencyKey
});

async function handleResponse<T>(response: Response): Promise<T> {
  if (!response.ok) {
    const message = await response.text();
    throw new Error(message || response.statusText);
  }

  return (await response.json()) as T;
}

export type MemberDto = {
  memberId: string;
  email: string;
  firstName: string;
  lastName: string;
  tier: string;
  referralCode: string;
};

export type RewardDto = {
  rewardId: string;
  name: string;
  inventory: number;
  cost: number;
  currency: string;
  createdAt: string;
};

export type RewardReservationDto = {
  reservationId: string;
  rewardId: string;
  memberId: string;
  quantity: number;
  totalCost: number;
  currency: string;
  ledgerReservationId: string;
  status: string;
};

export type RewardRedemptionDto = {
  reservationId: string;
  rewardId: string;
  memberId: string;
  ledgerReservationId: string;
  captureJournalId: string;
  redeemedAt: string;
};

export type SagaResultDto = {
  sagaId: string;
  status: string;
  memberId: string;
  rewardId: string;
  quantity: number;
  reservationId?: string;
  captureJournalId?: string;
  lastError?: string;
  createdAt: string;
};

export async function registerMember(
  payload: Pick<MemberDto, "email" | "firstName" | "lastName">,
  idempotencyKey: string
): Promise<MemberDto> {
  const response = await fetch(`${MEMBER_API}/members`, {
    method: "POST",
    headers: defaultHeaders(idempotencyKey),
    body: JSON.stringify(payload)
  });

  return handleResponse<MemberDto>(response);
}

export async function awardWelcomeBonus(
  memberId: string,
  amount: number,
  idempotencyKey: string
) {
  const response = await fetch(`${MEMBER_API}/members/${memberId}/awards`, {
    method: "POST",
    headers: defaultHeaders(idempotencyKey),
    body: JSON.stringify({
      amount,
      currency: "POINT",
      campaignId: crypto.randomUUID(),
      reason: "member-portal"
    })
  });

  return handleResponse(response);
}

export async function createReward(
  payload: Pick<RewardDto, "name" | "inventory" | "cost" | "currency">,
  idempotencyKey: string
): Promise<RewardDto> {
  const response = await fetch(`${REWARDS_API}/rewards`, {
    method: "POST",
    headers: defaultHeaders(idempotencyKey),
    body: JSON.stringify(payload)
  });

  return handleResponse<RewardDto>(response);
}

export async function reserveReward(
  rewardId: string,
  payload: { memberId: string; quantity: number; reason: string; expiresAt: string },
  idempotencyKey: string
): Promise<RewardReservationDto> {
  const response = await fetch(`${REWARDS_API}/rewards/${rewardId}/reservations`, {
    method: "POST",
    headers: defaultHeaders(idempotencyKey),
    body: JSON.stringify(payload)
  });

  return handleResponse<RewardReservationDto>(response);
}

export async function redeemReward(reservationId: string, idempotencyKey: string) {
  const response = await fetch(`${REWARDS_API}/reservations/${reservationId}/redeem`, {
    method: "POST",
    headers: defaultHeaders(idempotencyKey)
  });

  return handleResponse<RewardRedemptionDto>(response);
}

export async function startRedeemSaga(
  payload: { memberId: string; rewardId: string; quantity: number; reason: string },
  idempotencyKey: string
): Promise<SagaResultDto> {
  const response = await fetch(`${SAGA_API}/sagas/redeem`, {
    method: "POST",
    headers: defaultHeaders(idempotencyKey),
    body: JSON.stringify(payload)
  });

  return handleResponse<SagaResultDto>(response);
}

export async function fetchWalletBalance(memberId: string, currency: string = "POINT"): Promise<number> {
  const response = await fetch(`${LEDGER_API}/ledger/accounts/${memberId}/balance?currency=${currency}`);
  const data = await handleResponse<{ balance: number; currency: string }>(response);
  return data.balance;
}

