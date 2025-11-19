const LEDGER_API = process.env.NEXT_PUBLIC_LEDGER_API_BASE ?? "http://localhost:5088";
const SAGA_API = process.env.NEXT_PUBLIC_SAGA_API_BASE ?? "http://localhost:5075";

const defaultHeaders = (key: string) => ({
  "Content-Type": "application/json",
  "idempotency-key": key,
  "x-correlation-id": crypto.randomUUID()
});

async function handleResponse<T>(response: Response): Promise<T> {
  if (!response.ok) {
    const body = await response.text();
    throw new Error(body || response.statusText);
  }

  return (await response.json()) as T;
}

export type JournalEntryDto = {
  journalId: string;
  reference: string;
  currency: string;
  totalAmount: number;
  postedAt: string;
};

export type SagaInstanceDto = {
  sagaId: string;
  status: string;
  memberId: string;
  rewardId: string;
  quantity: number;
  reservationId?: string;
  captureJournalId?: string;
  lastError?: string;
  createdAt: string;
  updatedAt?: string;
};

export async function manualMint(
  payload: { memberId: string; amount: number; currency: string; reason: string },
  idempotencyKey: string
): Promise<JournalEntryDto> {
  const response = await fetch(`${LEDGER_API}/ledger/mint`, {
    method: "POST",
    headers: defaultHeaders(idempotencyKey),
    body: JSON.stringify(payload)
  });

  return handleResponse<JournalEntryDto>(response);
}

export async function captureReservation(reservationId: string, idempotencyKey: string) {
  const response = await fetch(`${LEDGER_API}/ledger/reservations/${reservationId}/capture`, {
    method: "POST",
    headers: defaultHeaders(idempotencyKey)
  });

  return handleResponse<JournalEntryDto>(response);
}

export async function fetchRecentSagas(): Promise<SagaInstanceDto[]> {
  const response = await fetch(`${SAGA_API}/sagas`, {
    cache: "no-store",
    headers: { "Content-Type": "application/json" }
  });
  return handleResponse<SagaInstanceDto[]>(response);
}

