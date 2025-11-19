import clsx from "clsx";

export type StatusState = "healthy" | "degraded" | "down";

const styles: Record<StatusState, string> = {
  healthy: "bg-ok/20 text-ok border-ok/40",
  degraded: "bg-warn/20 text-warn border-warn/40",
  down: "bg-fail/20 text-fail border-fail/40"
};

export function StatusPill({ state }: { state: StatusState }) {
  return (
    <span
      aria-label={`status-${state}`}
      className={clsx(
        "inline-flex items-center rounded-full border px-3 py-1 text-xs font-semibold uppercase tracking-wide",
        styles[state]
      )}
    >
      {state}
    </span>
  );
}

