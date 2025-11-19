import { render, screen } from "@testing-library/react";
import { FlowCard } from "../flow-card";

describe("Admin FlowCard", () => {
  it("shows title, subtitle, and status", () => {
    render(
      <FlowCard title="Manual Mint" subtitle="Adjust balance" status="success">
        body
      </FlowCard>
    );

    expect(screen.getByText("Manual Mint")).toBeInTheDocument();
    expect(screen.getByText("Adjust balance")).toBeInTheDocument();
    expect(screen.getByLabelText("status-success")).toHaveTextContent("success");
  });
});

