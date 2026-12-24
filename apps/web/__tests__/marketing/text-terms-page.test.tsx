// @vitest-environment jsdom
import { afterEach, describe, expect, it } from "vitest";
import { cleanup, render } from "@testing-library/react";
import TextTermsPage from "@/app/(marketing)/text-terms/page";
import PrivacyPage from "@/app/(marketing)/privacy/page";
import TermsPage from "@/app/(marketing)/terms/page";

afterEach(() => cleanup());
const text = (page: React.ReactElement) => render(page).container.textContent ?? "";

describe("text message terms", () => {
  it("says what a carrier asks every text program to say", () => {
    const page = text(<TextTermsPage />);
    expect(page).toMatch(/Message frequency varies/);
    expect(page).toMatch(/Message and data rates may apply/);
    expect(page).toMatch(/Reply STOP to any text to stop them at once/);
    expect(page).toMatch(/Reply HELP for help, or email support@permittorch\.com/);
    expect(page).toMatch(/not a condition of buying or using anything/);
    expect(page).toMatch(/Carriers are not liable for delayed or undelivered messages/);
  });

  it("says a number is confirmed first and is never shared for marketing", () => {
    const page = text(<TextTermsPage />);
    expect(page).toMatch(/No texts are sent to a number that has not been confirmed this way/);
    expect(page).toMatch(/we do not share it, or your agreement to be texted, with anyone for their own marketing/);
    expect(page).toMatch(/we never text the people named in permit records/);
  });

  it("is matched by the privacy policy and the terms", () => {
    const privacy = text(<PrivacyPage />);
    expect(privacy).toMatch(/Your mobile number, if you choose to add one for text alerts/);
    expect(privacy).toMatch(/We do not share your number, or your agreement to be texted, with anyone for their own marketing/);
    expect(privacy).toMatch(/Twilio for text alerts/);
    cleanup();
    expect(text(<TermsPage />)).toMatch(/the Text Message Terms at permittorch\.com\/text-terms also apply/);
  });
});
