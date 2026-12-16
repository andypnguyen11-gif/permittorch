// @vitest-environment jsdom
import "./dom-cleanup";
import { beforeAll, describe, expect, it, vi } from "vitest";
import { render, screen, within } from "@testing-library/react";

vi.mock("next/navigation", () => ({
  redirect: (p: string) => { throw new Error(`REDIRECT:${p}`); },
  notFound: () => { throw new Error("NOT_FOUND"); },
}));
vi.mock("@/components/app/get-token", () => ({ getApiToken: async () => "mock-token" }));

import * as api from "@/lib/api";
import EarlyProjectsPage from "@/app/app/early-projects/page";
import EarlyProjectPage from "@/app/app/early-projects/[id]/page";
import { buildEarlyProjectsSearch, readEarlyProjectsQuery } from "@/components/app/early-projects/query";
import { mockEarlyProjects, mockHousingProject } from "@/lib/fixtures";

beforeAll(() => vi.stubEnv("NEXT_PUBLIC_API_MOCK", "1"));

describe("readEarlyProjectsQuery", () => {
  it("keeps what the page offers and drops the rest", () => {
    expect(readEarlyProjectsQuery({ kind: "FIRE", city: " Livonia ", q: "apartments", page: "3" }))
      .toEqual({ kind: undefined, city: "Livonia", q: "apartments", page: 3 });
    expect(readEarlyProjectsQuery({ kind: "PLANNING_CASE", page: "abc", q: "" }))
      .toEqual({ kind: "PLANNING_CASE", city: undefined, q: undefined, page: undefined });
  });

  it("offers the state housing projects as a kind", () => {
    expect(readEarlyProjectsQuery({ kind: "HOUSING_CREDIT" }).kind).toBe("HOUSING_CREDIT");
  });

  it("cuts over-long text so the API never refuses a hand-edited link", () => {
    const query = readEarlyProjectsQuery({ q: "a".repeat(500), city: "b".repeat(500) });
    expect(query.q).toHaveLength(200);
    expect(query.city).toHaveLength(100);
  });

  it("round-trips through the address bar", () => {
    expect(buildEarlyProjectsSearch({ kind: "PLANNING_CASE", city: "Livonia", q: "site plan", page: 2 }))
      .toBe("?kind=PLANNING_CASE&city=Livonia&q=site+plan&page=2");
    expect(buildEarlyProjectsSearch({ page: 1 })).toBe("");
  });
});

describe("Early projects page", () => {
  it("lists projects with the stage, place and the names the record states", async () => {
    render(await EarlyProjectsPage({ searchParams: Promise.resolve({}) }));

    expect(screen.getByRole("heading", { level: 1, name: "Early projects" })).toBeInTheDocument();
    const items = screen.getAllByRole("listitem");
    expect(items).toHaveLength(mockEarlyProjects.length);
    const planning = items[1];
    expect(within(planning).getByText("On the Planning Commission agenda for Dec 8, 2026")).toBeInTheDocument();
    expect(within(planning).getByText("19900 Test Road, Livonia, MI")).toBeInTheDocument();
    expect(within(planning).getByText("Applicant: Test Applicant · Owner: Test Towers LLC")).toBeInTheDocument();
    expect(within(planning).getByRole("link", { name: /Site plan approval/ })).toHaveAttribute("href", "/app/early-projects/ep-2");
    expect(within(items[2]).getByText("Parcel taxpayer: TEST HOLDINGS LLC · Trade permit contractor: Test Electric Inc")).toBeInTheDocument();
    expect(within(items[0]).getByText("New")).toBeInTheDocument();
    expect(within(planning).queryByText("New")).not.toBeInTheDocument();
  });

  it("offers the cities the API reports and sends the filters to the API", async () => {
    const spy = vi.spyOn(api, "getEarlyProjects");
    render(await EarlyProjectsPage({ searchParams: Promise.resolve({ city: "Livonia", kind: "PLANNING_CASE" }) }));

    expect(spy).toHaveBeenCalledWith({ kind: "PLANNING_CASE", city: "Livonia", q: undefined, page: undefined }, "mock-token");
    expect(screen.getAllByRole("listitem")).toHaveLength(1);
    expect(screen.getByRole("option", { name: "Livonia (1)" })).toBeInTheDocument();
    spy.mockRestore();
  });

  it("says so when nothing matches", async () => {
    render(await EarlyProjectsPage({ searchParams: Promise.resolve({ q: "zzzz-no-such-project" }) }));
    expect(screen.getByText("No early projects match these filters.")).toBeInTheDocument();
  });
});

describe("Early project detail page", () => {
  it("shows the record, its named parties, the score signals and safe outbound links", async () => {
    render(await EarlyProjectPage({ params: Promise.resolve({ id: "ep-2" }) }));

    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("Site plan approval");
    expect(within(screen.getByRole("region", { name: "Names" })).getByText("Test Towers LLC")).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: /Open the parcel record/ })).not.toBeInTheDocument();
    expect(screen.getByText("Why this is a 75")).toBeInTheDocument();
    const record = screen.getByRole("link", { name: /Open the public record/ });
    expect(record).toHaveAttribute("href", "https://example.gov/event/1");
    expect(record).toHaveAttribute("rel", "noopener noreferrer");
    expect(screen.getByRole("link", { name: /Open the agenda document/ })).toBeInTheDocument();
  });

  it("says a record names nobody rather than leaving the card empty", async () => {
    render(await EarlyProjectPage({ params: Promise.resolve({ id: "ep-1" }) }));
    expect(screen.getByText("This record names no applicant or owner.")).toBeInTheDocument();
  });

  it("labels a parcel taxpayer as that and says the application names no one", async () => {
    render(await EarlyProjectPage({ params: Promise.resolve({ id: "ep-3" }) }));
    const names = within(screen.getByRole("region", { name: "Names" }));
    expect(names.getByText("TEST HOLDINGS LLC")).toBeInTheDocument();
    expect(names.getByText("Parcel taxpayer")).toBeInTheDocument();
    const parcel = names.getByRole("link", { name: /Open the parcel record/ });
    expect(parcel).toHaveAttribute("href", "https://example.gov/parcel/1");
    expect(parcel).toHaveAttribute("rel", "noopener noreferrer");
    expect(screen.getByText(/The application itself names no one/)).toBeInTheDocument();
    expect(names.getByText("Test Electric Inc")).toBeInTheDocument();
    expect(names.getByText("Electrical Permit ELE2026-00002, issued 2026-10-06")).toBeInTheDocument();
    expect(names.getByRole("link", { name: /Open the permit/ })).toHaveAttribute("href", "https://example.gov/permit/ELE-1");
    expect(screen.getByText(/may be for a different job at the address/)).toBeInTheDocument();
  });

  it("lists the contact lookups as safe outbound links with their hints", async () => {
    render(await EarlyProjectPage({ params: Promise.resolve({ id: "ep-2" }) }));
    expect(screen.getByText("How to reach them")).toBeInTheDocument();
    const search = screen.getByRole("link", { name: /Search the web for Test Applicant/ });
    expect(search).toHaveAttribute("href", "https://www.google.com/search?q=%22Test%20Applicant%22%20Livonia%20MI");
    expect(search).toHaveAttribute("target", "_blank");
    expect(search).toHaveAttribute("rel", "noopener noreferrer");
    expect(screen.getByText(/usually gives a phone and email/)).toBeInTheDocument();
    expect(screen.getByText(/PermitTorch does not check or store/)).toBeInTheDocument();
  });

  it("leaves the lookups card out when the API sends none", async () => {
    render(await EarlyProjectPage({ params: Promise.resolve({ id: "ep-1" }) }));
    expect(screen.queryByText("How to reach them")).not.toBeInTheDocument();
  });

  it("leads with who to call, in the API's order, each with what the record shows", async () => {
    render(await EarlyProjectPage({ params: Promise.resolve({ id: "ep-3" }) }));

    const card = screen.getByRole("region", { name: "Who to call" });
    const rows = within(card).getAllByRole("listitem");
    expect(rows).toHaveLength(2);
    expect(within(rows[0]).getByText("Test Electric Inc")).toBeInTheDocument();
    expect(within(rows[0]).getByText("Trade permit contractor · Electrical Permit ELE2026-00002, issued 2026-10-06")).toBeInTheDocument();
    expect(within(rows[0]).getByText(/A contractor on site can usually say who is running the work/)).toBeInTheDocument();
    expect(within(rows[0]).getByRole("button", { name: "Find business phone" })).toBeInTheDocument();
    expect(within(rows[1]).getByText("TEST HOLDINGS LLC")).toBeInTheDocument();
    expect(within(rows[1]).queryByRole("button", { name: "Find business phone" })).not.toBeInTheDocument();
    // The lookup is offered once, where the name is first shown.
    expect(screen.getAllByRole("button", { name: "Find business phone" })).toHaveLength(1);
    // The card comes before the record itself.
    const regions = screen.getAllByRole("region").map((region) => region.getAttribute("aria-labelledby"));
    expect(regions.indexOf(card.getAttribute("aria-labelledby")))
      .toBeLessThan(regions.indexOf(screen.getByRole("region", { name: "What the record says" }).getAttribute("aria-labelledby")));
  });

  it("gives the phone the state's list prints as a call link, with the list it came from", async () => {
    const spy = vi.spyOn(api, "getEarlyProject").mockResolvedValue(mockHousingProject);
    render(await EarlyProjectPage({ params: Promise.resolve({ id: "ep-housing" }) }));

    const rows = within(screen.getByRole("region", { name: "Who to call" })).getAllByRole("listitem");
    expect(within(rows[0]).getByText("Robin Q. Example")).toBeInTheDocument();
    expect(within(rows[0]).getByRole("link", { name: "(555) 010-0002" })).toHaveAttribute("href", "tel:5550100002");
    expect(within(rows[0]).getByText("Owner's contact · Owner contact for Test Senior LDHA LP")).toBeInTheDocument();
    expect(within(rows[0]).getByRole("link", { name: /Open the state's list/ })).toHaveAttribute("href", "https://example.gov/awards.pdf");
    expect(within(rows[1]).queryByRole("link")).not.toBeInTheDocument();
    expect(screen.queryByText(/These records carry no phone/)).not.toBeInTheDocument();
    spy.mockRestore();
  });

  it("says the record names no one to call rather than leaving the card out", async () => {
    render(await EarlyProjectPage({ params: Promise.resolve({ id: "ep-1" }) }));
    expect(within(screen.getByRole("region", { name: "Who to call" })).getByText("This record names no one to call.")).toBeInTheDocument();
  });

  it("puts the ways to find a contact above the record", async () => {
    render(await EarlyProjectPage({ params: Promise.resolve({ id: "ep-2" }) }));
    const regions = screen.getAllByRole("region").map((region) => region.getAttribute("aria-labelledby"));
    const at = (name: string) => regions.indexOf(screen.getByRole("region", { name }).getAttribute("aria-labelledby"));
    expect(at("Who to call")).toBeLessThan(at("How to reach them"));
    expect(at("How to reach them")).toBeLessThan(at("What the record says"));
  });

  it("calls a building application's link the city's data, not a public record page", async () => {
    render(await EarlyProjectPage({ params: Promise.resolve({ id: "ep-1" }) }));
    expect(screen.getByRole("link", { name: /Open the city's data for this application/ })).toHaveAttribute("href", "https://example.gov/record/1");
    expect(screen.queryByRole("link", { name: /Open the public record/ })).not.toBeInTheDocument();
  });

  it("is not found for an unknown project", async () => {
    await expect(EarlyProjectPage({ params: Promise.resolve({ id: "nope" }) })).rejects.toThrow("NOT_FOUND");
  });
});
