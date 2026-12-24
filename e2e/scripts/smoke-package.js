const { chromium, expect } = require("@playwright/test");

async function main(origin) {
  if (!/^http:\/\/127\.0\.0\.1:\d+$/.test(origin)) throw new Error("Expected a loopback server");
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage({ baseURL: origin, serviceWorkers: "block" });
    const errors = [];
    page.on("pageerror", error => errors.push(error.message));
    await page.route("**/*", route => new URL(route.request().url()).origin === origin
      ? route.continue() : route.abort());
    for (const path of ["/api/posts?page=1&pageSize=1", "/api/auth/providers"]) {
      const response = await page.request.get(path, { maxRedirects: 0 });
      expect(response.status()).toBe(200);
      expect(await response.json()).toBeTruthy();
    }
    const response = await page.goto("/", { waitUntil: "domcontentloaded" });
    expect(response.status()).toBe(200);
    // The authorizing view temporarily nests MainLayout before the home route renders.
    await expect(page.locator("main .feed-surface")).toBeVisible({ timeout: 45_000 });
    await expect(page.getByTestId("site-footer")).toHaveCount(1);
    await expect(page.getByTestId("site-footer")).toBeVisible({ timeout: 45_000 });
    expect(errors).toEqual([]);
  } finally {
    await browser.close();
  }
}

main(process.argv[2]).catch(error => {
  console.error(error);
  process.exitCode = 1;
});
