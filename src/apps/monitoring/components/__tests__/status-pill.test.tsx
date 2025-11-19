import { render, screen } from "@testing-library/react";
import { StatusPill } from "../status-pill";

describe("StatusPill", () => {
  it("renders with the correct label", () => {
    render(<StatusPill state="healthy" />);
    expect(screen.getByLabelText("status-healthy")).toHaveTextContent("healthy");
  });
});

