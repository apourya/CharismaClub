import { render, screen } from "@testing-library/react";
import { FlowCard } from "../flow-card";

describe("FlowCard", () => {
  it("renders title, description, and children", () => {
    render(
      <FlowCard title="Step 1" description="Do the thing">
        <p>child</p>
      </FlowCard>
    );

    expect(screen.getByText("Step 1")).toBeInTheDocument();
    expect(screen.getByText("Do the thing")).toBeInTheDocument();
    expect(screen.getByText("child")).toBeInTheDocument();
    expect(screen.getByLabelText("status-idle")).toHaveTextContent("idle");
  });

  it("shows success status styling", () => {
    render(
      <FlowCard title="Done" description="Completed" status="success">
        content
      </FlowCard>
    );

    const badge = screen.getByLabelText("status-success");
    expect(badge).toHaveTextContent("success");
    expect(badge.className).toMatch(/bg-emerald-500/);
  });
});

