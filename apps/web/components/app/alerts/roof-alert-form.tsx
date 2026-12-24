"use client";
import { useState } from "react";
import { toast } from "sonner";
import type { RoofAlertFrequency, RoofAlertPreferences, TextPhone } from "@permittorch/types";
import { updateRoofAlerts, type RoofAlertUpdate } from "@/lib/api";
import { useApiToken } from "@/components/app/use-api-token";
import { reportMutationError } from "@/components/app/sign-out";
import { Button } from "@/components/ui/button";
import { TextAlertSection } from "@/components/app/alerts/text-alert-section";

const FREQUENCIES: Array<{ value: RoofAlertFrequency; label: string; description: string }> = [
  { value: "AS_FOUND", label: "As soon as found",
    description: "Within about an hour of a new lead. Best for leaks and storm damage." },
  { value: "DAILY", label: "Every day", description: "One email each morning with the day’s new leads." },
  { value: "WEEKLY", label: "Every week", description: "Monday mornings, the week’s new leads in one email." },
  { value: "NONE", label: "No roofing email", description: "The lists are still there any time." },
];

const SAVED: Record<RoofAlertFrequency, string> = {
  AS_FOUND: "Roofing alerts on: as soon as found",
  DAILY: "Roofing alerts on: every day",
  WEEKLY: "Roofing alerts on: every week",
  NONE: "Roofing alerts turned off",
};

export const MAX_ZIPS = 25;

/** Reads "77550, 77023 77550" into distinct ZIP codes, or says what is wrong with it. */
export function parseZips(text: string): { zips: string[] } | { error: string } {
  const parts = [...new Set(text.split(/[\s,;]+/).filter(Boolean))];
  if (parts.some((part) => !/^\d{5}$/.test(part))) return { error: "Each ZIP code is 5 digits, separated by commas." };
  if (parts.length > MAX_ZIPS) return { error: `At most ${MAX_ZIPS} ZIP codes.` };
  return { zips: parts.sort() };
}

const row = "flex cursor-pointer items-start gap-3 rounded-lg border border-border px-3 py-2.5 text-sm hover:border-stone-300 has-[:focus-visible]:ring-3 has-[:focus-visible]:ring-ring/50 has-[:checked]:border-orange-400 has-[:checked]:bg-orange-50/40";

/**
 * The roofing alert email: how often, what it carries, and which ZIP codes its homes come from.
 * Every choice saves right away; the ZIP codes save with their button. Homes are only offered
 * where roof leads are open to the account, which the API decides. With `phone`, the same leads
 * can also come as a text message, which has its own switch and does not need the email on.
 */
export function RoofAlertForm({ initial, phone }: { initial: RoofAlertPreferences; phone?: TextPhone }) {
  const getToken = useApiToken();
  const [saved, setSaved] = useState(initial);
  const [zipText, setZipText] = useState(initial.zips.join(", "));
  const [zipError, setZipError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const on = saved.frequency !== "NONE" || saved.text === true;

  const save = async (change: Partial<RoofAlertUpdate>, message: string) => {
    if (saving) return;
    const previous = saved;
    setSaved({ ...saved, ...change }); // optimistic
    setSaving(true);
    try {
      const next = await updateRoofAlerts({ frequency: saved.frequency, ...change }, await getToken());
      setSaved(next);
      toast.success(message);
    } catch (err) {
      setSaved(previous);
      reportMutationError(err, "Could not update roofing alerts");
    } finally {
      setSaving(false);
    }
  };

  const chooseFrequency = (value: RoofAlertFrequency) => {
    if (value === saved.frequency) return;
    // Nothing ticked would be an alert about nothing: switching on brings posts back.
    const empty = value !== "NONE" && !saved.posts && !saved.homes;
    void save(empty ? { frequency: value, posts: true } : { frequency: value }, SAVED[value]);
  };

  const toggle = (kind: "posts" | "homes") => {
    const next = { posts: saved.posts, homes: saved.homes, [kind]: !saved[kind] };
    if (on && !next.posts && !next.homes) {
      toast.error("Keep at least one, or turn the alert off.");
      return;
    }
    void save({ [kind]: next[kind] }, "Roofing alert contents saved");
  };

  const saveZips = (event: React.FormEvent) => {
    event.preventDefault();
    const parsed = parseZips(zipText);
    if ("error" in parsed) {
      setZipError(parsed.error);
      return;
    }
    setZipError(null);
    setZipText(parsed.zips.join(", "));
    void save({ zips: parsed.zips },
      parsed.zips.length === 0 ? "Homes from every ZIP code" : `Homes from ${parsed.zips.length} ZIP code${parsed.zips.length === 1 ? "" : "s"}`);
  };

  return (
    <div className="space-y-5">
      <fieldset className="space-y-2" aria-busy={saving}>
        <legend className="mb-2 text-xs font-semibold uppercase tracking-wide text-stone-500">How often</legend>
        {FREQUENCIES.map((option) => (
          <label key={option.value} className={row}>
            <input type="radio" name="roof-alert-frequency" value={option.value}
              checked={saved.frequency === option.value} onChange={() => chooseFrequency(option.value)}
              className="mt-1 size-4 accent-orange-500" />
            <span>
              <span className="block font-medium text-stone-900">{option.label}</span>
              <span className="block text-stone-500">{option.description}</span>
            </span>
          </label>
        ))}
      </fieldset>

      <fieldset className="space-y-2" aria-busy={saving}>
        <legend className="mb-2 text-xs font-semibold uppercase tracking-wide text-stone-500">What to include</legend>
        <label className={row}>
          <input type="checkbox" name="roof-alert-posts" checked={saved.posts} onChange={() => toggle("posts")}
            className="mt-1 size-4 accent-orange-500" />
          <span>
            <span className="block font-medium text-stone-900">Posts asking for a roofer</span>
            <span className="block text-stone-500">
              New public posts in Social leads. An alert says where and when; the post itself is in PermitTorch.
            </span>
          </span>
        </label>
        {saved.homesAvailable && (
          <label className={row}>
            <input type="checkbox" name="roof-alert-homes" checked={saved.homes} onChange={() => toggle("homes")}
              className="mt-1 size-4 accent-orange-500" />
            <span>
              <span className="block font-medium text-stone-900">Homes newly listed with an older roof</span>
              <span className="block text-stone-500">
                Homes added to Roof leads whose record dates the roof 15 or more years back, best score first.
              </span>
            </span>
          </label>
        )}
      </fieldset>

      {saved.homesAvailable && saved.homes && (
        <form onSubmit={saveZips} className="space-y-2" noValidate>
          <label htmlFor="roof-alert-zips" className="block text-xs font-semibold uppercase tracking-wide text-stone-500">
            Only homes in these ZIP codes (optional)
          </label>
          <div className="flex flex-wrap gap-2">
            <input id="roof-alert-zips" name="zips" inputMode="numeric" autoComplete="off" value={zipText}
              onChange={(event) => setZipText(event.target.value)} placeholder="77550, 77023"
              aria-invalid={zipError ? true : undefined} aria-describedby="roof-alert-zips-help"
              className="h-10 min-w-0 flex-1 basis-56 rounded-lg border border-border bg-white px-3 text-base text-stone-900 placeholder:text-stone-400 focus-visible:ring-3 focus-visible:ring-ring/50 focus-visible:outline-none sm:text-sm" />
            <Button type="submit" variant="outline" className="h-10" disabled={saving}>Save ZIP codes</Button>
          </div>
          <p id="roof-alert-zips-help" role={zipError ? "alert" : undefined}
            className={zipError ? "text-sm text-red-600" : "text-xs text-stone-500"}>
            {zipError ?? "Leave empty for every ZIP code on the list."}
          </p>
        </form>
      )}

      {phone && (
        <TextAlertSection initial={phone} text={saved.text === true} saving={saving}
          onText={(value) => {
            // Nothing ticked would be a text about nothing: switching on brings posts back.
            const empty = value && !saved.posts && !saved.homes;
            return save(empty ? { text: value, posts: true } : { text: value },
              value ? "Roofing texts on" : "Roofing texts turned off");
          }} />
      )}
    </div>
  );
}
