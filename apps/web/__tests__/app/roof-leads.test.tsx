// @vitest-environment jsdom
import "./dom-cleanup";
import { beforeAll, describe, expect, it, vi } from "vitest";
import { render, screen, within } from "@testing-library/react";

vi.mock("next/navigation", () => ({
  redirect: (p: string) => { throw new Error(`REDIRECT:${p}`); },
  notFound: () => { throw new Error("NOT_FOUND"); },
  useRouter: () => ({ push: vi.fn() }),
}));
vi.mock("@/components/app/get-token", () => ({ getApiToken: async () => "mock-token" }));

import * as api from "@/lib/api";
import RoofLeadsPage from "@/app/app/roof-leads/page";
import RoofHomePage from "@/app/app/roof-leads/[id]/page";
import { buildRoofSearch, readRoofQuery } from "@/components/app/roof-leads/query";
import { mockNewRoofs, mockRoofHomes } from "@/lib/fixtures";

beforeAll(() => vi.stubEnv("NEXT_PUBLIC_API_MOCK", "1"));

describe("readRoofQuery", () => {
  it("keeps what the page offers and drops the rest", () => {
    expect(readRoofQuery({ zip: "77023", minAge: "20", confidence: "HIGH", q: " pease ", page: "2" })).toEqual({
      tab: "aging", market: undefined, zip: "77023", minAge: 20, confidence: "HIGH", days: undefined, kind: undefined,
      q: "pease", page: 2,
    });
    const odd = readRoofQuery({ tab: "x", zip: "7702", minAge: "17", confidence: "SURE", kind: "YEAR_BUILT", days: "5" });
    expect(odd).toMatchObject({ tab: "aging", zip: undefined, minAge: undefined, confidence: undefined, kind: undefined, days: undefined });
  });

  it("keeps only the filters of the tab in the address", () => {
    expect(buildRoofSearch({ tab: "aging", zip: "77023", minAge: 20, days: 7, kind: "ENTIRE_REROOF" }))
      .toBe("?zip=77023&minAge=20");
    expect(buildRoofSearch({ tab: "new", zip: "77023", minAge: 20, days: 7, kind: "ENTIRE_REROOF", page: 2 }))
      .toBe("?tab=new&zip=77023&days=7&kind=ENTIRE_REROOF&page=2");
    expect(buildRoofSearch({ tab: "aging", page: 1 })).toBe("");
  });
});

describe("Roof leads page", () => {
  it("lists aging roofs with their age, the evidence and the user's note", async () => {
    render(await RoofLeadsPage({ searchParams: Promise.resolve({}) }));

    expect(screen.getByRole("heading", { level: 1, name: "Roof leads" })).toBeInTheDocument();
    const items = screen.getAllByRole("listitem");
    expect(items).toHaveLength(mockRoofHomes.length);
    expect(within(items[1]).getByText("Year built 1938, no later roofing record (HCAD)")).toBeInTheDocument();
    expect(within(items[1]).getByText("88")).toBeInTheDocument();
    expect(within(items[1]).getByRole("button", { name: "My note on this home" })).toHaveTextContent("Knocked or mailed");
    expect(within(items[0]).getByRole("link", { name: "5127 PEASE ST, HOUSTON 77023" }))
      .toHaveAttribute("href", "/app/roof-leads/rh-1");
    expect(screen.getByRole("option", { name: "77023 (5,800)" })).toBeInTheDocument();
    expect(screen.getByText(/A missing record does not prove an old roof/)).toBeInTheDocument();
  });

  it("sends the aging filters to the API", async () => {
    const spy = vi.spyOn(api, "getRoofHomes");
    render(await RoofLeadsPage({ searchParams: Promise.resolve({ zip: "77023", minAge: "20" }) }));
    expect(spy).toHaveBeenCalledWith(expect.objectContaining({ tab: "aging", zip: "77023", minAge: 20 }), "mock-token");
    spy.mockRestore();
  });

  it("lists new roofs with the contractor on the permit", async () => {
    render(await RoofLeadsPage({ searchParams: Promise.resolve({ tab: "new" }) }));

    const items = screen.getAllByRole("listitem");
    expect(items).toHaveLength(mockNewRoofs.length);
    expect(within(items[0]).getByText("APOLLO ROOFING")).toBeInTheDocument();
    expect(within(items[0]).getByText("Entire re-roof")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "New roofs" })).toHaveAttribute("aria-current", "page");
  });

  it("says so when roof leads are not open to the account", async () => {
    const spy = vi.spyOn(api, "getRoofOverview").mockRejectedValue(new api.ApiError("Roof leads are not open to this account", 403));
    render(await RoofLeadsPage({ searchParams: Promise.resolve({}) }));
    expect(screen.getByText(/not open to this account yet/)).toBeInTheDocument();
    spy.mockRestore();
  });
});

describe("Roof home page", () => {
  it("shows every roofing record and why the home scores what it does", async () => {
    render(await RoofHomePage({ params: Promise.resolve({ id: "rh-1" }) }));

    expect(screen.getByRole("heading", { level: 1, name: "5127 PEASE ST, HOUSTON 77023" })).toBeInTheDocument();
    expect(screen.getAllByText("Roofing permit 2006-05-05 (HCAD permit record 061-1028209-0121320090021)").length).toBeGreaterThan(0);
    expect(screen.getByText("Roof dated 2006-05-05: 20 years old")).toBeInTheDocument();
    expect(screen.getByText("20 years (from 2006-05-05)")).toBeInTheDocument();
  });

  it("is not found for a home the API does not serve", async () => {
    await expect(RoofHomePage({ params: Promise.resolve({ id: "nope" }) })).rejects.toThrow("NOT_FOUND");
  });
});
