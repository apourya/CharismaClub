import type { Metadata } from "next";
import "./globals.css";

export const metadata: Metadata = {
  title: "Charisma Monitoring UI",
  description: "Service health, outbox backlog, and observability shortcuts."
};

export default function RootLayout({ children }: { children: React.ReactNode }) {
  return (
    <html lang="en">
      <body className="bg-slate-950 text-slate-100 antialiased">{children}</body>
    </html>
  );
}

