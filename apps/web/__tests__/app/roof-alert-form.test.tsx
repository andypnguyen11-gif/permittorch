// @vitest-environment jsdom
import "./dom-cleanup";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import type { RoofAlertPreferences } from "@permittorch/types";

vi.mock("@/lib/api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/api")>()), updateRoofAlerts: vi.fn() }));
vi.mock("@/components/app/use-api-token", () => ({ useApiToken: () => async () => "mock-token" }));
vi.mock("sonner", () => ({ toast: Object.assign(vi.fn(), { success: vi.fn(), error: vi.fn() }) }));

import { updateRoofAlerts } from "@/lib/api";
import { toast } from "sonner";
import { RoofAlertForm, parseZips } from "@/components/app/alerts/roof-alert-form";

const OFF: RoofAlertPreferences = { frequency: "NONE", posts: true, homes: true, zips: [], homesAvailable: true };
const answer = (value: Partial<RoofAlertPreferences>) =>
  vi.mocked(updateRoofAlerts).mockImplementation(async (update) => ({ ...OFF, ...value, ...update }));

beforeEach(() => vi.clearAllMocks());

describe("parseZips", () => {
  it("reads commas, spaces and repeats into sorted distinct ZIP codes", () => {
    expect(parseZips(" 77550, 77023  77550;77002 ")).toEqual({ zips: ["77002", "77023", "77550"] });
    expect(parseZips("")).toEqual({ zips: [] });
  });

  it("refuses anything that is not 5 digits, and too many", () => {
    expect(parseZips("7755")).toHaveProperty("error");
    expect(parseZips("77550-1234")).toHaveProperty("error");
    expect(parseZips(Array.from({ length: 26 }, (_, i) => String(77000 + i)).join(","))).toEqual({ error: "At most 25 ZIP codes." });
  });
});

describe("RoofAlertForm", () => {
  it("shows what is saved", () => {
    render(<RoofAlertForm initial={{ ...OFF, frequency: "DAILY", homes: false, zips: ["77550"] }} />);
    expect(screen.getByRole("radio", { name: /Every day/ })).toBeChecked();
    expect(screen.getByRole("checkbox", { name: /Posts asking for a roofer/ })).toBeChecked();
    expect(screen.getByRole("checkbox", { name: /Homes newly listed/ })).not.toBeChecked();
    // ZIP codes only narrow homes, so they are offered only while homes are ticked.
    expect(screen.queryByLabelText(/Only homes in these ZIP codes/)).not.toBeInTheDocument();
  });

  it("switches the alert on and confirms it", async () => {
    answer({});
    render(<RoofAlertForm initial={OFF} />);
    fireEvent.click(screen.getByRole("radio", { name: /As soon as found/ }));
    await waitFor(() => expect(updateRoofAlerts).toHaveBeenCalledWith({ frequency: "AS_FOUND" }, "mock-token"));
    await waitFor(() => expect(toast.success).toHaveBeenCalledWith("Roofing alerts on: as soon as found"));
    expect(screen.getByRole("radio", { name: /As soon as found/ })).toBeChecked();
  });

  it("brings posts back when switched on with nothing ticked", async () => {
    answer({});
    render(<RoofAlertForm initial={{ ...OFF, posts: false, homes: false }} />);
    fireEvent.click(screen.getByRole("radio", { name: /Every week/ }));
    await waitFor(() => expect(updateRoofAlerts).toHaveBeenCalledWith({ frequency: "WEEKLY", posts: true }, "mock-token"));
  });

  it("will not untick the last kind while the alert is on", () => {
    render(<RoofAlertForm initial={{ ...OFF, frequency: "DAILY", homes: false }} />);
    fireEvent.click(screen.getByRole("checkbox", { name: /Posts asking for a roofer/ }));
    expect(updateRoofAlerts).not.toHaveBeenCalled();
    expect(toast.error).toHaveBeenCalledWith("Keep at least one, or turn the alert off.");
    expect(screen.getByRole("checkbox", { name: /Posts asking for a roofer/ })).toBeChecked();
  });

  it("saves a kind on its own, keeping the frequency", async () => {
    answer({ frequency: "DAILY" });
    render(<RoofAlertForm initial={{ ...OFF, frequency: "DAILY" }} />);
    fireEvent.click(screen.getByRole("checkbox", { name: /Homes newly listed/ }));
    await waitFor(() => expect(updateRoofAlerts).toHaveBeenCalledWith({ frequency: "DAILY", homes: false }, "mock-token"));
  });

  it("saves ZIP codes tidied, and says what is wrong with bad ones without saving", async () => {
    answer({ frequency: "DAILY" });
    render(<RoofAlertForm initial={{ ...OFF, frequency: "DAILY" }} />);
    const input = screen.getByLabelText(/Only homes in these ZIP codes/);
    fireEvent.change(input, { target: { value: "7755" } });
    fireEvent.click(screen.getByRole("button", { name: "Save ZIP codes" }));
    expect(screen.getByRole("alert")).toHaveTextContent("Each ZIP code is 5 digits");
    expect(updateRoofAlerts).not.toHaveBeenCalled();

    fireEvent.change(input, { target: { value: "77550 77023" } });
    fireEvent.click(screen.getByRole("button", { name: "Save ZIP codes" }));
    await waitFor(() => expect(updateRoofAlerts).toHaveBeenCalledWith({ frequency: "DAILY", zips: ["77023", "77550"] }, "mock-token"));
    await waitFor(() => expect(toast.success).toHaveBeenCalledWith("Homes from 2 ZIP codes"));
    expect(input).toHaveValue("77023, 77550");
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("offers no homes where roof leads are closed to the account", () => {
    render(<RoofAlertForm initial={{ ...OFF, homes: false, homesAvailable: false }} />);
    expect(screen.queryByRole("checkbox", { name: /Homes newly listed/ })).not.toBeInTheDocument();
    expect(screen.queryByLabelText(/Only homes in these ZIP codes/)).not.toBeInTheDocument();
  });

  it("puts the choice back when saving fails", async () => {
    vi.mocked(updateRoofAlerts).mockRejectedValue(new Error("boom"));
    render(<RoofAlertForm initial={OFF} />);
    fireEvent.click(screen.getByRole("radio", { name: /Every day/ }));
    await waitFor(() => expect(toast.error).toHaveBeenCalled());
    expect(screen.getByRole("radio", { name: /No roofing email/ })).toBeChecked();
  });
});
