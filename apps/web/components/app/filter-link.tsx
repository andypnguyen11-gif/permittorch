import type { ComponentProps } from "react";

/**
 * A link that changes only the filters of the page it is on: a tab, a page number, a search word.
 * It loads the document afresh, as the filter forms on these pages do.
 *
 * Why not next/link: in production, Next's client navigation between two addresses of one route
 * stalled more often than not. The response arrived whole and the page never changed, in Chromium,
 * Chrome and WebKit alike, and every later link on that page was dead until a reload. A document
 * load never stalled. Links to another route are not affected and keep using next/link.
 */
export function FilterLink(props: ComponentProps<"a">) {
  return <a {...props} />;
}
