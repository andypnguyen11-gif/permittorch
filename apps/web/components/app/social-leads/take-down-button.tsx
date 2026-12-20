"use client";
import { useState } from "react";
import { useRouter } from "next/navigation";
import { toast } from "sonner";
import { removeSocialLead } from "@/lib/api";
import { useApiToken } from "@/components/app/use-api-token";
import { reportMutationError } from "@/components/app/sign-out";

/** Staff only: the author asked for the post to be taken down. The API keeps it off for good. */
export function TakeDownButton({ leadId }: { leadId: string }) {
  const getToken = useApiToken();
  const router = useRouter();
  const [pending, setPending] = useState(false);

  const takeDown = async () => {
    if (!window.confirm("Remove this post and keep it off the list for good?")) return;
    setPending(true);
    try {
      await removeSocialLead(leadId, await getToken());
      toast.success("Post removed and kept off the list");
      router.refresh();
    } catch (err) {
      reportMutationError(err, "Could not remove the post");
      setPending(false);
    }
  };

  return (
    <button type="button" onClick={takeDown} disabled={pending}
      className="rounded text-xs text-stone-400 underline-offset-2 outline-none hover:text-red-600 hover:underline focus-visible:ring-3 focus-visible:ring-ring/50 disabled:opacity-50">
      {pending ? "Removing…" : "Take down"}
    </button>
  );
}
