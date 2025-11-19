import type { Config } from "tailwindcss";

const config: Config = {
  content: ["./app/**/*.{ts,tsx}", "./components/**/*.{ts,tsx}"],
  theme: {
    extend: {
      colors: {
        ok: "#22c55e",
        warn: "#f97316",
        fail: "#ef4444"
      }
    }
  },
  plugins: []
};

export default config;

