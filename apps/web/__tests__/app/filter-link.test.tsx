// @vitest-environment jsdom
import "./dom-cleanup";
import { beforeAll, describe, expect, it, vi } from "vitest";
import { render, screen, within } from "@testing-library/react";
import type { ComponentProps } from "react";

// Marks every next/link, so a test can tell a client-side link from a document link.
vi.mock("next/link", () => ({
  default: ({ prefetch: _prefetch, ...props }: ComponentProps<"a"> & { prefetch?: boolean }) => <a data-client-nav="" {...props} />,
}));
vi.mock("next/navigation", () => ({
  redirect: (p: string) => { throw new Error(`REDIRECT:${p}`); },
  notFound: () => { throw new Error("NOT_FOUND"); },
  useRouter: () => ({ push: vi.fn(), refresh: vi.fn() }),
}));
vi.mock("@/components/app/get-token", () => ({ getApiToken: async () => "mock-token" }));
vi.mock("@/components/app/use-api-token", () => ({ useApiToken: () => async () => "tok" }));

import SocialLeadsPage from "@/app/app/social-leads/page";
import RoofLeadsPage from "@/app/app/roof-leads/page";
import { LeadsPagination } from "@/components/app/leads/pagination";

beforeAll(() => vi.stubEnv("NEXT_PUBLIC_API_MOCK", "1"));

/** Client navigation between two addresses of one route stalled in production; these load the document. */
const loadsTheDocument = (link: HTMLElement) => expect(link).not.toHaveAttribute("data-client-nav");

describe("links that only change a page's filters", () => {
  it("load the document on social leads: tabs and word links", async () => {
    render(await SocialLeadsPage({ searchParams: Promise.resolve({}) }));
    const tabs = within(screen.getByRole("navigation", { name: "Trades" })).getAllByRole("link");
    const words = within(screen.getByRole("navigation", { name: "Common words" })).getAllByRole("link");
    expect(tabs).toHaveLength(2);
    expect(words.length).toBeGreaterThan(3);
    [...tabs, ...words].forEach(loadsTheDocument);
    expect(words[0]).toHaveAttribute("href", "/app/social-leads?q=leak");
  });

  it("load the document on roof leads: the list tabs", async () => {
    render(await RoofLeadsPage({ searchParams: Promise.resolve({}) }));
    const tabs = within(screen.getByRole("navigation", { name: "Roof lists" })).getAllByRole("link");
    expect(tabs).toHaveLength(2);
    tabs.forEach(loadsTheDocument);
  });

  it("load the document in the fire leads pager", () => {
    render(<LeadsPagination query={{}} page={2} pageSize={25} total={100} />);
    const links = within(screen.getByRole("navigation", { name: "Pagination" })).getAllByRole("link");
    expect(links.map((l) => l.getAttribute("href"))).toContain("/app/leads?page=3");
    links.forEach(loadsTheDocument);
  });
});
