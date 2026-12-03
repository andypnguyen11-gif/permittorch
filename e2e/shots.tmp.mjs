import { chromium } from "@playwright/test";
import { readFileSync, existsSync } from "node:fs";
const S = process.env.S, base = "https://permittorch.com";
const email = "screenshots@permittorch.com", password = readFileSync(`${S}/shot-pw.txt`, "utf8").trim();
const mode = process.argv[2];
const browser = await chromium.launch();
const ctx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, deviceScaleFactor: 2,
  storageState: existsSync(`${S}/state.json`) ? `${S}/state.json` : undefined });
const page = await ctx.newPage();
if (mode === "signup") {
  await page.goto(`${base}/signup`);
  await page.getByLabel("Email", { exact: true }).fill(email);
  await page.getByLabel("Password", { exact: true }).fill(password);
  await page.getByRole("button", { name: "Create account", exact: true }).click();
  await page.waitForURL("**/app/**", { timeout: 40000 });
  const box = page.getByRole("checkbox", { name: /I have read and agree/ });
  await box.waitFor({ timeout: 20000 }); await box.check();
  await page.getByRole("button", { name: "Agree and continue" }).click();
  await page.waitForTimeout(4000);
  await ctx.storageState({ path: `${S}/state.json` });
  console.log("signed up", page.url());
} else {
  const shots = JSON.parse(process.argv[3]);
  for (const [name, path] of shots) {
    await page.goto(`${base}${path}`, { waitUntil: "networkidle" });
    await page.waitForTimeout(1500);
    await page.screenshot({ path: `${S}/shots/${name}.png`, fullPage: true });
    console.log(name, page.url(), await page.locator("h1").first().textContent());
  }
}
await browser.close();
