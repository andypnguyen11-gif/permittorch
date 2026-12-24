import { beforeEach, describe, expect, it, vi } from "vitest";

const fixtureLeads = {
  items: [], total: 0, page: 1, pageSize: 25,
  freshness: { lastUpdatedAt: null },
};
const fixtureMarkets = [
  { id: "m_1", name: "Houston", city: "Houston", state: "TX", slug: "houston-tx" },
];

vi.mock("@/lib/fixtures", () => ({
  getLeads: vi.fn(async () => fixtureLeads),
  exportLeadsCsv: vi.fn(async () => ({ blob: new Blob(["Score,Address,City\r\n"]), truncated: false })),
  submitSampleLeadRequest: vi.fn(async () => undefined),
  submitFeedback: vi.fn(async () => undefined),
}));

vi.mock("@/lib/fixtures/markets", () => ({
  mockMarkets: fixtureMarkets,
  mockMarketStats: {},
}));

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { "Content-Type": "application/json" },
  });
}

describe("lib/api", () => {
  beforeEach(() => {
    vi.resetModules();
    vi.unstubAllEnvs();
    vi.unstubAllGlobals();
  });

  it("returns fixture data when NEXT_PUBLIC_API_MOCK=1 without calling fetch", async () => {
    vi.stubEnv("NEXT_PUBLIC_API_MOCK", "1");
    const fetchMock = vi.fn();
    vi.stubGlobal("fetch", fetchMock);
    const api = await import("@/lib/api");

    const markets = await api.getMarkets();
    const leads = await api.getLeads({ market: "houston-tx" }, "tok_ignored");

    expect(markets).toEqual(fixtureMarkets);
    expect(leads).toEqual(fixtureLeads);
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it("resolves sample-lead requests in mock mode without calling fetch", async () => {
    vi.stubEnv("NEXT_PUBLIC_API_MOCK", "1");
    const fetchMock = vi.fn();
    vi.stubGlobal("fetch", fetchMock);
    const api = await import("@/lib/api");

    await expect(
      api.submitSampleLeadRequest({ name: "Jo", email: "jo@example.com", company: "Jo Co", marketSlug: "houston-tx" }),
    ).resolves.toBeUndefined();
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it("calls the real API with base URL, query params, and bearer token when mock is off", async () => {
    vi.stubEnv("NEXT_PUBLIC_API_MOCK", "0");
    vi.stubEnv("NEXT_PUBLIC_API_URL", "http://api.test");
    const fetchMock = vi.fn<typeof fetch>(async () => jsonResponse(fixtureLeads));
    vi.stubGlobal("fetch", fetchMock);
    const api = await import("@/lib/api");

    await api.getLeads({ market: "houston-tx", minScore: 70, page: 2, pageSize: 10 }, "tok_123");

    expect(fetchMock).toHaveBeenCalledTimes(1);
    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(url).toBe("http://api.test/api/leads?market=houston-tx&minScore=70&page=2&pageSize=10");
    expect(new Headers(init.headers).get("Authorization")).toBe("Bearer tok_123");
  });

  it("fetches every market's stats in one bulk request", async () => {
    vi.stubEnv("NEXT_PUBLIC_API_MOCK", "0");
    vi.stubEnv("NEXT_PUBLIC_API_URL", "http://api.test");
    const fetchMock = vi.fn<typeof fetch>(async () => jsonResponse([]));
    vi.stubGlobal("fetch", fetchMock);
    const api = await import("@/lib/api");

    await expect(api.getAllMarketStats()).resolves.toEqual([]);

    expect(fetchMock).toHaveBeenCalledTimes(1);
    expect((fetchMock.mock.calls[0] as [string])[0]).toBe("http://api.test/api/markets/stats");
  });

  it("returns every fixture market's stats for the bulk call in mock mode", async () => {
    vi.stubEnv("NEXT_PUBLIC_API_MOCK", "1");
    const api = await import("@/lib/api");
    const { mockMarketStats } = await import("@/lib/fixtures/markets");

    expect(await api.getAllMarketStats()).toEqual(Object.values(mockMarketStats));
  });

  it("exports the filtered leads as a CSV file, without paging", async () => {
    vi.stubEnv("NEXT_PUBLIC_API_URL", "https://api.example.com");
    const fetchMock = vi.fn(async () => new Response("Score,Address\r\n90,1 Main St\r\n", {
      status: 200, headers: { "Content-Type": "text/csv", "X-Truncated": "true" },
    }));
    vi.stubGlobal("fetch", fetchMock);
    const api = await import("@/lib/api");

    const { blob, truncated } = await api.exportLeadsCsv(
      { market: "mesa-az", minScore: 80, q: "sprinkler", page: 3, pageSize: 25 }, "tok_123");

    const [url, init] = fetchMock.mock.calls[0] as unknown as [string, RequestInit];
    expect(url).toBe("https://api.example.com/api/leads/export.csv?market=mesa-az&minScore=80&q=sprinkler");
    expect(new Headers(init.headers).get("Authorization")).toBe("Bearer tok_123");
    expect(await blob.text()).toBe("Score,Address\r\n90,1 Main St\r\n");
    expect(truncated).toBe(true);
  });

  it("reports an export that was not cut, and the API's reason when it is refused", async () => {
    vi.stubEnv("NEXT_PUBLIC_API_URL", "https://api.example.com");
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(new Response("Score\r\n", { status: 200, headers: { "Content-Type": "text/csv" } }))
      .mockResolvedValueOnce(jsonResponse({ error: "CSV export requires the Pro or Territory plan" }, 403));
    vi.stubGlobal("fetch", fetchMock);
    const api = await import("@/lib/api");

    expect((await api.exportLeadsCsv({}, "tok_123")).truncated).toBe(false);
    await expect(api.exportLeadsCsv({}, "tok_123")).rejects.toMatchObject({
      name: "ApiError", status: 403, message: "CSV export requires the Pro or Territory plan",
    });
  });

  it("exports the fixture leads in mock mode without calling fetch", async () => {
    vi.stubEnv("NEXT_PUBLIC_API_MOCK", "1");
    const fetchMock = vi.fn();
    vi.stubGlobal("fetch", fetchMock);
    const api = await import("@/lib/api");

    const { blob, truncated } = await api.exportLeadsCsv({}, "tok_ignored");

    expect((await blob.text()).startsWith("Score,Address,City")).toBe(true);
    expect(truncated).toBe(false);
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it("sends JSON bodies for mutating calls", async () => {
    vi.stubEnv("NEXT_PUBLIC_API_MOCK", "0");
    vi.stubEnv("NEXT_PUBLIC_API_URL", "http://api.test");
    const fetchMock = vi.fn<typeof fetch>(async () => jsonResponse({ id: "sl_1", status: "SAVED", createdAt: "2026-08-19T00:00:00Z", lead: null }));
    vi.stubGlobal("fetch", fetchMock);
    const api = await import("@/lib/api");

    await api.saveLead("op_1", "tok_123");

    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(url).toBe("http://api.test/api/saved-leads");
    expect(init.method).toBe("POST");
    expect(init.body).toBe(JSON.stringify({ fireOpportunityId: "op_1" }));
    expect(new Headers(init.headers).get("Content-Type")).toBe("application/json");
  });

  it("throws a typed ApiError with the API-provided message and status on non-2xx responses", async () => {
    vi.stubEnv("NEXT_PUBLIC_API_MOCK", "0");
    vi.stubEnv("NEXT_PUBLIC_API_URL", "http://api.test");
    vi.stubGlobal("fetch", vi.fn(async () => jsonResponse({ error: "Lead not found" }, 404)));
    const api = await import("@/lib/api");

    await expect(api.getLead("missing", "tok_123")).rejects.toThrow("Lead not found");
    await expect(api.getLead("missing", "tok_123")).rejects.toMatchObject({ name: "ApiError", status: 404 });
  });

  it("encodes path parameters containing reserved characters", async () => {
    vi.stubEnv("NEXT_PUBLIC_API_MOCK", "0");
    vi.stubEnv("NEXT_PUBLIC_API_URL", "http://api.test");
    const fetchMock = vi.fn<typeof fetch>(async () => jsonResponse({}));
    vi.stubGlobal("fetch", fetchMock);
    const api = await import("@/lib/api");

    await api.getLead("a/b", "tok_123");

    const [url] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(url).toBe("http://api.test/api/leads/a%2Fb");
  });

  it("resolves void for 204 responses", async () => {
    vi.stubEnv("NEXT_PUBLIC_API_MOCK", "0");
    vi.stubEnv("NEXT_PUBLIC_API_URL", "http://api.test");
    const fetchMock = vi.fn<typeof fetch>(async () => new Response(null, { status: 204 }));
    vi.stubGlobal("fetch", fetchMock);
    const api = await import("@/lib/api");

    await expect(api.unsaveLead("sl_1", "tok_123")).resolves.toBeUndefined();
    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(url).toBe("http://api.test/api/saved-leads/sl_1");
    expect(init.method).toBe("DELETE");
  });

  it("sets and clears the caller's lead outcome", async () => {
    vi.stubEnv("NEXT_PUBLIC_API_MOCK", "0");
    vi.stubEnv("NEXT_PUBLIC_API_URL", "http://api.test");
    const fetchMock = vi.fn<typeof fetch>(async () => new Response(null, { status: 204 }));
    vi.stubGlobal("fetch", fetchMock);
    const api = await import("@/lib/api");

    await api.setLeadOutcome("lead_1", "WRONG_TRADE", "tok_123");
    await api.clearLeadOutcome("lead_1", "tok_123");

    const [putUrl, putInit] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(putUrl).toBe("http://api.test/api/leads/lead_1/outcome");
    expect(putInit.method).toBe("PUT");
    expect(putInit.body).toBe(JSON.stringify({ outcome: "WRONG_TRADE" }));
    const [deleteUrl, deleteInit] = fetchMock.mock.calls[1] as [string, RequestInit];
    expect(deleteUrl).toBe("http://api.test/api/leads/lead_1/outcome");
    expect(deleteInit.method).toBe("DELETE");
  });

  it("reads the lead outcome report, optionally for one market", async () => {
    vi.stubEnv("NEXT_PUBLIC_API_MOCK", "0");
    vi.stubEnv("NEXT_PUBLIC_API_URL", "http://api.test");
    const fetchMock = vi.fn<typeof fetch>(async () => Response.json({ bands: [], minAnswersPerBand: 10 }));
    vi.stubGlobal("fetch", fetchMock);
    const api = await import("@/lib/api");

    await api.getLeadOutcomeReport("tok_123", { marketId: "m1" });
    await api.getLeadOutcomeReport("tok_123");
    await api.getLeadOutcomeReport("tok_123", { marketId: "m1", version: "r1-3fa9c2", permitAge: "RECENT" });

    expect((fetchMock.mock.calls[0] as [string])[0]).toBe("http://api.test/api/admin/lead-outcomes?marketId=m1");
    expect((fetchMock.mock.calls[1] as [string])[0]).toBe("http://api.test/api/admin/lead-outcomes");
    expect((fetchMock.mock.calls[2] as [string])[0]).toBe(
      "http://api.test/api/admin/lead-outcomes?marketId=m1&version=r1-3fa9c2&permitAge=RECENT");
  });

  it("maps setSourceActive to the enable/disable admin routes", async () => {
    vi.stubEnv("NEXT_PUBLIC_API_MOCK", "0");
    vi.stubEnv("NEXT_PUBLIC_API_URL", "http://api.test");
    const fetchMock = vi.fn<typeof fetch>(async () => new Response(null, { status: 200 }));
    vi.stubGlobal("fetch", fetchMock);
    const api = await import("@/lib/api");

    await api.setSourceActive("src_1", false, "tok_admin");
    await api.setSourceActive("src_1", true, "tok_admin");

    expect(fetchMock.mock.calls[0][0]).toBe("http://api.test/api/admin/sources/src_1/disable");
    expect(fetchMock.mock.calls[1][0]).toBe("http://api.test/api/admin/sources/src_1/enable");
  });

  it("posts the plan and market selection to checkout", async () => {
    vi.stubEnv("NEXT_PUBLIC_API_MOCK", "0");
    vi.stubEnv("NEXT_PUBLIC_API_URL", "http://api.test");
    const fetchMock = vi.fn<typeof fetch>(async () => jsonResponse({ url: "https://checkout.stripe.test/s" }));
    vi.stubGlobal("fetch", fetchMock);
    const api = await import("@/lib/api");

    await expect(api.createCheckout("TERRITORY", ["austin-tx", "dallas-tx"], "tok_123"))
      .resolves.toEqual({ url: "https://checkout.stripe.test/s" });

    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(url).toBe("http://api.test/api/billing/checkout");
    expect(init.method).toBe("POST");
    expect(JSON.parse(init.body as string)).toEqual({ plan: "TERRITORY", marketSlugs: ["austin-tx", "dallas-tx"] });
    expect(new Headers(init.headers).get("Authorization")).toBe("Bearer tok_123");
  });
});

describe("lib/api excludeContractorStatus", () => {
  beforeEach(() => {
    vi.resetModules();
    vi.unstubAllEnvs();
    vi.unstubAllGlobals();
    vi.stubEnv("NEXT_PUBLIC_API_MOCK", "0");
    vi.stubEnv("NEXT_PUBLIC_API_URL", "http://api.test");
  });

  it("sends the exclusion on the leads request", async () => {
    const fetchMock = vi.fn<typeof fetch>(async () => jsonResponse(fixtureLeads));
    vi.stubGlobal("fetch", fetchMock);
    const api = await import("@/lib/api");
    await api.getLeads({ market: "houston-tx", excludeContractorStatus: "FIRE_CONTRACTOR_NAMED" }, "tok_123");
    const [url] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(url).toBe("http://api.test/api/leads?market=houston-tx&excludeContractorStatus=FIRE_CONTRACTOR_NAMED");
  });

  it("sends the exclusion on the CSV export", async () => {
    const fetchMock = vi.fn(async () => new Response("Score,Address,City\r\n", {
      status: 200, headers: { "Content-Type": "text/csv" },
    }));
    vi.stubGlobal("fetch", fetchMock);
    const api = await import("@/lib/api");
    await api.exportLeadsCsv({ minScore: 80, excludeContractorStatus: "FIRE_CONTRACTOR_NAMED" }, "tok_123");
    const [url] = fetchMock.mock.calls[0] as unknown as [string, RequestInit];
    expect(url).toBe("http://api.test/api/leads/export.csv?minScore=80&excludeContractorStatus=FIRE_CONTRACTOR_NAMED");
  });
});

describe("lib/api email preferences", () => {
  beforeEach(() => {
    vi.resetModules();
    vi.unstubAllEnvs();
    vi.unstubAllGlobals();
    vi.stubEnv("NEXT_PUBLIC_API_MOCK", "0");
    vi.stubEnv("NEXT_PUBLIC_API_URL", "http://api.test");
  });

  it("reads the frequency and digest markets", async () => {
    const fetchMock = vi.fn<typeof fetch>(async () => jsonResponse({ frequency: "DAILY", marketSlugs: ["houston-tx"] }));
    vi.stubGlobal("fetch", fetchMock);
    const api = await import("@/lib/api");

    await expect(api.getEmailPreferences("tok_123")).resolves.toEqual({ frequency: "DAILY", marketSlugs: ["houston-tx"] });
    expect((fetchMock.mock.calls[0] as unknown as [string])[0]).toBe("http://api.test/api/email-preferences");
  });

  it("sends the digest markets with the frequency, and leaves them out when not given", async () => {
    const fetchMock = vi.fn<typeof fetch>(async () => new Response(null, { status: 200 }));
    vi.stubGlobal("fetch", fetchMock);
    const api = await import("@/lib/api");

    await api.updateEmailPreferences("WEEKLY", "tok_123", ["dallas-tx"]);
    await api.updateEmailPreferences("NONE", "tok_123");
    await api.updateEmailPreferences("DAILY", "tok_123", undefined, "EARLY_PROJECTS");

    const [url, init] = fetchMock.mock.calls[0] as unknown as [string, RequestInit];
    expect(url).toBe("http://api.test/api/email-preferences");
    expect(init.method).toBe("PUT");
    expect(JSON.parse(init.body as string)).toEqual({ frequency: "WEEKLY", marketSlugs: ["dallas-tx"] });
    expect(JSON.parse((fetchMock.mock.calls[1] as unknown as [string, RequestInit])[1].body as string))
      .toEqual({ frequency: "NONE" });
    // Content alone: the markets are left out, so the API keeps the saved ones.
    expect(JSON.parse((fetchMock.mock.calls[2] as unknown as [string, RequestInit])[1].body as string))
      .toEqual({ frequency: "DAILY", content: "EARLY_PROJECTS" });
  });
  it("reads and saves the roofing alert, sending only what changed", async () => {
    const saved = { frequency: "DAILY", posts: true, homes: false, zips: ["77550"], homesAvailable: true };
    const fetchMock = vi.fn(async () => new Response(JSON.stringify(saved), { status: 200 }));
    vi.stubGlobal("fetch", fetchMock);
    const api = await import("@/lib/api");

    expect(await api.getRoofAlerts("tok_123")).toEqual(saved);
    expect(await api.updateRoofAlerts({ frequency: "DAILY", homes: false }, "tok_123")).toEqual(saved);

    expect((fetchMock.mock.calls[0] as unknown as [string])[0]).toBe("http://api.test/api/roof-alerts");
    const [url, init] = fetchMock.mock.calls[1] as unknown as [string, RequestInit];
    expect(url).toBe("http://api.test/api/roof-alerts");
    expect(init.method).toBe("PUT");
    expect(JSON.parse(init.body as string)).toEqual({ frequency: "DAILY", homes: false });
  });
  it("adds, confirms and removes the mobile number for text alerts", async () => {
    const phone = { available: true, phone: "(•••) •••-0142", verified: false, optedOut: false, from: "(833) 555-0100" };
    const fetchMock = vi.fn(async () => new Response(JSON.stringify(phone), { status: 200 }));
    vi.stubGlobal("fetch", fetchMock);
    const api = await import("@/lib/api");

    expect(await api.getTextPhone("tok_123")).toEqual(phone);
    await api.setTextPhone("(713) 555-0142", true, "tok_123");
    await api.verifyTextPhone("123456", "tok_123");
    await api.removeTextPhone("tok_123");

    const calls = fetchMock.mock.calls as unknown as [string, RequestInit][];
    expect(calls.map(([url, init]) => `${init.method ?? "GET"} ${url}`)).toEqual([
      "GET http://api.test/api/text-alerts/phone", "PUT http://api.test/api/text-alerts/phone",
      "POST http://api.test/api/text-alerts/phone/verify", "DELETE http://api.test/api/text-alerts/phone",
    ]);
    expect(JSON.parse(calls[1][1].body as string)).toEqual({ phone: "(713) 555-0142", consent: true });
    expect(JSON.parse(calls[2][1].body as string)).toEqual({ code: "123456" });
  });
  describe("submitFeedback", () => {
    const input = { type: "DATA_REQUEST" as const, message: "Add Austin", pagePath: "/app/leads" };

    it("resolves in mock mode without calling fetch", async () => {
      vi.stubEnv("NEXT_PUBLIC_API_MOCK", "1");
      const fetchMock = vi.fn();
      vi.stubGlobal("fetch", fetchMock);
      const api = await import("@/lib/api");

      await expect(api.submitFeedback(input, "tok")).resolves.toBeUndefined();
      expect(fetchMock).not.toHaveBeenCalled();
    });

    it("posts the feedback with the bearer token", async () => {
      vi.stubEnv("NEXT_PUBLIC_API_MOCK", "0");
      vi.stubEnv("NEXT_PUBLIC_API_URL", "http://api.test");
      const fetchMock = vi.fn<typeof fetch>(async () => new Response(null, { status: 202 }));
      vi.stubGlobal("fetch", fetchMock);
      const api = await import("@/lib/api");

      await expect(api.submitFeedback(input, "tok")).resolves.toBeUndefined();

      const [url, init] = fetchMock.mock.calls[0];
      expect(url).toBe("http://api.test/api/feedback");
      expect(init?.method).toBe("POST");
      expect(new Headers(init?.headers).get("Authorization")).toBe("Bearer tok");
      expect(JSON.parse(init?.body as string)).toEqual(input);
    });

    it("rejects with the status on a rate limit", async () => {
      vi.stubEnv("NEXT_PUBLIC_API_MOCK", "0");
      vi.stubEnv("NEXT_PUBLIC_API_URL", "http://api.test");
      vi.stubGlobal("fetch", vi.fn(async () => new Response(JSON.stringify({ error: "Too many requests" }), { status: 429 })));
      const api = await import("@/lib/api");

      await expect(api.submitFeedback(input, "tok")).rejects.toMatchObject({ name: "ApiError", status: 429 });
    });
  });
});
