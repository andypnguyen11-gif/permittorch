"use client";
import { useState } from "react";
import type { BusinessListing } from "@permittorch/types";
import { ExternalLink, Loader2, Phone } from "lucide-react";
import { ApiError, getBusinessListings } from "@/lib/api";
import { useApiToken } from "@/components/app/use-api-token";

const link = "inline-flex items-center gap-1 rounded font-medium text-orange-600 outline-none hover:underline focus-visible:ring-3 focus-visible:ring-ring/50";

/**
 * Asks for the public business listing of a company named on a project. Offered only for names
 * the API marks as a company; the listing is what the directory publishes for that name near the
 * project, so it may be a different business.
 */
export function BusinessListingLookup({ projectId, name }: { projectId: string; name: string }) {
  const getToken = useApiToken();
  const [state, setState] = useState<"idle" | "loading" | "done" | "error">("idle");
  const [listings, setListings] = useState<BusinessListing[]>([]);
  const [error, setError] = useState("");

  const find = async () => {
    setState("loading");
    try {
      setListings((await getBusinessListings(projectId, name, await getToken())).listings);
      setState("done");
    } catch (err) {
      setError(err instanceof ApiError && err.status !== 401 ? err.message : "The lookup did not work. Try again.");
      setState("error");
    }
  };

  if (state === "idle" || state === "loading" || state === "error") {
    return (
      <span className="block text-xs">
        <button type="button" onClick={find} disabled={state === "loading"} className={`${link} disabled:opacity-60`}>
          {state === "loading" ? <Loader2 className="size-3 animate-spin" aria-hidden /> : <Phone className="size-3" aria-hidden />}
          Find business phone
        </button>
        {state === "error" && <span role="alert" className="ml-2 text-stone-500">{error}</span>}
      </span>
    );
  }

  if (listings.length === 0) {
    return <span className="block text-xs text-stone-500">No business listing found under this name.</span>;
  }

  return (
    <span className="mt-1 block space-y-1.5 rounded-lg bg-stone-50 p-2 text-xs text-stone-600">
      {listings.map((listing) => (
        <span key={`${listing.name}:${listing.address ?? ""}`} className="block">
          <span className="font-medium text-stone-800">{listing.name}</span>
          {listing.address && <span className="block">{listing.address}</span>}
          <span className="flex flex-wrap gap-x-3">
            {listing.phone && <a href={`tel:${listing.phone.replace(/[^\d+]/g, "")}`} className={link}>{listing.phone}</a>}
            {listing.website && <a href={listing.website} target="_blank" rel="noopener noreferrer" className={link}>Website<ExternalLink className="size-3" aria-hidden /></a>}
            {listing.mapsUrl && <a href={listing.mapsUrl} target="_blank" rel="noopener noreferrer" className={link}>Google Maps<ExternalLink className="size-3" aria-hidden /></a>}
          </span>
        </span>
      ))}
      <span className="block text-stone-500">Business listings from Google Maps for this name. Check it is the same business before you call.</span>
    </span>
  );
}
