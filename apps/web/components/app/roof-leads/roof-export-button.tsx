"use client";
import { useState } from "react";
import { Download } from "lucide-react";
import { toast } from "sonner";
import { exportRoofCsv } from "@/lib/api";
import { useApiToken } from "@/components/app/use-api-token";
import { reportMutationError } from "@/components/app/sign-out";
import { Button } from "@/components/ui/button";
import type { RoofQuery } from "./query";

/** Downloads the list on screen, every page of it, for mailing or a door-knocking route. */
export function RoofExportButton({ query }: { query: RoofQuery }) {
  const getToken = useApiToken();
  const [pending, setPending] = useState(false);
  const list = query.tab === "new" ? "new-roofs" : "homes";

  const download = async () => {
    setPending(true);
    try {
      const { blob, truncated } = await exportRoofCsv(list, query, await getToken());
      const url = URL.createObjectURL(blob);
      const link = document.createElement("a");
      link.href = url;
      link.download = list === "homes" ? "permittorch-aging-roofs.csv" : "permittorch-new-roofs.csv";
      document.body.appendChild(link);
      link.click();
      link.remove();
      URL.revokeObjectURL(url);
      if (truncated) toast("Export holds the first 5,000 rows. Pick a ZIP to export the rest.");
      else toast.success("Export downloaded");
    } catch (err) {
      reportMutationError(err, "Could not export");
    } finally {
      setPending(false);
    }
  };

  return (
    <Button variant="outline" onClick={download} disabled={pending} className="h-9 px-3">
      <Download aria-hidden />
      {pending ? "Exporting…" : "Download CSV"}
    </Button>
  );
}
