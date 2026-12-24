"use client";
import { useState } from "react";
import { useRouter } from "next/navigation";
import { sendEmailVerification } from "firebase/auth";
import { MailWarning } from "lucide-react";
import { firebaseAuth } from "@/lib/firebase/client";
import { startSession } from "@/components/app/auth/session";

const SIGN_IN_AGAIN = "Sign out and back in, then try again.";

/**
 * Shown while the account has no verified email on file. Digests are sent only to a verified
 * address, so until then nothing PermitTorch emails can reach this user.
 */
export function VerifyEmailBanner() {
  const router = useRouter();
  const [busy, setBusy] = useState(false);
  const [note, setNote] = useState<string | null>(null);

  const run = async (action: () => Promise<string | null>) => {
    if (busy) return;
    setBusy(true);
    try {
      setNote(await action());
    } catch {
      setNote("That did not work. Wait a minute and try again.");
    } finally {
      setBusy(false);
    }
  };

  const currentUser = async () => {
    await firebaseAuth.authStateReady();
    return firebaseAuth.currentUser;
  };

  const resend = () => run(async () => {
    const user = await currentUser();
    if (!user) return SIGN_IN_AGAIN;
    await sendEmailVerification(user);
    return `Confirmation email sent to ${user.email}. Check spam if it is not in your inbox.`;
  });

  const confirm = () => run(async () => {
    const user = await currentUser();
    if (!user) return SIGN_IN_AGAIN;
    await user.reload();
    if (!user.emailVerified) return "Not confirmed yet. Open the link in the email first.";
    // A fresh token carries the verified address; the session cookie has to hold that token.
    await startSession(await user.getIdToken(true));
    router.refresh();
    return null;
  });

  return (
    <div role="status" className="mb-6 flex flex-wrap items-center gap-x-4 gap-y-2 rounded-xl border border-orange-200 bg-orange-50 px-4 py-3 text-sm text-stone-700">
      <MailWarning className="size-4 shrink-0 text-orange-500" aria-hidden />
      <span className="min-w-52 flex-1">
        <span className="font-medium text-stone-900">Confirm your email to receive alerts.</span>{" "}
        {note ?? "No email can reach this account until you open the confirmation link we sent you."}
      </span>
      <span className="flex gap-2">
        <button type="button" onClick={resend} disabled={busy}
          className="rounded-lg border border-orange-300 bg-white px-3 py-1.5 font-medium text-stone-800 hover:border-orange-400 disabled:opacity-60">
          Resend email
        </button>
        <button type="button" onClick={confirm} disabled={busy}
          className="rounded-lg bg-orange-500 px-3 py-1.5 font-medium text-white hover:bg-orange-600 disabled:opacity-60">
          I&apos;ve confirmed
        </button>
      </span>
    </div>
  );
}
