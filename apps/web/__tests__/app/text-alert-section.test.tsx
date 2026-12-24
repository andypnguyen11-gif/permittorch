// @vitest-environment jsdom
import "./dom-cleanup";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import type { RoofAlertPreferences, TextPhone } from "@permittorch/types";

vi.mock("@/lib/api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/api")>()),
  updateRoofAlerts: vi.fn(), setTextPhone: vi.fn(), verifyTextPhone: vi.fn(), removeTextPhone: vi.fn() }));
vi.mock("@/components/app/use-api-token", () => ({ useApiToken: () => async () => "mock-token" }));
vi.mock("sonner", () => ({ toast: Object.assign(vi.fn(), { success: vi.fn(), error: vi.fn() }) }));

import { ApiError, removeTextPhone, setTextPhone, updateRoofAlerts, verifyTextPhone } from "@/lib/api";
import { toast } from "sonner";
import { RoofAlertForm } from "@/components/app/alerts/roof-alert-form";

const OFF: RoofAlertPreferences = { frequency: "NONE", posts: true, homes: true, zips: [], homesAvailable: true, text: false };
const NONE: TextPhone = { available: true, phone: null, verified: false, optedOut: false, from: "(833) 555-0100" };
const PENDING: TextPhone = { ...NONE, phone: "(•••) •••-0142" };
const CONFIRMED: TextPhone = { ...PENDING, verified: true };

beforeEach(() => {
  vi.clearAllMocks();
  vi.mocked(updateRoofAlerts).mockImplementation(async (update) => ({ ...OFF, ...update }));
});

describe("roofing alerts by text", () => {
  it("offers nothing until text messages are available", () => {
    render(<RoofAlertForm initial={OFF} phone={{ ...NONE, available: false }} />);
    expect(screen.queryByText("By text message")).not.toBeInTheDocument();
    render(<RoofAlertForm initial={OFF} />);
    expect(screen.queryByText("By text message")).not.toBeInTheDocument();
  });

  it("asks for a number and for consent before it sends a code", async () => {
    vi.mocked(setTextPhone).mockResolvedValue(PENDING);
    render(<RoofAlertForm initial={OFF} phone={NONE} />);
    // What the user agrees to is spelled out beside the box.
    const consent = screen.getByRole("checkbox", { name: /I agree to get automated text messages from PermitTorch/ });
    expect(screen.getByText(/Message and data rates may apply\. Reply STOP to stop, HELP for help/)).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "text message terms" })).toHaveAttribute("href", "/text-terms");
    expect(consent).not.toBeChecked();

    fireEvent.change(screen.getByLabelText("Mobile number"), { target: { value: "(713) 555-0142" } });
    fireEvent.click(screen.getByRole("button", { name: "Text me a code" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("Tick the box");
    expect(setTextPhone).not.toHaveBeenCalled();

    fireEvent.click(consent);
    fireEvent.click(screen.getByRole("button", { name: "Text me a code" }));
    await waitFor(() => expect(setTextPhone).toHaveBeenCalledWith("(713) 555-0142", true, "mock-token"));
    expect(await screen.findByLabelText(/We texted a 6-digit code to \(•••\) •••-0142/)).toBeInTheDocument();
  });

  it("refuses a short number without calling the API", async () => {
    render(<RoofAlertForm initial={OFF} phone={NONE} />);
    fireEvent.change(screen.getByLabelText("Mobile number"), { target: { value: "555-0142" } });
    fireEvent.click(screen.getByRole("button", { name: "Text me a code" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("10-digit US mobile number");
    expect(setTextPhone).not.toHaveBeenCalled();
  });

  it("confirms the code and switches texts on", async () => {
    vi.mocked(verifyTextPhone).mockResolvedValue(CONFIRMED);
    render(<RoofAlertForm initial={OFF} phone={PENDING} />);
    fireEvent.change(screen.getByLabelText(/We texted a 6-digit code/), { target: { value: "123456" } });
    fireEvent.click(screen.getByRole("button", { name: "Confirm number" }));
    await waitFor(() => expect(verifyTextPhone).toHaveBeenCalledWith("123456", "mock-token"));
    await waitFor(() => expect(updateRoofAlerts).toHaveBeenCalledWith({ frequency: "NONE", text: true }, "mock-token"));
    expect(await screen.findByRole("checkbox", { name: /Text me new roofing leads/ })).toBeChecked();
    expect(toast.success).toHaveBeenCalledWith("Roofing texts on");
  });

  it("says what the API says about a wrong code", async () => {
    vi.mocked(verifyTextPhone).mockRejectedValue(new ApiError("That code is not right", 400));
    render(<RoofAlertForm initial={OFF} phone={PENDING} />);
    fireEvent.change(screen.getByLabelText(/We texted a 6-digit code/), { target: { value: "000000" } });
    fireEvent.click(screen.getByRole("button", { name: "Confirm number" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("That code is not right");
    expect(updateRoofAlerts).not.toHaveBeenCalled();
  });

  it("lets the number be entered again when no code arrives", () => {
    render(<RoofAlertForm initial={OFF} phone={PENDING} />);
    fireEvent.click(screen.getByRole("button", { name: /No code\? Enter the number again/ }));
    expect(screen.getByLabelText("Mobile number")).toBeInTheDocument();
  });

  it("switches texts off and on for a confirmed number without touching the email", async () => {
    render(<RoofAlertForm initial={{ ...OFF, frequency: "DAILY", text: true }} phone={CONFIRMED} />);
    const box = screen.getByRole("checkbox", { name: /Text me new roofing leads/ });
    expect(box).toBeChecked();
    fireEvent.click(box);
    await waitFor(() => expect(updateRoofAlerts).toHaveBeenCalledWith({ frequency: "DAILY", text: false }, "mock-token"));
    expect(toast.success).toHaveBeenCalledWith("Roofing texts turned off");
  });

  it("brings posts back when texts are switched on with nothing ticked", async () => {
    render(<RoofAlertForm initial={{ ...OFF, posts: false, homes: false }} phone={CONFIRMED} />);
    fireEvent.click(screen.getByRole("checkbox", { name: /Text me new roofing leads/ }));
    await waitFor(() => expect(updateRoofAlerts).toHaveBeenCalledWith({ frequency: "NONE", text: true, posts: true }, "mock-token"));
  });

  it("says how to allow texts again after a STOP reply", () => {
    render(<RoofAlertForm initial={{ ...OFF, text: true }} phone={{ ...CONFIRMED, optedOut: true }} />);
    const box = screen.getByRole("checkbox", { name: /Text me new roofing leads/ });
    expect(box).toBeDisabled();
    expect(box).not.toBeChecked();
    expect(screen.getByRole("status")).toHaveTextContent("Text START to (833) 555-0100");
  });

  it("removes the number", async () => {
    vi.mocked(removeTextPhone).mockResolvedValue(NONE);
    render(<RoofAlertForm initial={OFF} phone={CONFIRMED} />);
    fireEvent.click(screen.getByRole("button", { name: "Remove this number" }));
    await waitFor(() => expect(removeTextPhone).toHaveBeenCalledWith("mock-token"));
    expect(await screen.findByLabelText("Mobile number")).toBeInTheDocument();
    expect(toast.success).toHaveBeenCalledWith("Mobile number removed");
  });
});
