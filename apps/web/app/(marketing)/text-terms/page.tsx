import type { Metadata } from "next";
import { buildMetadata } from "@/lib/seo";
import { TERMS_UPDATED, TERMS_VERSION } from "@/lib/terms";
import { LegalDocument, type LegalSection } from "@/components/marketing/legal-document";

export const metadata: Metadata = buildMetadata({
  title: "Text Message Terms",
  description: "How PermitTorch text alerts work: who gets them, how to sign up, how often they are sent, and how to stop them.",
  path: "/text-terms",
});

// Every sentence here describes what the product does. Change the product and this page
// together, and change TERMS_VERSION with them.
const SECTIONS: LegalSection[] = [
  {
    heading: "1. What the texts are",
    body: [
      "PermitTorch text alerts tell a customer that new roofing leads have been found: how many new posts ask for a roofer, how many homes are newly listed with an older roof, and a link to the list in PermitTorch. They are account notifications for our own signed-in customers.",
      "We do not send advertising by text, and we never text the people named in permit records or the authors of public posts.",
    ],
  },
  {
    heading: "2. How you sign up",
    body: [
      "Text alerts are optional and off until you turn them on. Signed in to PermitTorch, you open Alerts, enter your own mobile number, tick the box agreeing to get automated text messages from PermitTorch at that number, and enter the 6-digit code we text to it. No texts are sent to a number that has not been confirmed this way.",
      "Agreeing to get texts is not a condition of buying or using anything. Only United States mobile numbers can be used.",
    ],
  },
  {
    heading: "3. How often",
    body: [
      "Message frequency varies with how many new leads are found. We send at most one alert an hour, only between 8 am and 8 pm Central Time, and nothing when there is nothing new.",
    ],
  },
  {
    heading: "4. Cost",
    body: [
      "PermitTorch does not charge for text alerts. Message and data rates may apply, as set by your mobile plan.",
    ],
  },
  {
    heading: "5. How to stop, and how to get help",
    body: [
      "Reply STOP to any text to stop them at once. You can also turn texts off or remove your number in PermitTorch under Alerts. After STOP we send no more texts to that number unless you reply START.",
      "Reply HELP for help, or email support@permittorch.com.",
    ],
  },
  {
    heading: "6. Your number",
    body: [
      "We use your mobile number only to send the confirmation code and the alerts you asked for. We do not sell it, and we do not share it, or your agreement to be texted, with anyone for their own marketing. It goes only to the company that delivers the texts for us. Our Privacy Policy at permittorch.com/privacy says more.",
      "Carriers are not liable for delayed or undelivered messages.",
    ],
  },
];

export default function TextTermsPage() {
  return <LegalDocument title="Text Message Terms" updated={TERMS_UPDATED} version={TERMS_VERSION} sections={SECTIONS} />;
}
