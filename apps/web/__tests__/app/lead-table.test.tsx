// @vitest-environment jsdom
import "./dom-cleanup";
import { describe, expect, it } from "vitest";
import { render, screen, within } from "@testing-library/react";
import type { LeadSummary } from "@permittorch/types";
import { LeadTable } from "@/components/app/leads/lead-table";
import { FreshnessLine } from "@/components/app/leads/freshness-line";

const HOURS = 3_600_000;
const lead = (overrides: Partial<LeadSummary>): LeadSummary => ({
  id: "lead-x", score: 92, title: "Warehouse Fire Sprinkler System",
  address: "8811 Katy Fwy", city: "Houston", state: "TX",
  category: "FIRE_SPRINKLER", permitType: "Fire Protection Sprinkler", status: "NEW",
  filedDate: new Date(Date.now() - 48 * HOURS).toISOString(),
  estimatedValue: 1850000,
  reason: "Large commercial build-out in west Houston.", isNew: true,
  contractorStatus: null, firstSeenAt: null, myOutcome: null,
  ...overrides,
});

describe("LeadTable", () => {
  it("shows the issue date, and says it is one, when the source has no filing date", () => {
    const issued = new Date(Date.now() - 72 * HOURS).toISOString();
    render(<LeadTable leads={[lead({ filedDate: null, issuedDate: issued })]} />);
    expect(screen.getByText("Issued 3 days ago")).toBeInTheDocument();
    expect(screen.getByRole("columnheader", { name: "Filed or issued" })).toBeInTheDocument();
  });

  it("prefers the filing date and never labels it issued", () => {
    render(<LeadTable leads={[lead({ issuedDate: new Date().toISOString() })]} />);
    expect(screen.getByText("2 days ago")).toBeInTheDocument();
    expect(screen.queryByText(/^Issued/)).not.toBeInTheDocument();
  });

  it("does not repeat the title underneath it", () => {
    render(<LeadTable leads={[lead({ title: "Fire Sprinkler", permitType: "fire_sprinkler" })]} />);
    expect(screen.getAllByText(/^fire sprinkler$/i)).toHaveLength(1);
  });

  it("words the permit type under a title that says something else", () => {
    render(<LeadTable leads={[lead({ permitType: "fire_sprinkler" })]} />);
    expect(screen.getByText("Fire sprinkler")).toBeInTheDocument();
  });

  it("renders score badge, title, address, relative date, value, and reason", () => {
    render(<LeadTable leads={[lead({})]} />);
    expect(screen.getByTestId("score-badge")).toHaveTextContent("92");
    expect(screen.getByText("Warehouse Fire Sprinkler System")).toBeInTheDocument();
    expect(screen.getByText(/8811 Katy Fwy/)).toBeInTheDocument();
    expect(screen.getByText("2 days ago")).toBeInTheDocument();
    expect(screen.getByText("$1.85M")).toBeInTheDocument();
    expect(screen.getByText("Large commercial build-out in west Houston.")).toBeInTheDocument();
  });

  it.each([false, true])("adds a 'First seen' line under the filed date when known (compact %s)", (compact) => {
    render(<LeadTable compact={compact} leads={[
      lead({ id: "seen", title: "Seen", firstSeenAt: "2026-10-03T14:00:00Z" }),
      lead({ id: "unseen", title: "Unseen", firstSeenAt: null }),
    ]} />);
    const seen = screen.getByRole("link", { name: "Seen" }).closest("tr")!;
    expect(within(seen).getByText("First seen Oct 3, 2026")).toBeInTheDocument();
    const unseen = screen.getByRole("link", { name: "Unseen" }).closest("tr")!;
    expect(within(unseen).queryByText(/First seen/)).not.toBeInTheDocument();
  });

  it("shows a New badge only when isNew", () => {
    const { rerender } = render(<LeadTable leads={[lead({ isNew: true })]} />);
    expect(screen.getByText("New")).toBeInTheDocument();
    rerender(<LeadTable leads={[lead({ isNew: false, status: "ACTIVE" })]} />);
    expect(screen.queryByText("New")).not.toBeInTheDocument();
  });

  it("renders em dashes for null value and links the row to the detail page", () => {
    render(<LeadTable leads={[lead({ estimatedValue: null, id: "lead-9" })]} />);
    expect(screen.getByText("—")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: /Warehouse Fire Sprinkler System/ }))
      .toHaveAttribute("href", "/app/leads/lead-9");
  });

  it("reserves room in the score column for the widest tag, so tagging a lead does not shift the table", () => {
    render(<LeadTable leads={[lead({})]} />);
    const cell = screen.getByRole("button", { name: "Lead outcome" }).closest("td");
    expect(cell).toHaveClass("min-w-36");
  });

  it("renders the empty state when no leads match", () => {
    render(<LeadTable leads={[]} />);
    expect(screen.getByText("No leads match these filters")).toBeInTheDocument();
  });
});

describe("FreshnessLine", () => {
  it("renders honest freshness and an unknown state", () => {
    const { rerender } = render(
      <FreshnessLine freshness={{ lastUpdatedAt: new Date(Date.now() - 12 * 60_000).toISOString() }} />,
    );
    expect(screen.getByText("Updated 12 minutes ago")).toBeInTheDocument();
    rerender(<FreshnessLine freshness={{ lastUpdatedAt: null }} />);
    expect(screen.getByText("Freshness unknown")).toBeInTheDocument();
  });
});

import { LeadsPagination, pageWindow } from "@/components/app/leads/pagination";

describe("FreshnessLine staleness", () => {
  it("flags data older than a day as possibly stale instead of presenting it as current", () => {
    render(<FreshnessLine freshness={{ lastUpdatedAt: new Date(Date.now() - 3 * 24 * HOURS).toISOString() }} />);
    expect(screen.getByText(/Updated 3 days ago/)).toBeInTheDocument();
    expect(screen.getByText(/Data may be stale/)).toBeInTheDocument();
  });

  it("switches to stale once data is more than a day old", () => {
    const { rerender } = render(
      <FreshnessLine freshness={{ lastUpdatedAt: new Date(Date.now() - 23 * HOURS).toISOString() }} />,
    );
    expect(screen.queryByText(/Data may be stale/)).not.toBeInTheDocument();
    rerender(<FreshnessLine freshness={{ lastUpdatedAt: new Date(Date.now() - 25 * HOURS).toISOString() }} />);
    expect(screen.getByText(/Data may be stale/)).toBeInTheDocument();
  });
});

describe("pageWindow", () => {
  it("returns every page when there are few", () => {
    expect(pageWindow(1, 3)).toEqual([1, 2, 3]);
  });
  it("collapses distant pages into gaps around the current page", () => {
    expect(pageWindow(1, 26)).toEqual([1, 2, "gap", 26]);
    expect(pageWindow(10, 26)).toEqual([1, "gap", 9, 10, 11, "gap", 26]);
    expect(pageWindow(26, 26)).toEqual([1, "gap", 25, 26]);
  });
});

describe("LeadsPagination", () => {
  it("uses the page size the API returned, not the requested one", () => {
    render(<LeadsPagination query={{ page: 2 }} page={2} pageSize={10} total={25} />);
    expect(screen.getByText("Showing 11 to 20 of 25 results")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Page 3" })).toHaveAttribute("href", "/app/leads?page=3");
  });

  it("clamps an out-of-range page so the range is never nonsense", () => {
    render(<LeadsPagination query={{ page: 9 }} page={9} pageSize={25} total={30} />);
    expect(screen.getByText("Showing 26 to 30 of 30 results")).toBeInTheDocument();
    expect(screen.getByText("2")).toHaveAttribute("aria-current", "page");
  });

  it("summarises the range and disables prev on the first page", () => {
    render(<LeadsPagination query={{ category: "FIRE_ALARM" }} page={1} pageSize={25} total={60} />);
    expect(screen.getByText("Showing 1 to 25 of 60 results")).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Previous page" })).not.toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Next page" }))
      .toHaveAttribute("href", "/app/leads?category=FIRE_ALARM&page=2");
    expect(screen.getByRole("link", { name: "Page 3" }))
      .toHaveAttribute("href", "/app/leads?category=FIRE_ALARM&page=3");
    expect(screen.getByText("1")).toHaveAttribute("aria-current", "page");
  });

  it("links page 1 without a page param and handles an empty result", () => {
    const { rerender } = render(<LeadsPagination query={{ page: 3 }} page={3} pageSize={25} total={60} />);
    expect(screen.getByRole("link", { name: "Previous page" })).toHaveAttribute("href", "/app/leads?page=2");
    expect(screen.getByRole("link", { name: "Page 1" })).toHaveAttribute("href", "/app/leads");
    rerender(<LeadsPagination query={{}} page={1} pageSize={25} total={0} />);
    expect(screen.getByText("No results")).toBeInTheDocument();
  });
});

describe("LeadTable compact", () => {
  it("drops the reason column", () => {
    render(<LeadTable leads={[lead({})]} compact />);
    expect(screen.queryByText("Why this matters")).not.toBeInTheDocument();
    expect(screen.queryByText("Large commercial build-out in west Houston.")).not.toBeInTheDocument();
  });
});

describe("LeadTable contractor status", () => {
  it("badges a lead whose permit names a fire contractor, in full and compact layouts", () => {
    const { rerender } = render(<LeadTable leads={[lead({ contractorStatus: "FIRE_CONTRACTOR_NAMED" })]} />);
    expect(screen.getByText("Fire contractor on permit")).toBeInTheDocument();
    rerender(<LeadTable leads={[lead({ contractorStatus: "FIRE_CONTRACTOR_NAMED" })]} compact />);
    expect(screen.getByText("Fire contractor on permit")).toBeInTheDocument();
  });

  it("shows no contractor badge for other statuses or an unassessed lead", () => {
    const { rerender } = render(<LeadTable leads={[lead({ contractorStatus: null })]} />);
    expect(screen.queryByText("Fire contractor on permit")).not.toBeInTheDocument();
    rerender(<LeadTable leads={[lead({ contractorStatus: "NO_CONTRACTOR_LISTED" })]} />);
    expect(screen.queryByText("Fire contractor on permit")).not.toBeInTheDocument();
    rerender(<LeadTable leads={[lead({ contractorStatus: "OTHER_CONTRACTOR_NAMED" })]} />);
    expect(screen.queryByText("Fire contractor on permit")).not.toBeInTheDocument();
  });
});

describe("FreshnessLine with a monthly market", () => {
  const monthly = [{ marketName: "Central New Jersey (Middlesex, Somerset & Union counties)", dataThrough: "2026-08-07T00:00:00Z" }];

  it("describes a monthly market by its data date, never by a run time", () => {
    render(<FreshnessLine freshness={{ lastUpdatedAt: null, monthlyData: monthly }} />);
    expect(screen.getByText(
      "Central New Jersey (Middlesex, Somerset & Union counties): data through Aug 7, 2026, published monthly",
    )).toBeInTheDocument();
    expect(screen.queryByText(/Updated/)).not.toBeInTheDocument();
    expect(screen.queryByText("Freshness unknown")).not.toBeInTheDocument();
  });

  it("keeps the daily run time beside it for the daily markets in view", () => {
    render(<FreshnessLine freshness={{ lastUpdatedAt: new Date(Date.now() - 12 * 60_000).toISOString(), monthlyData: monthly }} />);
    expect(screen.getByText("Updated 12 minutes ago")).toBeInTheDocument();
    expect(screen.getByText(/data through Aug 7, 2026, published monthly/)).toBeInTheDocument();
  });
});
