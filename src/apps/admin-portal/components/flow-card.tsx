import { ReactNode } from "react";
import clsx from "clsx";

const statusMap = {
  idle: "bg-slate-700 text-slate-200",
  success: "bg-emerald-500 text-emerald-950",
  error: "bg-rose-500 text-rose-950"
} as const;

export type FlowCardStatus = keyof typeof statusMap;

type FlowCardProps = {
  title: string;
  subtitle: string;
  status?: FlowCardStatus;
  children: ReactNode;
};

export function FlowCard({ title, subtitle, status = "idle", children }: FlowCardProps) {
  return (
    <section className="rounded-2xl border border-slate-800 bg-slate-900/60 p-6 shadow-2xl shadow-black/20">
      <header className="mb-4 flex items-center justify-between">
        <div>
          <h2 className="text-lg font-semibold">{title}</h2>
          <p className="text-sm text-slate-400">{subtitle}</p>
        </div>
        <span
          aria-label={`status-${status}`}
          className={clsx(
            "rounded-full px-3 py-1 text-xs font-semibold uppercase tracking-wide",
            statusMap[status]
          )}
        >
          {status}
        </span>
      </header>
      <div className="space-y-4">{children}</div>
    </section>
  );
}

