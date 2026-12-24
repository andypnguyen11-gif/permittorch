"use client";
import { useState } from "react";
import Link from "next/link";
import { toast } from "sonner";
import type { TextPhone } from "@permittorch/types";
import { ApiError, removeTextPhone, setTextPhone, verifyTextPhone } from "@/lib/api";
import { useApiToken } from "@/components/app/use-api-token";
import { isSessionError, reportMutationError } from "@/components/app/sign-out";
import { Button } from "@/components/ui/button";

const input = "h-10 min-w-0 flex-1 basis-48 rounded-lg border border-border bg-white px-3 text-base text-stone-900 placeholder:text-stone-400 focus-visible:ring-3 focus-visible:ring-ring/50 focus-visible:outline-none sm:text-sm";
const legend = "block text-xs font-semibold uppercase tracking-wide text-stone-500";

/** What the API says is wrong, when it is something the user can act on; null for anything else. */
function userMessage(err: unknown): string | null {
  return err instanceof ApiError && !isSessionError(err) && [400, 409, 429, 503].includes(err.status) ? err.message : null;
}

/**
 * Roofing alerts by text message. The user gives their own mobile number and ticks the consent
 * box, enters the code texted to it, and only then can texts be switched on. Nothing is offered
 * until text messages are available, which the API decides. `text` and `onText` belong to the
 * roofing alert, which the parent form saves.
 */
export function TextAlertSection({ initial, text, saving, onText }: {
  initial: TextPhone; text: boolean; saving: boolean; onText: (on: boolean) => Promise<void> | void;
}) {
  const getToken = useApiToken();
  const [phone, setPhone] = useState(initial);
  const [number, setNumber] = useState("");
  const [consent, setConsent] = useState(false);
  const [code, setCode] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [entering, setEntering] = useState(false);   // typing a number over a pending one

  if (!phone.available) return null;

  const run = async (action: () => Promise<void>, fallback: string) => {
    if (busy) return;
    setBusy(true);
    setError(null);
    try {
      await action();
    } catch (err) {
      const message = userMessage(err);
      if (message) setError(message);
      else reportMutationError(err, fallback);
    } finally {
      setBusy(false);
    }
  };

  const sendCode = (event: React.FormEvent) => {
    event.preventDefault();
    if (number.replace(/\D/g, "").length < 10) return setError("Enter a 10-digit US mobile number.");
    if (!consent) return setError("Tick the box to agree to get text messages.");
    void run(async () => {
      const next = await setTextPhone(number, true, await getToken());
      setPhone(next);
      setEntering(false);
      setCode("");
      if (!next.verified) toast.success("Code sent. It can take a minute to arrive.");
    }, "Could not send the code");
  };

  const confirm = (event: React.FormEvent) => {
    event.preventDefault();
    if (!/^\d{6}$/.test(code.trim())) return setError("Enter the 6-digit code.");
    void run(async () => {
      const next = await verifyTextPhone(code.trim(), await getToken());
      setPhone(next);
      setNumber("");
      setConsent(false);
      if (next.verified) await onText(true);
    }, "Could not confirm the code");
  };

  const remove = () => void run(async () => {
    setPhone(await removeTextPhone(await getToken()));
    if (text) await onText(false);   // the API has already turned it off; this brings the form in step
    toast.success("Mobile number removed");
  }, "Could not remove the number");

  const body = () => {
    if (phone.phone && phone.verified) {
      return (
        <>
          <label className="flex cursor-pointer items-start gap-3 rounded-lg border border-border px-3 py-2.5 text-sm hover:border-stone-300 has-[:checked]:border-orange-400 has-[:checked]:bg-orange-50/40">
            <input type="checkbox" name="roof-alert-text" checked={text && !phone.optedOut}
              disabled={saving || busy || phone.optedOut} onChange={() => void onText(!text)}
              className="mt-1 size-4 accent-orange-500" />
            <span>
              <span className="block font-medium text-stone-900">Text me new roofing leads</span>
              <span className="block text-stone-500">
                To {phone.phone}. One short text with how many are new and a link, at most once an hour, 8 am to 8 pm Central.
              </span>
            </span>
          </label>
          {phone.optedOut && (
            <p role="status" className="text-sm text-amber-700">
              This number replied STOP, so texts are off. Text START to {phone.from ?? "the number our texts come from"} to
              allow them again, then reload this page.
            </p>
          )}
          <Button type="button" variant="outline" className="h-9" disabled={busy} onClick={remove}>Remove this number</Button>
        </>
      );
    }
    if (phone.phone && !entering) {
      return (
        <form onSubmit={confirm} className="space-y-2" noValidate>
          <label htmlFor="text-alert-code" className="block text-sm text-stone-600">
            We texted a 6-digit code to {phone.phone}. Enter it to confirm the number.
          </label>
          <div className="flex flex-wrap gap-2">
            <input id="text-alert-code" name="code" inputMode="numeric" autoComplete="one-time-code" maxLength={6}
              value={code} onChange={(event) => setCode(event.target.value)} placeholder="123456" className={input} />
            <Button type="submit" className="h-10" disabled={busy}>Confirm number</Button>
          </div>
          <button type="button" onClick={() => { setEntering(true); setError(null); }}
            className="text-sm font-medium text-orange-600 underline-offset-2 hover:underline">
            No code? Enter the number again
          </button>
        </form>
      );
    }
    return (
      <form onSubmit={sendCode} className="space-y-3" noValidate>
        <div className="flex flex-wrap gap-2">
          <input id="text-alert-phone" name="phone" type="tel" inputMode="tel" autoComplete="tel-national"
            aria-label="Mobile number" value={number} onChange={(event) => setNumber(event.target.value)}
            placeholder="(713) 555-0142" className={input} />
          <Button type="submit" variant="outline" className="h-10" disabled={busy}>Text me a code</Button>
        </div>
        <label className="flex cursor-pointer items-start gap-3 text-xs text-stone-600">
          <input type="checkbox" name="text-alert-consent" checked={consent}
            onChange={(event) => setConsent(event.target.checked)} className="mt-0.5 size-4 shrink-0 accent-orange-500" />
          <span>
            I agree to get automated text messages from PermitTorch about new roofing leads at this number. Message
            frequency varies, at most one an hour. Message and data rates may apply. Reply STOP to stop, HELP for
            help. Agreeing is not a condition of using PermitTorch. See the{" "}
            <Link href="/text-terms" className="font-medium text-orange-600 underline-offset-2 hover:underline">text message terms</Link>
            {" "}and the{" "}
            <Link href="/privacy" className="font-medium text-orange-600 underline-offset-2 hover:underline">Privacy Policy</Link>.
          </span>
        </label>
      </form>
    );
  };

  return (
    <section aria-labelledby="text-alert-heading" className="space-y-3 border-t border-border pt-5">
      <h3 id="text-alert-heading" className={legend}>By text message</h3>
      {body()}
      {error && <p role="alert" className="text-sm text-red-600">{error}</p>}
    </section>
  );
}
