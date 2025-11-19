import '../styles/globals.css';
import type { ReactNode } from 'react';

export default function RootLayout({ children }: { children: ReactNode }) {
  return (
    <html lang="en">
      <body>
        <nav className="bg-gray-100 p-4 flex gap-4">
          <a href="/">Home</a>
          <a href="/monitoring">Monitoring</a>
          <a href="/monitoring/services">Services</a>
        </nav>
        <main>{children}</main>
      </body>
    </html>
  );
}
