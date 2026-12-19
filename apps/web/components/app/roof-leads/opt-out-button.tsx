"use client";
import { useState } from "react";
import { useRouter } from "next/navigation";
import { toast } from "sonner";
import { optOutRoofHome } from "@/lib/api";
import { useApiToken } from "@/components/app/use-api-token";
import { reportMutationError } from "@/components/app/sign-out";
import { Button } from "@/components/ui/button";

/** Staff only: the owner asked to be left off. The API keeps the address off for good. */
export function OptOutButton({ homeId }: { homeId: string }) {
  const getToken = useApiToken();
  const router = useRouter();
  const [pending, setPending] = useState(false);

  const optOut = async () => {
    if (!window.confirm("Remove this home and keep it off the list for good?")) return;
    setPending(true);
    try {
      await optOutRoofHome(homeId, "Owner asked to be left off", await getToken());
      toast.success("Home removed and kept off the list");
      router.push("/app/roof-leads");
    } catch (err) {
      reportMutationError(err, "Could not remove the home");
      setPending(false);
    }
  };

  return (
    <Button variant="outline" onClick={optOut} disabled={pending} className="h-8 px-3 text-xs">
      {pending ? "Removing…" : "Owner opt-out: remove this home"}
    </Button>
  );
}
