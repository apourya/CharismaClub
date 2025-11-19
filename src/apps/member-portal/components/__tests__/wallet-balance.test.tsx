import { describe, it, expect, vi } from "vitest";
import { render, screen, waitFor } from "@testing-library/react";
import { WalletBalance } from "../wallet-balance";

// Mock the API
vi.mock("@/lib/api", () => ({
  fetchWalletBalance: vi.fn().mockResolvedValue(150),
}));

describe("WalletBalance", () => {
  it("should display wallet balance", async () => {
    render(<WalletBalance memberId="test-member-id" currency="POINT" />);
    
    await waitFor(() => {
      expect(screen.getByText(/150/)).toBeInTheDocument();
      expect(screen.getByText(/POINT/)).toBeInTheDocument();
    });
  });

  it("should show loading state initially", () => {
    render(<WalletBalance memberId="test-member-id" />);
    expect(screen.getByText(/Loading balance/)).toBeInTheDocument();
  });
});

