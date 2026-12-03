// @vitest-environment jsdom
import "./dom-cleanup";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen } from "@testing-library/react";

const getBusinessListings = vi.hoisted(() => vi.fn());
vi.mock("@/components/app/use-api-token", () => ({ useApiToken: () => async () => "token-1" }));
vi.mock("@/lib/api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/api")>()),
  getBusinessListings,
}));

import { ApiError } from "@/lib/api";
import { BusinessListingLookup } from "@/components/app/early-projects/business-listing";

beforeEach(() => vi.clearAllMocks());

describe("BusinessListingLookup", () => {
  it("looks nothing up until asked, then shows the listing with a caution", async () => {
    getBusinessListings.mockResolvedValue({
      searchedFor: "M&M ELECTRIC",
      listings: [{ name: "M&M Electric", address: "1 Main St, Detroit, MI", phone: "(313) 555-0100", website: "https://mm.example", mapsUrl: null }],
    });
    render(<BusinessListingLookup projectId="p-1" name="M&M ELECTRIC" />);
    expect(getBusinessListings).not.toHaveBeenCalled();

    fireEvent.click(screen.getByRole("button", { name: "Find business phone" }));

    expect(await screen.findByRole("link", { name: "(313) 555-0100" })).toHaveAttribute("href", "tel:3135550100");
    expect(getBusinessListings).toHaveBeenCalledWith("p-1", "M&M ELECTRIC", "token-1");
    expect(screen.getByText(/Check it is the same business/)).toBeInTheDocument();
  });

  it("says so when no listing is found", async () => {
    getBusinessListings.mockResolvedValue({ searchedFor: "Acme LLC", listings: [] });
    render(<BusinessListingLookup projectId="p-1" name="Acme LLC" />);
    fireEvent.click(screen.getByRole("button", { name: "Find business phone" }));

    expect(await screen.findByText("No business listing found under this name.")).toBeInTheDocument();
  });

  it("shows the API's reason and lets the user try again", async () => {
    getBusinessListings.mockRejectedValue(new ApiError("Business listings have reached today's limit. Try again tomorrow.", 429));
    render(<BusinessListingLookup projectId="p-1" name="Acme LLC" />);
    fireEvent.click(screen.getByRole("button", { name: "Find business phone" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(/today's limit/);
    expect(screen.getByRole("button", { name: "Find business phone" })).toBeEnabled();
  });
});
