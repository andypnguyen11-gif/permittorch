// @vitest-environment jsdom
import "./dom-cleanup";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";

const refresh = vi.fn();
vi.mock("next/navigation", () => ({ useRouter: () => ({ refresh }) }));
const auth = vi.hoisted(() => ({
  currentUser: null as null | Record<string, unknown>,
  authStateReady: vi.fn().mockResolvedValue(undefined),
}));
vi.mock("@/lib/firebase/client", () => ({ firebaseAuth: auth }));
vi.mock("firebase/auth", () => ({ sendEmailVerification: vi.fn().mockResolvedValue(undefined), signOut: vi.fn() }));

import { sendEmailVerification } from "firebase/auth";
import { VerifyEmailBanner } from "@/components/app/verify-email-banner";

const user = (emailVerified: boolean) => ({
  email: "new@example.com", emailVerified,
  reload: vi.fn().mockResolvedValue(undefined),
  getIdToken: vi.fn().mockResolvedValue("fresh-token"),
});

beforeEach(() => {
  vi.clearAllMocks();
  auth.currentUser = null;
  vi.stubGlobal("fetch", vi.fn().mockResolvedValue({ ok: true }));
});

describe("VerifyEmailBanner", () => {
  it("keeps its text a readable width on a phone, so the buttons wrap under it", () => {
    render(<VerifyEmailBanner />);
    // With no minimum the text shrank to one word a line beside the two buttons at 390 px.
    const text = screen.getByText("Confirm your email to receive alerts.").parentElement!;
    expect(text).toHaveClass("min-w-52", "flex-1");
    expect(screen.getByRole("status")).toHaveClass("flex-wrap");
  });

  it("resends the confirmation email and says where it went", async () => {
    auth.currentUser = user(false);
    render(<VerifyEmailBanner />);
    fireEvent.click(screen.getByRole("button", { name: "Resend email" }));

    expect(await screen.findByText(/Confirmation email sent to new@example.com/)).toBeInTheDocument();
    expect(sendEmailVerification).toHaveBeenCalledWith(auth.currentUser);
  });

  it("says so when the address is not confirmed yet, and keeps the session as it is", async () => {
    auth.currentUser = user(false);
    render(<VerifyEmailBanner />);
    fireEvent.click(screen.getByRole("button", { name: "I've confirmed" }));

    expect(await screen.findByText(/Not confirmed yet/)).toBeInTheDocument();
    expect(fetch).not.toHaveBeenCalled();
    expect(refresh).not.toHaveBeenCalled();
  });

  it("swaps the session for a fresh token once confirmed, then reloads the page data", async () => {
    const confirmed = user(true);
    auth.currentUser = confirmed;
    render(<VerifyEmailBanner />);
    fireEvent.click(screen.getByRole("button", { name: "I've confirmed" }));

    await waitFor(() => expect(refresh).toHaveBeenCalledTimes(1));
    expect(confirmed.reload).toHaveBeenCalled();
    expect(confirmed.getIdToken).toHaveBeenCalledWith(true);
    expect(fetch).toHaveBeenCalledWith("/api/login", { method: "POST", headers: { Authorization: "Bearer fresh-token" } });
  });

  it("asks the user to sign in again when the browser holds no Firebase user", async () => {
    render(<VerifyEmailBanner />);
    fireEvent.click(screen.getByRole("button", { name: "Resend email" }));

    expect(await screen.findByText("Sign out and back in, then try again.")).toBeInTheDocument();
    expect(sendEmailVerification).not.toHaveBeenCalled();
  });

  it("reports a failed send without throwing", async () => {
    auth.currentUser = user(false);
    vi.mocked(sendEmailVerification).mockRejectedValueOnce(new Error("too-many-requests"));
    render(<VerifyEmailBanner />);
    fireEvent.click(screen.getByRole("button", { name: "Resend email" }));

    expect(await screen.findByText(/That did not work/)).toBeInTheDocument();
  });
});
