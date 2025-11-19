import type { Meta, StoryObj } from "@storybook/react";
import { WalletBalance } from "./wallet-balance";

const meta: Meta<typeof WalletBalance> = {
  title: "Components/WalletBalance",
  component: WalletBalance,
  parameters: {
    layout: "centered",
  },
  tags: ["autodocs"],
};

export default meta;
type Story = StoryObj<typeof WalletBalance>;

export const Default: Story = {
  args: {
    memberId: "00000000-0000-0000-0000-000000000001",
    currency: "POINT",
  },
};

export const Loading: Story = {
  args: {
    memberId: "00000000-0000-0000-0000-000000000001",
    currency: "POINT",
  },
  parameters: {
    mockData: [
      {
        url: "http://localhost:5088/ledger/accounts/*/balance",
        method: "GET",
        delay: 2000,
        response: { balance: 150 },
      },
    ],
  },
};

