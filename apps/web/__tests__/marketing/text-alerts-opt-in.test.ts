import { readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";

// The carrier review of the text alert number is given this address as proof of how a user
// agrees to texts, so the picture has to stay published at exactly this path.
describe("text alert opt-in picture", () => {
  it("is published as a PNG at /text-alerts-opt-in.png", () => {
    const bytes = readFileSync(join(process.cwd(), "public", "text-alerts-opt-in.png"));
    expect([...bytes.subarray(0, 8)]).toEqual([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]);
  });
});
