const { test, expect } = require("@playwright/test");
const fs = require("fs");
const path = require("path");
const { createRichViewerPost, getPathSegment, openViewerFromDetails } = require("./helpers/viewer-scenario");

test.describe.configure({ mode: "serial" });
const RESET_TOKEN = process.env.E2E_RESET_TOKEN || "local-e2e-reset-token";
const developmentConfig = JSON.parse(
  fs.readFileSync(
    path.resolve(__dirname, "../../MiniPainterHub.Server/appsettings.Development.json"),
    "utf8",
  ),
);
const seedCredentials = developmentConfig.DevelopmentSeedCredentials || {};
const USER_PASSWORD = requireSeedCredential("UserPassword", process.env.E2E_USER_PASSWORD || seedCredentials.UserPassword);
const ADMIN_PASSWORD = requireSeedCredential("AdminPassword", process.env.E2E_ADMIN_PASSWORD || seedCredentials.AdminPassword);
const SAMPLE_IMAGE_PATH = path.resolve(
  __dirname,
  "../../MiniPainterHub.Server/wwwroot/uploads/images/9_minis1.jpg",
);
const VIEWER_RATIO_EXPECTATIONS = [
  { key: "portrait916", ratio: 9 / 16 },
  { key: "portrait23", ratio: 2 / 3 },
  { key: "square", ratio: 1 },
  { key: "landscape43", ratio: 4 / 3 },
  { key: "wide169", ratio: 16 / 9 },
  { key: "panorama219", ratio: 21 / 9 },
];

function requireSeedCredential(name, value) {
  if (!value) {
    throw new Error(`Missing e2e seed credential: ${name}`);
  }

  return value;
}

function expectWithinTolerance(actual, expected, tolerance = 4) {
  expect(Math.abs(actual - expected)).toBeLessThanOrEqual(tolerance);
}

function expectBoxContainedWithin(childBox, containerBox, label, tolerance = 2) {
  expect(childBox, `Expected ${label} to have a layout box.`).toBeTruthy();
  expect(containerBox, `Expected the ${label} container to have a layout box.`).toBeTruthy();
  expect(childBox.x, `Expected ${label} to stay inside its container horizontally.`).toBeGreaterThanOrEqual(containerBox.x - tolerance);
  expect(childBox.y, `Expected ${label} to stay inside its container vertically.`).toBeGreaterThanOrEqual(containerBox.y - tolerance);
  expect(childBox.x + childBox.width, `Expected ${label} to stay inside its container horizontally.`).toBeLessThanOrEqual(containerBox.x + containerBox.width + tolerance);
  expect(childBox.y + childBox.height, `Expected ${label} to stay inside its container vertically.`).toBeLessThanOrEqual(containerBox.y + containerBox.height + tolerance);
}

function expectBoxesNotOverlapping(firstBox, secondBox, firstLabel, secondLabel, tolerance = 2) {
  const overlaps = firstBox.x < (secondBox.x + secondBox.width - tolerance)
    && secondBox.x < (firstBox.x + firstBox.width - tolerance)
    && firstBox.y < (secondBox.y + secondBox.height - tolerance)
    && secondBox.y < (firstBox.y + firstBox.height - tolerance);

  expect(overlaps, `Expected ${firstLabel} and ${secondLabel} not to overlap.`).toBeFalsy();
}

async function expectViewerComposerLayout(page) {
  const sidePanel = page.getByTestId("viewer-side-panel");
  const composer = sidePanel.getByTestId("viewer-comment-composer");
  const input = composer.getByTestId("comment-input");
  const actions = composer.getByTestId("comment-actions");
  const attachMark = actions.getByTestId("comment-attach-mark");
  const submit = actions.getByTestId("comment-submit");

  await expect(composer).toBeVisible();
  await expect(input).toBeVisible();
  await expect(actions).toBeVisible();
  await expect(attachMark).toBeVisible();
  await expect(submit).toBeVisible();

  const [sidePanelBox, composerBox, inputBox, actionsBox, attachMarkBox, submitBox] = await Promise.all([
    sidePanel.boundingBox(),
    composer.boundingBox(),
    input.boundingBox(),
    actions.boundingBox(),
    attachMark.boundingBox(),
    submit.boundingBox(),
  ]);

  expectBoxContainedWithin(composerBox, sidePanelBox, "viewer comment composer");
  expectBoxContainedWithin(inputBox, composerBox, "viewer comment input");
  expectBoxContainedWithin(actionsBox, composerBox, "viewer comment actions");
  expectBoxContainedWithin(attachMarkBox, actionsBox, "attach mark control");
  expectBoxContainedWithin(submitBox, actionsBox, "post control");
  expectBoxesNotOverlapping(inputBox, actionsBox, "viewer comment input", "viewer comment actions");
  expectBoxesNotOverlapping(attachMarkBox, submitBox, "attach mark control", "post control");
  expect(actionsBox.y).toBeGreaterThanOrEqual(inputBox.y + inputBox.height - 2);
  expect(actionsBox.y - (inputBox.y + inputBox.height)).toBeLessThanOrEqual(24);
  const actionLayout = await actions.evaluate((element) => {
    const style = window.getComputedStyle(element);
    return {
      display: style.display,
      gridTemplateColumns: style.gridTemplateColumns,
      width: style.width,
    };
  });
  expect(Math.abs(attachMarkBox.y - submitBox.y), `Expected compact actions to share one row. Layout: ${JSON.stringify(actionLayout)}`).toBeLessThanOrEqual(2);
}

async function expectPageCommentComposerLayout(page) {
  const section = page.getByTestId("post-details-comments");
  const composer = page.getByTestId("post-details-comment-composer");
  const input = composer.getByTestId("comment-input");
  const actions = composer.getByTestId("comment-actions");
  const attachMark = actions.getByTestId("comment-attach-mark");
  const submit = actions.getByTestId("comment-submit");

  await expect(section).toBeVisible();
  await expect(composer).toBeVisible();
  await expect(input).toBeVisible();
  await expect(actions).toBeVisible();
  await expect(attachMark).toBeVisible();
  await expect(submit).toBeVisible();

  const [sectionBox, composerBox, inputBox, actionsBox, attachMarkBox, submitBox] = await Promise.all([
    section.boundingBox(),
    composer.boundingBox(),
    input.boundingBox(),
    actions.boundingBox(),
    attachMark.boundingBox(),
    submit.boundingBox(),
  ]);

  expectBoxContainedWithin(composerBox, sectionBox, "page comment composer");
  expectBoxContainedWithin(inputBox, composerBox, "page comment input");
  expectBoxContainedWithin(actionsBox, composerBox, "page comment actions");
  expectBoxContainedWithin(attachMarkBox, actionsBox, "page attach point control");
  expectBoxContainedWithin(submitBox, actionsBox, "page post comment control");
  expectBoxesNotOverlapping(inputBox, actionsBox, "page comment input", "page comment actions");
  expectBoxesNotOverlapping(attachMarkBox, submitBox, "page attach point control", "page post comment control");
}

async function expectViewerControlsHidden(page) {
  const stageSurface = page.locator(".viewer-shell__stage-surface");
  await expect(stageSurface).not.toHaveClass(/is-controls-visible/, { timeout: 2_400 });
  await expect(page.locator(".viewer-shell__stage-page-count")).toHaveCSS("opacity", "0");
  await expect(page.locator(".viewer-shell__stage-chrome .viewer-toolbar__top")).toHaveCSS("opacity", "0");
  await expect(page.getByTestId("viewer-rail-zoom")).toHaveCSS("opacity", "0");
  await expect(page.getByTestId("viewer-rail-utility")).toHaveCSS("opacity", "0");
}

async function expectAdminViewerFilterLayout(page) {
  const sidePanel = page.getByTestId("viewer-side-panel");
  const commentsScroll = sidePanel.getByTestId("viewer-comments-scroll");
  const composerSticky = sidePanel.getByTestId("viewer-composer-sticky");
  const visibilityFilter = sidePanel.getByTestId("comment-visibility-filter");
  const visibilitySelect = visibilityFilter.getByTestId("comment-visibility-select");

  await expect(commentsScroll).toBeVisible();
  await expect(visibilityFilter).toBeVisible();
  await expect(visibilitySelect).toBeVisible();
  await expect(visibilitySelect).toHaveValue("active");
  await commentsScroll.evaluate((element) => {
    element.scrollTop = 0;
  });

  const [sidePanelBox, composerStickyBox, filterBox, selectBox] = await Promise.all([
    sidePanel.boundingBox(),
    composerSticky.boundingBox(),
    visibilityFilter.boundingBox(),
    visibilitySelect.boundingBox(),
  ]);

  expectBoxContainedWithin(filterBox, sidePanelBox, "viewer visibility filter");
  expectBoxContainedWithin(selectBox, filterBox, "viewer visibility selector");
  expectBoxContainedWithin(composerStickyBox, sidePanelBox, "viewer comment composer footer");
  expectBoxesNotOverlapping(filterBox, composerStickyBox, "viewer visibility filter", "viewer comment composer footer");
}

function cssRgb(value) {
  const match = value.match(/rgba?\(\s*([\d.]+)[,\s]+([\d.]+)[,\s]+([\d.]+)/i);
  if (!match) {
    throw new Error(`Unable to parse CSS color '${value}'.`);
  }

  return match.slice(1, 4).map(Number);
}

function contrastRatio(foreground, background) {
  const luminance = (color) => {
    const channels = cssRgb(color).map((channel) => {
      const normalized = channel / 255;
      return normalized <= 0.04045
        ? normalized / 12.92
        : ((normalized + 0.055) / 1.055) ** 2.4;
    });

    return (0.2126 * channels[0]) + (0.7152 * channels[1]) + (0.0722 * channels[2]);
  };

  const lighter = Math.max(luminance(foreground), luminance(background));
  const darker = Math.min(luminance(foreground), luminance(background));
  return (lighter + 0.05) / (darker + 0.05);
}

async function getViewerBoxes(page) {
  const [stageSurfaceBox, stageBox, fitBox, imageBox] = await Promise.all([
    page.locator(".viewer-shell__stage-surface").boundingBox(),
    page.getByTestId("viewer-stage").boundingBox(),
    page.getByTestId("viewer-stage-fitbox").boundingBox(),
    page.getByTestId("viewer-stage-image").boundingBox(),
  ]);

  expect(stageSurfaceBox).toBeTruthy();
  expect(stageBox).toBeTruthy();
  expect(fitBox).toBeTruthy();
  expect(imageBox).toBeTruthy();

  return { stageSurfaceBox, stageBox, fitBox, imageBox };
}

async function expectStageNavControlsFit(page, stageSurfaceBox) {
  const controls = [
    page.getByTestId("viewer-stage-prev"),
    page.getByTestId("viewer-stage-next"),
  ];

  for (const control of controls) {
    const box = await control.boundingBox();
    expect(box).toBeTruthy();
    expect(await control.getAttribute("title")).toBeNull();
    expect(box.width).toBeLessThanOrEqual(68);
    expect(box.height).toBeLessThanOrEqual(68);
    expect(box.width / box.height).toBeGreaterThan(0.82);
    expect(box.width / box.height).toBeLessThan(1.22);
    expect(box.x).toBeGreaterThanOrEqual(stageSurfaceBox.x - 1);
    expect(box.y).toBeGreaterThanOrEqual(stageSurfaceBox.y - 1);
    expect(box.x + box.width).toBeLessThanOrEqual(stageSurfaceBox.x + stageSurfaceBox.width + 1);
    expect(box.y + box.height).toBeLessThanOrEqual(stageSurfaceBox.y + stageSurfaceBox.height + 1);
  }
}

async function expectRightStageControlRailAligned(page) {
  const close = page.getByTestId("viewer-close");
  const fullscreen = page.getByTestId("viewer-fullscreen");
  const closeBox = await close.boundingBox();

  expect(closeBox).toBeTruthy();

  if (await fullscreen.isVisible()) {
    const fullscreenBox = await fullscreen.boundingBox();
    expect(fullscreenBox).toBeTruthy();
    expectWithinTolerance(closeBox.x + (closeBox.width / 2), fullscreenBox.x + (fullscreenBox.width / 2), 2);
    expectWithinTolerance(closeBox.width, fullscreenBox.width, 2);
    expect(closeBox.y + closeBox.height).toBeLessThan(fullscreenBox.y);
  }
}

async function expectStagePaginationPlaced(page, stageSurfaceBox) {
  const pager = page.getByTestId("viewer-stage-pager");
  const [pagerBox, previousBox, countBox, nextBox] = await Promise.all([
    pager.boundingBox(),
    page.getByTestId("viewer-stage-prev").boundingBox(),
    page.getByTestId("viewer-stage-page-count").boundingBox(),
    page.getByTestId("viewer-stage-next").boundingBox(),
  ]);

  expect(pagerBox).toBeTruthy();
  expect(previousBox).toBeTruthy();
  expect(countBox).toBeTruthy();
  expect(nextBox).toBeTruthy();
  expectWithinTolerance(pagerBox.x, stageSurfaceBox.x, 2);
  expectWithinTolerance(pagerBox.width, stageSurfaceBox.width, 2);
  expect(previousBox.x).toBeGreaterThanOrEqual(stageSurfaceBox.x + 6);
  expect(nextBox.x + nextBox.width).toBeLessThanOrEqual(stageSurfaceBox.x + stageSurfaceBox.width - 6);
  expect(countBox.y).toBeGreaterThanOrEqual(stageSurfaceBox.y + 6);
  expectWithinTolerance(
    countBox.x + (countBox.width / 2),
    stageSurfaceBox.x + (stageSurfaceBox.width / 2),
    3,
  );
  expectWithinTolerance(previousBox.y + (previousBox.height / 2), nextBox.y + (nextBox.height / 2), 2);
}

async function getScrollLockState(page) {
  return page.evaluate(() => ({
    bodyOverflow: document.body.style.overflow,
    bodyPaddingRight: document.body.style.paddingRight,
    documentOverflow: document.documentElement.style.overflow,
  }));
}

async function expectViewerScrollLocked(page) {
  await expect.poll(async () => (await getScrollLockState(page)).bodyOverflow).toBe("hidden");
  await expect.poll(async () => (await getScrollLockState(page)).documentOverflow).toBe("hidden");
}

async function expectViewerScrollReleased(page) {
  await expect.poll(async () => (await getScrollLockState(page)).bodyOverflow).toBe("");
  await expect.poll(async () => (await getScrollLockState(page)).bodyPaddingRight).toBe("");
  await expect.poll(async () => (await getScrollLockState(page)).documentOverflow).toBe("");
}

async function resetAppState(request) {
  const response = await request.post("/api/test-support/reset", {
    headers: {
      "X-Test-Support-Token": RESET_TOKEN,
    },
  });
  expect(response.ok(), `Reset failed with HTTP ${response.status()}`).toBeTruthy();
}

async function clearAuth(page) {
  await page.goto("/");
  await page.evaluate(() => localStorage.removeItem("authToken"));
}

async function loginAsSeedUser(page, loginUrl = "/login") {
  await page.goto(loginUrl);
  await page.getByTestId("login-username").fill("user");
  await page.getByTestId("login-password").fill(USER_PASSWORD);
  await page.getByTestId("login-submit").click();
  await expect(page.getByTestId("nav-account")).toBeVisible();
}

async function loginAsAdmin(page) {
  await page.goto("/login");
  await page.getByTestId("login-username").fill("admin");
  await page.getByTestId("login-password").fill(ADMIN_PASSWORD);
  await page.getByTestId("login-submit").click();
  await expect(page.getByTestId("nav-account")).toBeVisible();
}

async function loginViaApi(request, userName, password) {
  const response = await request.post("/api/auth/login", {
    data: {
      userName,
      password,
    },
  });

  expect(response.ok(), `Login API failed with HTTP ${response.status()}`).toBeTruthy();
  const payload = await response.json();
  expect(payload?.token, "Login API did not return a token.").toBeTruthy();
  return payload.token;
}

async function sendAuthedRequest(request, token, method, url, data) {
  const response = await request.fetch(url, {
    method,
    headers: {
      Authorization: `Bearer ${token}`,
    },
    data,
  });

  expect(response.ok(), `${method} ${url} failed with HTTP ${response.status()}`).toBeTruthy();
  return response;
}

async function ensureProfileForToken(request, token, details) {
  let response = await request.fetch("/api/profiles/me", {
    headers: {
      Authorization: `Bearer ${token}`,
    },
  });

  if (response.status() === 404) {
    await sendAuthedRequest(request, token, "POST", "/api/profiles/me", details);
    response = await request.fetch("/api/profiles/me", {
      headers: {
        Authorization: `Bearer ${token}`,
      },
    });
  }

  expect(response.ok(), `GET /api/profiles/me failed with HTTP ${response.status()}`).toBeTruthy();
  return response.json();
}

async function createPost(page, suffix, options = {}) {
  const title = `Smoke title ${suffix}`;
  const content = `Smoke content ${suffix}`;
  const tags = options.tags || "";

  await page.goto("/posts/new");
  await page.getByTestId("create-post-title").fill(title);
  await page.getByTestId("create-post-content").fill(content);
  if (tags) {
    await page.getByTestId("create-post-tags-toggle").click();
    await page.getByTestId("create-post-tags").fill(tags);
  }
  if (options.imagePath) {
    await page.getByTestId("create-post-images").setInputFiles(options.imagePath);
  }
  await page.getByTestId("create-post-submit").click();

  await expect(page).toHaveURL(/\/posts\/\d+$/);
  await expect(page.getByTestId("post-title")).toHaveText(title);

  return { title, content, tags };
}

async function setAdminControl(request, token, key, enabled) {
  const response = await request.put(`/api/admin/controls/${encodeURIComponent(key)}`, {
    headers: {
      Authorization: `Bearer ${token}`,
    },
    data: {
      enabled,
      reason: enabled ? "Smoke test reset" : "Smoke test pause",
      message: enabled ? null : "Temporarily paused by smoke test",
    },
  });

  expect(response.ok(), `PUT control ${key} failed with HTTP ${response.status()}`).toBeTruthy();
  return response.json();
}

async function createHobbyProjectViaApi(request, token, suffix) {
  const response = await sendAuthedRequest(request, token, "POST", "/api/projects", {
    title: `Smoke project ${suffix}`,
    description: `A complete hobby project lifecycle created by the ${suffix} smoke scenario.`,
    kind: "Army",
    gameSystem: "Smokehammer",
    factionTheme: "Integration guard",
    goal: "Verify every v1 lifecycle transition",
  });
  return response.json();
}

async function createImagePostViaApi(request, token, suffix, options = {}) {
  const response = await sendAuthedRequest(request, token, "POST", "/api/posts", {
    title: `Project image ${suffix}`,
    content: `Image-backed progress update for ${suffix}.`,
    tags: ["project-smoke"],
    images: [{
      imageUrl: "/uploads/images/9_minis1.jpg",
      previewUrl: "/uploads/images/9_minis1.jpg",
      thumbnailUrl: "/uploads/images/9_minis1.jpg",
      width: 1600,
      height: 1200,
    }],
    projectId: options.projectId ?? null,
    milestoneLabel: options.milestoneLabel ?? null,
  });
  return response.json();
}

test.beforeEach(async ({ page, request }) => {
  await resetAppState(request);
  await clearAuth(page);
});

test("public shell exposes canonical SEO metadata, robots, sitemap, and real 404s", async ({ request }) => {
  const home = await request.get("/");
  expect(home.ok()).toBeTruthy();
  const homeHtml = await home.text();
  expect(homeHtml).toContain("Roll &amp; Paint | Miniature Painting Community</title>");
  expect(homeHtml).toContain('<link rel="canonical" href="https://rollandpaint.com/"');
  expect(homeHtml).toContain('<meta property="og:site_name" content="Roll &amp; Paint"');
  expect(homeHtml).toContain("data-rp-seo-snapshot");

  const robots = await request.get("/robots.txt");
  expect(robots.ok()).toBeTruthy();
  expect(await robots.text()).toContain("Sitemap: https://rollandpaint.com/sitemap.xml");

  const sitemap = await request.get("/sitemap.xml");
  expect(sitemap.ok()).toBeTruthy();
  const sitemapXml = await sitemap.text();
  expect(sitemapXml).toContain("<loc>https://rollandpaint.com/</loc>");
  expect(sitemapXml).toContain("<loc>https://rollandpaint.com/posts/");

  const missing = await request.get("/this-page-does-not-exist");
  expect(missing.status()).toBe(404);
  expect(await missing.text()).toContain('<meta name="robots" content="noindex,nofollow"');
});

test("retired community addresses open the latest feed", async ({ page }) => {
  for (const path of ["/posts/top", "/home", "/posts/all"]) {
    await page.goto(path);
    await expect(page).toHaveURL("/");
    await expect(page.locator(".feed-surface")).toBeVisible();
  }
});

test("signing in with a retired return address opens the latest feed", async ({ page }) => {
  await loginAsSeedUser(page, "/login?returnUrl=%2Fposts%2Ftop");
  await expect(page).toHaveURL("/");
  await expect(page.locator(".feed-surface")).toBeVisible();
});

test("login with seeded user succeeds", async ({ page }) => {
  await loginAsSeedUser(page);
  await expect(page).toHaveURL(/\/$/);
});

test("new and returning Google user completes the full fake-provider flow", async ({ page }) => {
  await page.goto("/register?returnUrl=%2Fprofile");
  await expect(page.getByTestId("google-signin-link")).toBeVisible();
  await page.getByTestId("google-signin-link").click();
  await expect(page).toHaveURL(/\/auth\/external\/complete-registration$/);
  await expect(page.getByText("google-user@example.test")).toBeVisible();

  await page.getByTestId("external-registration-username").fill("googlepainter");
  const registrationResponsePromise = page.waitForResponse((response) =>
    response.request().method() === "POST" && response.url().endsWith("/api/auth/external/register"));
  await page.getByTestId("external-registration-submit").click();
  const registrationResponse = await registrationResponsePromise;
  if (!registrationResponse.ok()) {
    const responseBody = await registrationResponse.text().catch(() => "<response body unavailable>");
    throw new Error(`External registration failed with HTTP ${registrationResponse.status()}: ${responseBody}`);
  }
  await expect(page).toHaveURL(/\/profile$/);
  await expect(page.getByTestId("nav-account")).toBeVisible();

  await page.getByTestId("nav-account").click();
  await page.getByTestId("nav-logout").click();
  await expect(page).toHaveURL(/\/login$/);
  await page.goto("/api/auth/google/start?returnUrl=https%3A%2F%2Fevil.example%2Fphish");
  await expect(page).toHaveURL(/\/$/);
  await expect(page.getByTestId("nav-account")).toBeVisible();
});

test("new and returning Discord user completes the full fake-provider flow", async ({ page }) => {
  await page.goto("/register?returnUrl=%2Fprofile");
  await expect(page.getByTestId("discord-signin-link")).toBeVisible();
  await page.getByTestId("discord-signin-link").click();
  await expect(page).toHaveURL(/\/auth\/external\/complete-registration$/);
  await expect(page.getByText("discord-user@example.test")).toBeVisible();
  await expect(page.getByText(/Discord confirmed/)).toBeVisible();

  await page.getByTestId("external-registration-username").fill("discordpainter");
  await page.getByTestId("external-registration-submit").click();
  await expect(page).toHaveURL(/\/profile$/);
  await expect(page.getByTestId("nav-account")).toBeVisible();

  await page.getByTestId("nav-account").click();
  await page.getByTestId("nav-logout").click();
  await page.goto("/api/auth/discord/start?returnUrl=https%3A%2F%2Fevil.example%2Fphish");
  await expect(page).toHaveURL(/\/$/);
  await expect(page.getByTestId("nav-account")).toBeVisible();
});

test("Discord rejects identities without a verified usable email", async ({ page }) => {
  for (const scenario of ["unverified", "missing-email", "bot", "system"]) {
    await page.goto(`/api/auth/discord/start?fake=${scenario}`);
    await expect(page.getByTestId("external-auth-result-title")).toContainText("You're not signed in yet");
    await expect(page.getByTestId("nav-login")).toBeVisible();
  }
});

test("Google email conflict never merges and can be linked after password sign-in", async ({ page }) => {
  await page.goto("/api/auth/google/start?fake=conflict");
  await expect(page.getByTestId("external-auth-result-title")).toContainText("You already have an account");
  await expect(page.getByTestId("external-auth-result-message")).toContainText("Then connect Google under Sign-in methods.");

  await loginAsSeedUser(page);
  await page.goto("/account/sign-in-methods");
  await expect(page.getByTestId("connect-google")).toBeVisible();
  const token = await page.evaluate(() => localStorage.getItem("authToken"));
  const intent = await page.context().request.post("/api/auth/google/link-intent", {
    headers: { Authorization: `Bearer ${token}` },
  });
  expect(intent.ok(), `Link intent failed with HTTP ${intent.status()}`).toBeTruthy();
  const intentBody = await intent.json();
  await page.goto(`${intentBody.startUrl}&fake=conflict`);
  await expect(page).toHaveURL(/\/account\/sign-in-methods\?linked=true&provider=Google$/);
  await expect(page.getByTestId("google-link-success")).toContainText("Google is connected");

  await page.getByTestId("nav-account").click();
  await page.getByTestId("nav-logout").click();
  await page.goto("/api/auth/google/start?fake=conflict");
  await expect(page).toHaveURL(/\/$/);
  await expect(page.getByTestId("nav-account")).toBeVisible();
});

test("Google and Discord can be linked to the same password account", async ({ page }) => {
  await loginAsSeedUser(page);
  const token = await page.evaluate(() => localStorage.getItem("authToken"));

  for (const provider of ["google", "discord"]) {
    const intent = await page.context().request.post(`/api/auth/${provider}/link-intent`, {
      headers: { Authorization: `Bearer ${token}` },
    });
    expect(intent.ok(), `${provider} link intent failed with HTTP ${intent.status()}`).toBeTruthy();
    const intentBody = await intent.json();
    await page.goto(`${intentBody.startUrl}&fake=conflict`);
    await expect(page).toHaveURL(new RegExp(`/account/sign-in-methods\\?linked=true&provider=${provider === "google" ? "Google" : "Discord"}$`));
  }

  await expect(page.getByTestId("disconnect-google")).toBeVisible();
  await expect(page.getByTestId("disconnect-discord")).toBeVisible();
});

test("Google-only user can set a password, disconnect Google, and retain local access", async ({ page }) => {
  await page.goto("/api/auth/google/start");
  await expect(page).toHaveURL(/\/auth\/external\/complete-registration$/);
  await page.getByTestId("external-registration-username").fill("googleonly");
  await page.getByTestId("external-registration-submit").click();
  await expect(page.getByTestId("nav-account")).toBeVisible();

  await page.goto("/account/sign-in-methods");
  await expect(page.getByTestId("google-disconnect-blocked")).toBeVisible();
  await page.getByTestId("set-password-new").fill("GoogleLocal123!");
  await page.getByTestId("set-password-confirm").fill("GoogleLocal123!");
  await page.getByTestId("set-password-submit").click();
  await expect(page.getByTestId("sign-in-methods-status")).toContainText("Your password is set");

  await page.getByTestId("disconnect-google").click();
  await page.getByTestId("disconnect-google-confirm").click();
  await expect(page.getByTestId("sign-in-methods-status")).toContainText("Google is disconnected");

  await page.getByTestId("nav-account").click();
  await page.getByTestId("nav-logout").click();
  await page.goto("/api/auth/google/start");
  await expect(page.getByTestId("external-auth-result-title")).toContainText("You already have an account");

  await page.goto("/login");
  await page.getByTestId("login-username").fill("googleonly");
  await page.getByTestId("login-password").fill("GoogleLocal123!");
  await page.getByTestId("login-submit").click();
  await expect(page).toHaveURL(/\/$/);
  await expect(page.getByTestId("nav-account")).toBeVisible();
});

test("Google callback exposes cancellation and expiry without changing authentication", async ({ page }) => {
  await page.goto("/api/auth/google/start?fake=cancel");
  await expect(page.getByTestId("external-auth-result-title")).toContainText("You're not signed in yet");
  await expect(page.getByTestId("nav-login")).toBeVisible();

  await page.goto("/api/auth/google/start?fake=expired");
  await expect(page.getByTestId("external-auth-result-title")).toContainText("You're not signed in yet");
  await expect(page.getByTestId("nav-login")).toBeVisible();
});

test("Google controls stay hidden when the provider is disabled", async ({ page }) => {
  await page.route("**/api/auth/providers", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({
        google: { name: "Google", displayName: "Google", enabled: false },
        discord: { name: "Discord", displayName: "Discord", enabled: false },
        supportEmail: null,
      }),
    });
  });

  await page.goto("/login");
  await expect(page.getByTestId("google-signin-link")).toHaveCount(0);
  await expect(page.getByTestId("login-form")).toBeVisible();

  await page.goto("/register");
  await expect(page.getByTestId("google-signin-link")).toHaveCount(0);
  await expect(page.getByTestId("register-form")).toBeVisible();
});

test("Google registration respects the registration control", async ({ page, request }) => {
  const adminToken = await loginViaApi(request, "admin", ADMIN_PASSWORD);
  await setAdminControl(request, adminToken, "new-registrations", false);

  await page.goto("/api/auth/google/start");
  await expect(page).toHaveURL(/\/auth\/external\/complete-registration$/);
  await page.getByTestId("external-registration-username").fill("blockedgoogle");
  await page.getByTestId("external-registration-submit").click();

  await expect(page.getByTestId("external-registration-error")).toContainText("Joining is paused");
  await expect(page.getByTestId("nav-login")).toBeVisible();
});

test("a suspended Google account cannot create a new application session", async ({ page, request }) => {
  const fakeIdentity = "fakeSubject=suspended-google-subject&fakeEmail=suspended-google%40example.test&fakeName=Suspended%20Painter";
  await page.goto(`/api/auth/google/start?${fakeIdentity}`);
  await expect(page).toHaveURL(/\/auth\/external\/complete-registration$/);
  await page.getByTestId("external-registration-username").fill("suspendedgoogle");
  await page.getByTestId("external-registration-submit").click();
  await expect(page.getByTestId("nav-account")).toBeVisible();

  const googleToken = await page.evaluate(() => localStorage.getItem("authToken"));
  const googleClaims = JSON.parse(Buffer.from(googleToken.split(".")[1], "base64url").toString("utf8"));
  const adminToken = await loginViaApi(request, "admin", ADMIN_PASSWORD);
  await sendAuthedRequest(
    request,
    adminToken,
    "POST",
    `/api/moderation/users/${encodeURIComponent(googleClaims.sub)}/suspend`,
    {
      suspendedUntilUtc: new Date(Date.now() + (60 * 60 * 1000)).toISOString(),
      reason: "Google authentication suspension smoke test",
    },
  );

  await page.getByTestId("nav-account").click();
  await page.getByTestId("nav-logout").click();
  await page.goto(`/api/auth/google/start?${fakeIdentity}`);
  await expect(page.getByTestId("external-auth-result-title")).toContainText("can't sign in right now");
  await expect(page.getByTestId("nav-login")).toBeVisible();
});

test("invalid login shows user-facing error", async ({ page }) => {
  await page.goto("/login");
  await page.getByTestId("login-username").fill("user");
  await page.getByTestId("login-password").fill("wrong-password");
  await page.getByTestId("login-submit").click();

  await expect(page.getByTestId("login-error")).toContainText("That username and password don't match");
  await expect(page.locator("#toast-container .toast")).toHaveCount(0);
  await expect(page.getByTestId("login-error")).toBeFocused();
});

test("empty login is validated locally with one announcement", async ({ page }) => {
  await page.goto("/login");
  let loginRequests = 0;
  page.on("request", (request) => {
    if (request.method() === "POST" && request.url().endsWith("/api/auth/login")) {
      loginRequests += 1;
    }
  });

  await page.getByTestId("login-submit").click();

  await expect(page.getByTestId("login-error")).toContainText("Enter your username and password.");
  await expect(page.locator("#toast-container .toast")).toHaveCount(0);
  expect(loginRequests).toBe(0);
});

test("login reports rate limiting and service outages inline", async ({ page }) => {
  for (const scenario of [
    { status: 429, message: "Too many tries" },
    { status: 503, message: "That didn't work" },
  ]) {
    await page.route("**/api/auth/login", async (route) => {
      await route.fulfill({
        status: scenario.status,
        contentType: "application/problem+json",
        body: JSON.stringify({ title: "Sign-in failed", status: scenario.status }),
      });
    });

    await page.goto("/login");
    await page.getByTestId("login-username").fill("user");
    await page.getByTestId("login-password").fill(USER_PASSWORD);
    await page.getByTestId("login-submit").click();
    await expect(page.getByTestId("login-error")).toContainText(scenario.message);
    await expect(page.locator("#toast-container .toast")).toHaveCount(0);
    await page.unroute("**/api/auth/login");
  }
});

test("visitor welcome and feed stay centered across phone and desktop breakpoints", async ({ page }) => {
  await page.goto("/");
  const welcome = page.locator(".visitor-welcome");
  const feed = page.locator(".feed-surface");
  await expect(welcome).toBeVisible();
  await expect(feed).toBeVisible();
  await page.evaluate(() => document.fonts.ready);
  for (const width of [320, 390, 695, 696, 991, 992, 1440, 1920]) {
    await page.setViewportSize({ width, height: 844 });
    const viewport = await page.evaluate(() => document.documentElement.clientWidth);
    const intro = await welcome.boundingBox();
    const posts = await feed.boundingBox();
    expect(Math.abs(posts.x * 2 + posts.width - viewport)).toBeLessThanOrEqual(1);
    expect(Math.abs(intro.x - posts.x)).toBeLessThanOrEqual(1);
    expect(intro.y + intro.height).toBeLessThanOrEqual(posts.y);
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(viewport);
  }
});

test("phone tabs lead to Explore, reading, personal tools and the post form", async ({ page }) => {
  await loginAsSeedUser(page);
  await page.setViewportSize({ width: 390, height: 844 });
  const tabs = page.getByRole("navigation", { name: "Main tabs" });
  await expect(tabs.locator("a")).toHaveCount(5);
  await tabs.getByText("Explore").click();
  await expect(page).toHaveURL(/\/search$/);
  await expect(page.locator("main a[href='/guides']")).toBeVisible();
  await expect(page.locator("main a[href='/news']")).toBeVisible();
  await tabs.locator("a[href='/me']").click();
  await expect(page.locator("main a[href='/messages']")).toBeVisible();
  await expect(page.locator("main a[href='/projects/mine']")).toBeVisible();
  await expect(page.getByTestId("site-footer").locator("a[href='/about']")).toBeVisible();
  await tabs.locator("a[href='/posts/new']").click();
  await expect(page.getByTestId("create-post-title")).toBeVisible();
  await expect(tabs).toHaveCount(0);
});

test("anonymous header stays collision-free at desktop widths", async ({ page }) => {
  for (const width of [1280, 1440]) {
    await page.setViewportSize({ width, height: 1000 });
    await page.goto("/");
    await expect(page.locator(".atelier-brand")).toBeVisible();
    const layout = await page.evaluate(() => {
      const rect = (selector) => document.querySelector(selector)?.getBoundingClientRect().toJSON();
      return {
        bodyScrollWidth: document.body.scrollWidth,
        viewportWidth: window.innerWidth,
        brand: rect(".atelier-brand"),
        search: rect(".header-search"),
        links: rect(".atelier-nav__links"),
        session: rect(".atelier-nav__session"),
      };
    });

    expect(layout.bodyScrollWidth).toBeLessThanOrEqual(layout.viewportWidth);
    expect(layout.brand).toBeTruthy();
    expect(layout.search).toBeTruthy();
    expect(layout.links).toBeTruthy();
    expect(layout.session).toBeTruthy();
    expect(layout.brand.right).toBeLessThanOrEqual(layout.links.left + 1);
    expect(layout.links.right).toBeLessThanOrEqual(layout.search.left + 1);
    expect(layout.search.right).toBeLessThanOrEqual(layout.session.left + 1);
  }
});

test("create post flow redirects to details and renders content", async ({ page }) => {
  await loginAsSeedUser(page);
  await createPost(page, "create");
});

test("seeded post with image and tags renders on feed and details", async ({ page }) => {
  await page.setViewportSize({ width: 1440, height: 1000 });
  await page.goto("/");

  const seededCard = page.locator(".post-card", { hasText: "Seeded: glazing check" }).first();
  const weatheringCard = page.locator(".post-card", { hasText: "Seeded: weathering notes" }).first();
  await expect(seededCard).toBeVisible();
  await expect(weatheringCard).toBeVisible();
  await expect(seededCard.getByTestId("post-card-image")).toBeVisible();
  await expect(seededCard.getByTestId("post-card-image")).toHaveAttribute("alt", /Seeded: glazing check by /);
  await expect(seededCard.getByTestId("post-card-tags")).toHaveCount(0);
  await expect(weatheringCard.getByTestId("post-card-image")).toBeVisible();
  await expect(weatheringCard.getByTestId("post-card-image")).toHaveAttribute("alt", /Seeded: weathering notes by /);
  const seededImageSource = await seededCard.getByTestId("post-card-image").getAttribute("src");
  const weatheringImageSource = await weatheringCard.getByTestId("post-card-image").getAttribute("src");
  expect(seededImageSource).not.toBe(weatheringImageSource);
  const firstCardBox = await page.locator(".post-card").first().boundingBox();
  expect(firstCardBox).toBeTruthy();
  expect(firstCardBox.y).toBeLessThanOrEqual(430);
  await expect(weatheringCard.getByTestId("post-card-tags")).toHaveCount(0);

  await seededCard.getByRole("link", { name: "Seeded: glazing check", exact: true }).click();

  await expect(page).toHaveURL(/\/posts\/\d+$/);
  await expect(page.getByTestId("post-title")).toHaveText("Seeded: glazing check");
  await expect(page.getByTestId("post-details-image")).toBeVisible();
  await expect(page.getByTestId("post-details-image")).toHaveAttribute("alt", "Seeded: glazing check");
  await expect(page.getByTestId("post-details-tags")).toContainText("#glazing");
  await expect(page.getByTestId("post-details-tags")).toContainText("#nmm");
  const galleryBox = await page.getByTestId("post-details-gallery").boundingBox();
  expect(galleryBox).toBeTruthy();
  expect(galleryBox.y).toBeLessThanOrEqual(650);

  await openViewerFromDetails(page);
  await expect(page.getByTestId("rich-image-viewer")).toHaveClass(/is-single-image/);
  await expect(page.getByTestId("viewer-thumbnail-rail")).toHaveCount(0);
  await expect(page.getByTestId("viewer-stage-prev")).toHaveCount(0);
  await expect(page.getByTestId("viewer-stage-next")).toHaveCount(0);
  await expect(page.getByTestId("viewer-stage-image")).toHaveAttribute("alt", "Seeded: glazing check");

  const [stageColumnBox, stageSurfaceBox] = await Promise.all([
    page.locator(".viewer-shell__stage-column").boundingBox(),
    page.locator(".viewer-shell__stage-surface").boundingBox(),
  ]);
  expect(stageColumnBox).toBeTruthy();
  expect(stageSurfaceBox).toBeTruthy();
  expectWithinTolerance(stageSurfaceBox.height, stageColumnBox.height, 4);

  const panelColors = await page.evaluate(() => {
    const panel = document.querySelector(".viewer-shell__side-panel");
    const title = document.querySelector(".viewer-panel__title");
    const body = document.querySelector(".viewer-panel__copy");
    const author = document.querySelector(".viewer-panel__author");
    const activeTab = document.querySelector(".viewer-panel__tab.is-active");
    const gradient = getComputedStyle(activeTab).backgroundImage;
    const gradientColors = [...gradient.matchAll(/rgba?\([^)]*\)/g)].map((match) => match[0]);
    return {
      background: getComputedStyle(panel).backgroundColor,
      title: getComputedStyle(title).color,
      body: getComputedStyle(body).color,
      author: getComputedStyle(author).color,
      activeText: getComputedStyle(activeTab).color,
      gradientColors,
    };
  });
  expect(contrastRatio(panelColors.title, panelColors.background)).toBeGreaterThanOrEqual(4.5);
  expect(contrastRatio(panelColors.body, panelColors.background)).toBeGreaterThanOrEqual(4.5);
  expect(contrastRatio(panelColors.author, panelColors.background)).toBeGreaterThanOrEqual(4.5);
  expect(panelColors.gradientColors).toHaveLength(2);
  for (const color of panelColors.gradientColors) {
    expect(contrastRatio(panelColors.activeText, color)).toBeGreaterThanOrEqual(4.5);
  }

  await page.setViewportSize({ width: 390, height: 844 });
  await page.waitForTimeout(250);
  const mobileStageBox = await page.getByTestId("viewer-stage").boundingBox();
  expect(mobileStageBox).toBeTruthy();
  expect(mobileStageBox.height).toBeGreaterThanOrEqual(384);
  expect(mobileStageBox.height).toBeLessThanOrEqual(496);
  await expect(page.getByTestId("viewer-side-panel")).toBeVisible();
});

test("composer drafts stay with their author across sign-out and tab switches", async ({ page, context, request }) => {
  test.setTimeout(120_000);
  await loginAsSeedUser(page);
  await page.evaluate(() => {
    localStorage.setItem("minipainterhub.createPostDraft.v1", JSON.stringify({ title: "Unknown post" }));
    localStorage.setItem("minipainterhub.hobbyProjectDraft.v1", JSON.stringify({ title: "Unknown project" }));
    localStorage.setItem("unrelated", "keep");
  });

  const post = page.getByTestId("create-post-title");
  const project = page.getByTestId("project-create-title");
  async function edit(path, field, previous, next) {
    await page.goto(path);
    await expect(field).toHaveValue(previous);
    await field.fill(next);
    await field.blur();
    await expect.poll(() => page.evaluate(value => Object.keys(localStorage)
      .some(key => key.includes("Draft.v2.") && JSON.parse(localStorage.getItem(key)).title === value), next)).toBe(true);
  }

  await edit("/posts/new", post, "", "First painter post");
  expect(await page.evaluate(() => [
    localStorage.getItem("minipainterhub.createPostDraft.v1"),
    localStorage.getItem("minipainterhub.hobbyProjectDraft.v1"),
    localStorage.getItem("unrelated"),
  ])).toEqual([null, null, "keep"]);
  await edit("/projects/new", project, "", "First painter project");
  await page.getByTestId("nav-account").click();
  await page.getByTestId("nav-logout").click();
  await expect(page).toHaveURL(/\/login$/);
  await loginAsAdmin(page);
  await edit("/posts/new", post, "", "Second painter post");
  await edit("/projects/new", project, "", "Second painter project");
  await page.reload();
  await expect(project).toHaveValue("Second painter project");
  await page.getByTestId("project-create-discard-draft").click();
  await expect(project).toHaveValue("");

  const secondTab = await context.newPage();
  await secondTab.goto("/posts/new");
  await expect(secondTab.getByTestId("create-post-title")).toHaveValue("Second painter post");
  const token = await loginViaApi(request, "user", USER_PASSWORD);
  await page.evaluate(value => localStorage.setItem("authToken", value), token);
  await expect(secondTab).toHaveURL(/\/$/);
  await expect(secondTab.getByTestId("create-post-form")).toHaveCount(0);
  await secondTab.close();

  await page.goto("/posts/new");
  await expect(post).toHaveValue("First painter post");
  await page.goto("/projects/new");
  await expect(project).toHaveValue("First painter project");

  // A token replacement in this document emits no storage event. The submit guard must still stop it.
  await page.goto("/posts/new");
  await expect(post).toHaveValue("First painter post");
  await page.getByTestId("create-post-content").fill("Private recipe details");
  await page.getByTestId("create-post-content").blur();
  const otherToken = await loginViaApi(request, "admin", ADMIN_PASSWORD);
  const submissions = [];
  await page.route("**/api/posts", route => {
    if (route.request().method() === "POST") submissions.push(route.request().method());
    return route.abort();
  });
  await page.evaluate(value => localStorage.setItem("authToken", value), otherToken);
  await page.getByTestId("create-post-submit").click();
  await expect(page).toHaveURL(/\/login$/);
  expect(submissions).toEqual([]);
  await page.goto("/posts/new");
  await expect(post).toHaveValue("Second painter post");
});

test("photo previews follow the cover, survive a failed upload and publish once", async ({ page }) => {
  await loginAsSeedUser(page);
  await page.goto("/posts/new");
  const title = "Preview retry " + Date.now();
  await page.getByTestId("create-post-title").fill(title);
  await page.getByTestId("create-post-content").fill("Glazing the cloak and highlighting the edges.");
  const input = page.getByTestId("create-post-images");
  const cards = page.getByTestId("create-post-image-card");
  const cover = page.getByTestId("create-post-photo-stage").locator("img");
  const loaded = async (locator) => {
    await expect(locator).toBeVisible();
    await expect.poll(() => locator.evaluate(img => img.complete && img.naturalWidth > 0)).toBe(true);
  };
  await input.setInputFiles([SAMPLE_IMAGE_PATH, path.join(path.dirname(SAMPLE_IMAGE_PATH), "1024_1_20250918_121619.jpg")]);
  await expect(cards).toHaveCount(2);
  const first = cards.nth(0).locator("img");
  const second = cards.nth(1).locator("img");
  await loaded(first);
  await loaded(second);
  const firstUrl = await first.getAttribute("src");
  const secondUrl = await second.getAttribute("src");
  expect(firstUrl).toMatch(/^blob:/);
  expect(secondUrl).not.toBe(firstUrl);
  await expect(cover).toHaveAttribute("src", firstUrl);
  await page.getByTestId("create-post-image-move-down").click();
  await expect(first).toHaveAttribute("src", secondUrl);
  await cards.first().click();
  await expect(cover).toHaveAttribute("src", secondUrl);
  await loaded(cover);
  for (const width of [1440, 390]) {
    await page.setViewportSize({ width, height: 900 });
    await loaded(cover);
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
    if (process.env.E2E_PHOTO_REVIEW) {
      await page.screenshot({ path: `../output/playwright/photo-${width}.png`, fullPage: true });
    }
  }
  await cards.last().click();
  await page.getByTestId("create-post-image-remove").click();
  await expect(cards).toHaveCount(1);
  await expect(first).toHaveAttribute("src", secondUrl);
  await page.route("**/api/posts/with-image", route => route.abort(), { times: 1 });
  await page.getByTestId("create-post-submit").click();
  await expect(page.getByTestId("create-post-error")).toContainText("Your words and photos are still here.");
  await loaded(first);
  await expect(cover).toHaveAttribute("src", secondUrl);
  await page.getByTestId("create-post-submit").click();
  await expect(page).toHaveURL(/\/posts\/\d+/);
  await loaded(page.getByTestId("post-details-image"));
  await page.goto("/");
  const published = page.locator(".post-card", { hasText: title });
  await expect(published).toHaveCount(1);
  await loaded(published.getByTestId("post-card-image"));
});

test("create post with image and tags renders on details and latest feed", async ({ page }) => {
  await loginAsSeedUser(page);
  const { title } = await createPost(page, "image-tags", {
    tags: "glazing, showcase",
    imagePath: SAMPLE_IMAGE_PATH,
  });

  await expect(page.getByTestId("post-details-image")).toBeVisible();
  await expect(page.getByTestId("post-details-tags")).toContainText("#glazing");
  await expect(page.getByTestId("post-details-tags")).toContainText("#showcase");

  await page.goto("/");

  const createdCard = page.locator(".post-card", { hasText: title }).first();
  await expect(createdCard).toBeVisible();
  await expect(createdCard.getByTestId("post-card-image")).toBeVisible();
  await expect(createdCard.getByTestId("post-card-tags")).toHaveCount(0);
});

test("comment and like flow works on post details", async ({ page }) => {
  await page.setViewportSize({ width: 1440, height: 1000 });
  await loginAsSeedUser(page);
  await createPost(page, "engagement", { imagePath: SAMPLE_IMAGE_PATH });

  await expectPageCommentComposerLayout(page);

  const commentText = "This is a smoke comment.";
  await page.getByTestId("comment-input").fill(commentText);
  await page.getByTestId("comment-submit").click();
  await expect(page.getByTestId("comment-item").first()).toContainText(commentText);

  const comment = page.getByTestId("comment-item").first();
  await expect(comment).toBeFocused();
  await comment.getByTestId("comment-menu").click();
  await comment.getByTestId("comment-edit").click();
  await comment.getByTestId("comment-edit-input").fill("Updated comment");
  await comment.getByTestId("comment-edit-save").click();
  await expect(comment).toContainText("Updated comment");
  await comment.getByTestId("comment-menu").click();
  await comment.getByTestId("comment-delete").click();
  const dialog = page.getByRole("alertdialog", { name: "Delete this comment?" });
  await expect(dialog).toBeVisible();
  await page.keyboard.press("Escape");
  await expect(dialog).toHaveCount(0);
  await expect(comment).toContainText("Updated comment");
  await comment.getByTestId("comment-menu").click();
  await comment.getByTestId("comment-delete").click();
  await comment.getByTestId("comment-delete-confirm").click();
  await expect(comment).toHaveCount(0);
  await expect(page.getByText("No comments yet. Yours would be the first.")).toBeVisible();

  const likeButton = page.getByTestId("post-like-toggle");
  const likeCount = page.getByTestId("post-like-toggle-count");

  const initial = Number.parseInt((await likeCount.innerText()).trim(), 10) || 0;

  await likeButton.click();
  await expect(likeCount).toHaveText(initial ? (initial + 1) + " likes" : "1 like");

  await likeButton.click();
  await expect(likeCount).toHaveText(initial ? initial + (initial === 1 ? " like" : " likes") : "Like");

  await page.setViewportSize({ width: 390, height: 844 });
  await page.waitForTimeout(180);
  await expectPageCommentComposerLayout(page);
});

test("rich viewer overlay keeps post details intact and supports refined layout modes", async ({ page, request }) => {
  await loginAsSeedUser(page);
  const viewerPost = await createRichViewerPost(page, request, "desktop-flow", { extraPlainCommentsCount: 16 });
  const primaryImagePath = getPathSegment(new URL(viewerPost.primaryImage.previewUrl, page.url()).toString(), "/uploads/images/");
  const squareImagePath = getPathSegment(new URL(viewerPost.squareImage.previewUrl, page.url()).toString(), "/uploads/images/");
  const secondaryImagePath = getPathSegment(new URL(viewerPost.secondaryImage.previewUrl, page.url()).toString(), "/uploads/images/");
  const panoramaImagePath = getPathSegment(new URL(viewerPost.panoramaImage.previewUrl, page.url()).toString(), "/uploads/images/");
  const primaryIndex = viewerPost.viewer.images.findIndex((image) => image.id === viewerPost.primaryImage.id);
  const secondaryIndex = viewerPost.viewer.images.findIndex((image) => image.id === viewerPost.secondaryImage.id);
  const panoramaIndex = viewerPost.viewer.images.findIndex((image) => image.id === viewerPost.panoramaImage.id);

  const commentMarkRequests = [];
  page.on("request", (requestInfo) => {
    if (requestInfo.method() === "GET" && /\/api\/comments\/\d+\/mark/.test(requestInfo.url())) {
      commentMarkRequests.push(requestInfo.url());
    }
  });

  await expect(page.getByTestId("post-title")).toHaveText(viewerPost.title);
  await expect(page.getByTestId("post-details-image")).toBeVisible();
  await expect(page.getByTestId("rich-image-viewer-modal")).toHaveCount(0);

  const detailThumbnails = page.getByTestId("post-details-thumbnail");
  await expect(detailThumbnails).toHaveCount(VIEWER_RATIO_EXPECTATIONS.length);
  await detailThumbnails.nth(secondaryIndex).click();
  await expect(page.getByTestId("rich-image-viewer-modal")).toHaveCount(0);
  await expect(page.getByTestId("post-details-image")).toHaveAttribute("src", new RegExp(secondaryImagePath));
  await expect(detailThumbnails.nth(secondaryIndex)).toHaveAttribute("aria-current", "true");

  await openViewerFromDetails(page);
  await expect(page.getByTestId("viewer-stage-image")).toHaveAttribute("src", new RegExp(secondaryImagePath));
  await expect(page.getByTestId("viewer-author-mark")).toHaveCount(0);
  await page.getByTestId("viewer-thumbnail").nth(primaryIndex).click({ force: true });
  await expect(page.getByTestId("viewer-stage-image")).toHaveAttribute("src", new RegExp(primaryImagePath));
  await expect(page.getByTestId("viewer-author-mark")).toHaveCount(1);
  await expect(page.getByTestId("viewer-comment-mark")).toHaveCount(0);
  await expect(page.getByTestId("viewer-side-tab-info")).toHaveClass(/is-active/);
  await expect(page.getByTestId("viewer-panel-info")).toContainText("About this piece");
  await expect(page.getByTestId("viewer-close")).toBeVisible();
  await expect(page.getByTestId("viewer-stage")).toBeVisible();
  await expect(page.getByTestId("viewer-thumbnail-rail")).toBeVisible();
  await expect(page.getByTestId("viewer-close")).toBeVisible();
  await expectViewerScrollLocked(page);

  const stage = page.getByTestId("viewer-stage");
  const stageImage = page.getByTestId("viewer-stage-image");
  const toolbarZoom = page.getByTestId("viewer-rail-zoom");
  const closeButton = page.getByTestId("viewer-close");
  const sidePanel = page.getByTestId("viewer-side-panel");
  const modal = page.getByTestId("rich-image-viewer");

  const [closeButtonBox, panelBox, modalBox] = await Promise.all([
    closeButton.boundingBox(),
    sidePanel.boundingBox(),
    modal.boundingBox(),
  ]);
  expect(closeButtonBox).toBeTruthy();
  expect(panelBox).toBeTruthy();
  expect(modalBox).toBeTruthy();
  expect(panelBox.x + panelBox.width).toBeLessThanOrEqual(modalBox.x + modalBox.width + 1);

  let { stageSurfaceBox, stageBox, fitBox, imageBox } = await getViewerBoxes(page);
  expect(stageBox.width).toBeGreaterThan(panelBox.width);
  expect(stageBox.x + stageBox.width).toBeLessThanOrEqual(panelBox.x + 1);
  expect(closeButtonBox.x + closeButtonBox.width).toBeLessThanOrEqual(stageSurfaceBox.x + stageSurfaceBox.width + 1);
  expect(closeButtonBox.y).toBeGreaterThanOrEqual(stageSurfaceBox.y - 1);
  await expectStageNavControlsFit(page, stageSurfaceBox);
  await expectStagePaginationPlaced(page, stageSurfaceBox);
  await expectRightStageControlRailAligned(page);
  expectWithinTolerance(fitBox.x - stageBox.x, (stageBox.width - fitBox.width) / 2, 4);
  expectWithinTolerance(fitBox.y - stageBox.y, (stageBox.height - fitBox.height) / 2, 4);
  expectWithinTolerance(imageBox.x - stageBox.x, (stageBox.width - imageBox.width) / 2, 4);
  expectWithinTolerance(imageBox.y - stageBox.y, (stageBox.height - imageBox.height) / 2, 4);
  expectWithinTolerance(fitBox.height, stageBox.height, 4);
  const fitArea = fitBox.width * fitBox.height;

  await expectViewerControlsHidden(page);

  await stage.hover();
  await page.getByTestId("viewer-view-fill").click();
  await expect(page.getByTestId("viewer-view-fill")).toHaveClass(/is-active/);
  await page.waitForTimeout(220);
  ({ stageSurfaceBox, stageBox, fitBox, imageBox } = await getViewerBoxes(page));
  expect(fitBox.width * fitBox.height).toBeGreaterThan(fitArea * 1.2);
  expect(fitBox.x).toBeLessThanOrEqual(stageBox.x + 4);
  expect(fitBox.y).toBeLessThanOrEqual(stageBox.y + 4);
  expect(fitBox.x + fitBox.width).toBeGreaterThanOrEqual(stageBox.x + stageBox.width - 4);
  expect(fitBox.y + fitBox.height).toBeGreaterThanOrEqual(stageBox.y + stageBox.height - 4);
  expect(imageBox.height).toBeGreaterThanOrEqual(stageBox.height - 4);

  await stage.hover();
  await page.getByTestId("viewer-view-actual").click();
  await expect(page.getByTestId("viewer-view-actual")).toHaveClass(/is-active/);
  await expect(toolbarZoom).toContainText("100%");
  await page.waitForTimeout(220);
  const transform = page.locator(".viewer-stage__transform");
  const transformBeforePan = await transform.getAttribute("style");
  ({ stageSurfaceBox, stageBox } = await getViewerBoxes(page));
  await page.mouse.move(stageBox.x + stageBox.width * 0.55, stageBox.y + stageBox.height * 0.45);
  await page.mouse.down();
  await page.mouse.move(stageBox.x + stageBox.width * 0.4, stageBox.y + stageBox.height * 0.3, { steps: 8 });
  await page.mouse.up();
  await expect.poll(() => transform.getAttribute("style")).not.toBe(transformBeforePan);

  await page.getByTestId("viewer-reset").click();
  await expect(page.getByTestId("viewer-reset")).toHaveClass(/is-active/);
  await page.waitForTimeout(220);
  ({ stageSurfaceBox, stageBox, fitBox, imageBox } = await getViewerBoxes(page));
  expectWithinTolerance(fitBox.x - stageBox.x, (stageBox.width - fitBox.width) / 2, 4);
  expectWithinTolerance(fitBox.y - stageBox.y, (stageBox.height - fitBox.height) / 2, 4);
  expectWithinTolerance(imageBox.x - stageBox.x, (stageBox.width - imageBox.width) / 2, 4);
  expectWithinTolerance(imageBox.y - stageBox.y, (stageBox.height - imageBox.height) / 2, 4);

  const expandedCloseButtonBox = await closeButton.boundingBox();
  const expandedStageBox = await stage.boundingBox();
  expect(expandedCloseButtonBox).toBeTruthy();
  expect(expandedCloseButtonBox.x + expandedCloseButtonBox.width).toBeLessThanOrEqual(stageSurfaceBox.x + stageSurfaceBox.width + 1);
  expect(expandedCloseButtonBox.y).toBeGreaterThanOrEqual(stageSurfaceBox.y - 1);
  expect(expandedStageBox.width).toBeGreaterThan(panelBox.width);

  await page.getByTestId("viewer-side-tab-comments").click();
  await expect(page.getByTestId("viewer-side-tab-comments")).toHaveClass(/is-active/);
  await expect(page.getByTestId("viewer-comments-scroll")).toBeVisible();
  await expect(page.locator("[data-testid='viewer-comments-thread'] [data-testid='comment-item']").first()).toBeVisible();
  await expectViewerComposerLayout(page);
  const commentsScroll = page.getByTestId("viewer-comments-scroll");
  const viewerCommentItems = page.locator("[data-testid='viewer-comments-thread'] [data-testid='comment-item']");
  const expectedViewerCommentCount = viewerPost.extraComments.length + 4;
  const composerSticky = page.getByTestId("viewer-composer-sticky");
  const composerBoxBeforeScroll = await composerSticky.boundingBox();
  await expect(viewerCommentItems).toHaveCount(10);
  await expect(page.locator("[data-testid='viewer-comments-thread'] nav[aria-label='Comment pagination']")).toHaveCount(0);
  await expect(page.getByTestId("viewer-comments-load-sentinel")).toHaveCount(1);
  const scrollMetrics = await commentsScroll.evaluate((element) => {
    const styles = window.getComputedStyle(element);
    return {
      clientHeight: element.clientHeight,
      scrollHeight: element.scrollHeight,
      clientWidth: element.clientWidth,
      offsetWidth: element.offsetWidth,
      overflowY: styles.overflowY,
      scrollbarGutter: styles.scrollbarGutter,
      scrollbarWidth: styles.scrollbarWidth,
    };
  });
  expect(scrollMetrics.overflowY).toBe("auto");
  expect(scrollMetrics.scrollbarGutter).toBe("auto");
  expect(scrollMetrics.scrollbarWidth).toBe("none");
  expect(scrollMetrics.scrollHeight).toBeGreaterThan(scrollMetrics.clientHeight);
  await commentsScroll.evaluate((element) => {
    element.scrollTop = element.scrollHeight;
  });
  await expect(viewerCommentItems).toHaveCount(expectedViewerCommentCount);
  await expect(page.getByTestId("viewer-comments-load-sentinel")).toHaveCount(0);
  const scrollMetricsAfterScroll = await commentsScroll.evaluate((element) => ({
    scrollTop: element.scrollTop,
    clientWidth: element.clientWidth,
    offsetWidth: element.offsetWidth,
  }));
  const composerBoxAfterScroll = await composerSticky.boundingBox();
  expect(scrollMetricsAfterScroll.scrollTop).toBeGreaterThan(0);
  expect(scrollMetricsAfterScroll.clientWidth).toBe(scrollMetrics.clientWidth);
  expect(scrollMetricsAfterScroll.offsetWidth).toBe(scrollMetrics.offsetWidth);
  expect(composerBoxBeforeScroll).toBeTruthy();
  expect(composerBoxAfterScroll).toBeTruthy();
  expectWithinTolerance(composerBoxAfterScroll.y, composerBoxBeforeScroll.y, 2);
  await page.getByTestId("viewer-side-tab-info").click();
  await expect(page.getByTestId("viewer-side-tab-info")).toHaveClass(/is-active/);
  await expect(page.getByTestId("viewer-panel-info")).toBeVisible();

  await stage.hover();
  await page.getByTestId("viewer-close").click();
  await expect(page.getByTestId("rich-image-viewer-modal")).toHaveCount(0);
  await expectViewerScrollReleased(page);

  const pageComment = page
    .locator("[data-testid='comment-list-container']")
    .first()
    .getByTestId("comment-item")
    .filter({ hasText: "Portrait follow-up anchor sits on the second portrait image and should switch the viewer there cleanly." })
    .first();
  const pageCommentMarkActions = pageComment.getByTestId("comment-mark-actions");
  const pageCommentMarkBadge = pageComment.getByTestId("comment-mark-badge");
  const pageCommentShowMark = pageComment.getByTestId("comment-show-mark");
  await expect(pageCommentMarkActions).toBeVisible();
  await expect(pageCommentMarkBadge).toBeVisible();
  await expect(pageCommentShowMark).toBeVisible();
  const [markActionsBox, markBadgeBox, showMarkBox] = await Promise.all([
    pageCommentMarkActions.boundingBox(),
    pageCommentMarkBadge.boundingBox(),
    pageCommentShowMark.boundingBox(),
  ]);
  expect(markActionsBox).toBeTruthy();
  expect(markBadgeBox).toBeTruthy();
  expect(showMarkBox).toBeTruthy();
  expect(markBadgeBox.y).toBeGreaterThanOrEqual(markActionsBox.y - 1);
  expect(showMarkBox.y).toBeGreaterThanOrEqual(markActionsBox.y - 1);
  expect(markBadgeBox.y + markBadgeBox.height).toBeLessThanOrEqual(markActionsBox.y + markActionsBox.height + 1);
  expect(showMarkBox.y + showMarkBox.height).toBeLessThanOrEqual(markActionsBox.y + markActionsBox.height + 1);
  await pageComment.getByTestId("comment-show-mark").click();
  await expect(page.getByTestId("viewer-side-tab-comments")).toHaveClass(/is-active/);
  await expect.poll(() => commentMarkRequests.length).toBe(1);
  await expect.poll(() => stageImage.getAttribute("src")).toContain(secondaryImagePath);
  await expect(page.getByTestId("viewer-comment-mark")).toBeVisible();
  await expect(page.getByTestId("viewer-comment-state")).toContainText(`#${viewerPost.markedCommentOne.id}`);

  const squareComment = page
    .getByTestId("viewer-side-panel")
    .getByTestId("comment-item")
    .filter({ hasText: "Square image anchor should stay centered while the comment panel highlights this thread." })
    .first();
  await squareComment.click();
  await expect.poll(() => commentMarkRequests.length).toBe(2);
  await expect.poll(() => stageImage.getAttribute("src")).toContain(squareImagePath);
  await expect(page.getByTestId("viewer-comment-state")).toContainText(`#${viewerPost.markedCommentTwo.id}`);

  await page.getByTestId("viewer-thumbnail").nth(panoramaIndex).click({ force: true });
  await expect.poll(() => stageImage.getAttribute("src")).toContain(panoramaImagePath);
  await expect(page.getByTestId("viewer-comment-mark")).toHaveCount(0);
  await expect(page.getByTestId("viewer-comment-state")).toHaveCount(0);

  await page.getByTestId("viewer-stage").hover();
  await stage.hover();
  await page.getByTestId("viewer-reset").click();
  await page.setViewportSize({ width: 1320, height: 760 });
  await page.waitForTimeout(260);
  ({ stageSurfaceBox, stageBox, fitBox, imageBox } = await getViewerBoxes(page));
  expectWithinTolerance(fitBox.x - stageBox.x, (stageBox.width - fitBox.width) / 2, 4);
  expectWithinTolerance(fitBox.y - stageBox.y, (stageBox.height - fitBox.height) / 2, 4);
  expectWithinTolerance(imageBox.x - stageBox.x, (stageBox.width - imageBox.width) / 2, 4);
  expectWithinTolerance(imageBox.y - stageBox.y, (stageBox.height - imageBox.height) / 2, 4);

  const fullscreenButton = page.getByTestId("viewer-fullscreen");
  if (await fullscreenButton.isVisible()) {
    await fullscreenButton.click();
    await expect.poll(() => page.evaluate(() => Boolean(document.fullscreenElement))).toBeTruthy();
    const fullscreenShellBox = await modal.boundingBox();
    const windowSize = await page.evaluate(() => ({ width: window.innerWidth, height: window.innerHeight }));
    expect(fullscreenShellBox).toBeTruthy();
    expectWithinTolerance(fullscreenShellBox.width, windowSize.width, 3);
    expectWithinTolerance(fullscreenShellBox.height, windowSize.height, 3);
    await expectViewerControlsHidden(page);
    await stage.hover();
    await expect(page.locator(".viewer-shell__stage-surface")).toHaveClass(/is-controls-visible/);
    await page.getByTestId("viewer-close").click();
    await expect(page.getByTestId("rich-image-viewer-modal")).toHaveCount(0);
    await expect.poll(() => page.evaluate(() => Boolean(document.fullscreenElement))).toBeFalsy();
    await expectViewerScrollReleased(page);
    await expect(page.getByTestId("post-details-image")).toBeVisible();
    return;
  }

  await page.getByTestId("viewer-close").click();
  await expect(page.getByTestId("rich-image-viewer-modal")).toHaveCount(0);
  await expectViewerScrollReleased(page);
  await expect(page.getByTestId("post-details-image")).toBeVisible();
});

test("admin viewer comment controls stay contained across compact layouts", async ({ page, request }) => {
  await page.setViewportSize({ width: 1440, height: 1000 });
  await loginAsAdmin(page);
  await createRichViewerPost(page, request, "admin-comment-layout", { extraPlainCommentsCount: 6 });

  await openViewerFromDetails(page);
  await page.getByTestId("viewer-side-tab-comments").click();
  await expect(page.getByTestId("viewer-side-tab-comments")).toHaveClass(/is-active/);
  await expect(page.getByTestId("viewer-side-panel").getByTestId("comment-item").first()).toBeVisible();
  await expectViewerComposerLayout(page);
  await expectAdminViewerFilterLayout(page);

  const visibilitySelect = page
    .getByTestId("viewer-side-panel")
    .getByTestId("comment-visibility-filter")
    .getByTestId("comment-visibility-select");
  await visibilitySelect.selectOption("all");
  await expect(visibilitySelect).toHaveValue("all");
  await expect(page.getByTestId("viewer-side-panel").getByTestId("comment-item").first()).toBeVisible();
  await visibilitySelect.selectOption("active");
  await expect(visibilitySelect).toHaveValue("active");

  await page.setViewportSize({ width: 390, height: 844 });
  await page.waitForTimeout(250);
  await expectViewerComposerLayout(page);
  await expectAdminViewerFilterLayout(page);
});

test("rich viewer preserves image fit across the aspect-ratio matrix", async ({ page, request }) => {
  await loginAsSeedUser(page);
  const viewerPost = await createRichViewerPost(page, request, "ratio-matrix");

  await openViewerFromDetails(page);
  const expectedRatios = VIEWER_RATIO_EXPECTATIONS
    .map((expectation) => Number(expectation.ratio.toFixed(3)))
    .sort((left, right) => left - right);
  const observedRatios = [];
  const observedSources = new Set();

  for (let index = 0; index < viewerPost.viewer.images.length; index += 1) {
    if (index > 0) {
      const previousSrc = await page.getByTestId("viewer-stage-image").getAttribute("src");
      await page.getByTestId("viewer-stage-next").click();
      await expect.poll(() => page.getByTestId("viewer-stage-image").getAttribute("src")).not.toBe(previousSrc);
    }

    await expect(page.getByTestId("viewer-comment-mark")).toHaveCount(0);

    const currentSrc = await page.getByTestId("viewer-stage-image").getAttribute("src");
    observedSources.add(currentSrc);

    const [stageSurfaceBox, stageBox, fitBox, imageBox] = await Promise.all([
      page.locator(".viewer-shell__stage-surface").boundingBox(),
      page.getByTestId("viewer-stage").boundingBox(),
      page.getByTestId("viewer-stage-fitbox").boundingBox(),
      page.getByTestId("viewer-stage-image").boundingBox(),
    ]);
    expect(stageSurfaceBox).toBeTruthy();
    expect(stageBox).toBeTruthy();
    expect(fitBox).toBeTruthy();
    expect(imageBox).toBeTruthy();
    await expectStageNavControlsFit(page, stageSurfaceBox);
    await expectStagePaginationPlaced(page, stageSurfaceBox);
    expect(fitBox.x).toBeGreaterThanOrEqual(stageBox.x - 1);
    expect(fitBox.y).toBeGreaterThanOrEqual(stageBox.y - 1);
    expect(fitBox.x + fitBox.width).toBeLessThanOrEqual(stageBox.x + stageBox.width + 1);
    expect(fitBox.y + fitBox.height).toBeLessThanOrEqual(stageBox.y + stageBox.height + 1);
    expectWithinTolerance(imageBox.width, fitBox.width, 2);
    expectWithinTolerance(imageBox.height, fitBox.height, 2);
    expectWithinTolerance(
      fitBox.x - stageBox.x,
      (stageBox.width - fitBox.width) / 2,
      4,
    );
    expectWithinTolerance(
      fitBox.y - stageBox.y,
      (stageBox.height - fitBox.height) / 2,
      4,
    );
    expect(fitBox.width).toBeGreaterThan(0);
    expect(fitBox.height).toBeGreaterThan(0);
    observedRatios.push(Number((fitBox.width / fitBox.height).toFixed(3)));
  }

  expect(observedSources.size).toBe(VIEWER_RATIO_EXPECTATIONS.length);
  expect(observedRatios.sort((left, right) => left - right)).toEqual(expectedRatios);
});

test("author note controls are author-only and author marks can be created then deleted", async ({ page, request }) => {
  await loginAsSeedUser(page);
  const viewerPost = await createRichViewerPost(page, request, "author-controls");

  await openViewerFromDetails(page);
  await expect(page.getByTestId("viewer-add-note")).toBeVisible();

  await page.getByTestId("viewer-add-note").click();
  const [stageBox, fitBox] = await Promise.all([
    page.getByTestId("viewer-stage").boundingBox(),
    page.getByTestId("viewer-stage-fitbox").boundingBox(),
  ]);
  expect(stageBox).toBeTruthy();
  expect(fitBox).toBeTruthy();
  await page.getByTestId("viewer-stage").click({
    position: {
      x: Math.round((fitBox.x - stageBox.x) + (fitBox.width * 0.52)),
      y: Math.round((fitBox.y - stageBox.y) + (fitBox.height * 0.42)),
    },
  });

  await expect(page.getByTestId("viewer-mark-composer")).toBeVisible();
  await page.getByTestId("viewer-mark-tag").fill("edge glow");
  await page.getByTestId("viewer-mark-message").fill("Secondary edge light is here to verify author-only note mutation from the overlay.");
  await page.getByTestId("viewer-mark-composer").locator("form").evaluate((form) => form.requestSubmit());
  await expect(page.getByTestId("viewer-author-mark")).toHaveCount(2);
  await expect(page.getByTestId("viewer-mark-delete")).toBeVisible();
  await page.getByTestId("viewer-mark-delete").evaluate((button) => button.click());
  await expect(page.getByTestId("viewer-author-mark")).toHaveCount(1);

  await clearAuth(page);
  await loginAsAdmin(page);
  await page.goto(`/posts/${viewerPost.postId}`);
  await openViewerFromDetails(page);
  await expect(page.getByTestId("viewer-add-note")).toHaveCount(0);
  await expect(page.getByTestId("viewer-author-mark")).toHaveCount(1);
});

test("rich viewer mobile layout plus loading and error states work", async ({ page, request }) => {
  await loginAsSeedUser(page);
  const viewerPost = await createRichViewerPost(page, request, "mobile-flow");

  const delayedImagePattern = new RegExp(viewerPost.primaryImage.previewUrl.replace(/[.*+?^${}()|[\]\\]/g, "\\$&"));
  let releaseDelayedImage;
  const delayedImageRelease = new Promise((resolve) => {
    releaseDelayedImage = resolve;
  });
  let markDelayedImageRequested;
  const delayedImageRequested = new Promise((resolve) => {
    markDelayedImageRequested = resolve;
  });

  await page.route(delayedImagePattern, async (route) => {
    markDelayedImageRequested();
    await delayedImageRelease;
    await route.continue();
  });

  await openViewerFromDetails(page, { waitForImage: false });
  await delayedImageRequested;
  await expect(page.getByTestId("viewer-skeleton")).toHaveCount(1);
  releaseDelayedImage();
  await expect(page.getByTestId("viewer-skeleton")).toHaveCount(0);
  await page.unroute(delayedImagePattern);

  const failingImagePattern = /\/uploads\/images\/.*_preview\.(webp|jpg|png)$/;
  await page.route(failingImagePattern, async (route) => {
    if (route.request().url().includes(viewerPost.primaryImage.previewUrl)) {
      await route.continue();
      return;
    }

    await route.abort("failed");
  });

  await page.getByTestId("viewer-thumbnail").nth(1).click({ force: true });
  await expect(page.getByTestId("viewer-image-error")).toBeVisible();

  await page.unroute(failingImagePattern);
  await page.getByTestId("viewer-thumbnail").nth(0).click({ force: true });

  await page.setViewportSize({ width: 390, height: 844 });
  await page.waitForTimeout(250);
  await expect(page.getByTestId("viewer-side-panel")).toBeVisible();
  await expect(page.getByTestId("viewer-close")).toBeVisible();
  const [closeButtonBox, stageBox, panelBox] = await Promise.all([
    page.getByTestId("viewer-close").boundingBox(),
    page.getByTestId("viewer-stage").boundingBox(),
    page.getByTestId("viewer-side-panel").boundingBox(),
  ]);
  expect(closeButtonBox).toBeTruthy();
  expect(stageBox).toBeTruthy();
  expect(panelBox).toBeTruthy();
  expect(closeButtonBox.x + closeButtonBox.width).toBeLessThanOrEqual(stageBox.x + stageBox.width + 1);
  expect(closeButtonBox.y).toBeGreaterThanOrEqual(stageBox.y - 1);
  expect(stageBox.height).toBeGreaterThan(panelBox.height * 0.8);
  expectWithinTolerance(stageBox.x, panelBox.x, 6);
  expectWithinTolerance(stageBox.width, panelBox.width, 6);
});

test("search by title and tag works, and public profiles open from search", async ({ page, request }) => {
  await loginAsSeedUser(page);
  const token = await page.evaluate(() => localStorage.getItem("authToken"));
  const profile = await ensureProfileForToken(request, token, {
    displayName: "User Painter",
    bio: "Paints with glazes.",
  });
  const { title } = await createPost(page, "search", { tags: "glazing" });

  await page.getByTestId("nav-search-link").click();
  await expect(page).toHaveURL(/\/search$/);
  await page.getByTestId("search-query-input").fill(title);
  await page.getByTestId("search-query-submit").click();

  await expect(page).toHaveURL(/\/search\?q=/);
  await expect(page.getByTestId("search-post-result").first()).toContainText(title);

  await page.getByTestId("tag-link").first().click();
  await expect(page).toHaveURL(/tab=posts/);
  await expect(page).toHaveURL(/tag=glazing/);
  await expect(
    page
      .getByTestId("search-post-result")
      .filter({ hasText: title })
      .first(),
  ).toBeVisible();

  await page.goto("/search?q=weathering&tab=posts");
  const weatheringResult = page
    .getByTestId("search-post-result")
    .filter({ hasText: "Seeded: weathering notes" })
    .first();
  const weatheringImage = weatheringResult.getByTestId("post-card-image");
  await expect(weatheringResult).toBeVisible();
  await expect(weatheringImage).toHaveAttribute("alt", /Seeded: weathering notes by /);
  const weatheringSource = await weatheringImage.getAttribute("src");

  await page.goto("/search?q=Seeded%3A%20glazing%20check&tab=posts");
  const glazingImage = page
    .getByTestId("search-post-result")
    .filter({ hasText: "Seeded: glazing check" })
    .first()
    .getByTestId("post-card-image");
  await expect(glazingImage).toHaveAttribute("alt", /Seeded: glazing check by /);
  expect(await glazingImage.getAttribute("src")).not.toBe(weatheringSource);

  await page.getByTestId("search-query-input").fill("user");
  await page.getByTestId("search-query-submit").click();
  await page.getByTestId("search-tab-users").click();
  await expect(page.getByTestId("search-user-result").first()).toBeVisible();
  await page.getByTestId("search-user-result").first().click();
  await expect(page).toHaveURL(new RegExp("/users/" + profile.userId + "$"));
  await expect(page.getByTestId("profile-edit")).toBeVisible();
});

test("profile create and update flow persists values", async ({ page }) => {
  await loginAsSeedUser(page);
  await page.goto("/profile");

  await expect
    .poll(async () => {
      if (await page.getByTestId("profile-save").isVisible()) {
        return "edit";
      }

      if (await page.getByTestId("profile-create-submit").isVisible()) {
        return "create";
      }

      return "pending";
    })
    .not.toBe("pending");

  const createButton = page.getByTestId("profile-create-submit");
  if (await createButton.isVisible()) {
    await page.getByTestId("profile-create-display-name").fill("Smoke User");
    await page.getByTestId("profile-create-bio").fill("Created by smoke suite.");
    await createButton.click();
    await page.getByTestId("profile-edit").click();
  }

  const updatedName = "Smoke Updated";
  const updatedBio = "Updated profile by Playwright smoke.";

  await page.getByTestId("profile-display-name").fill(updatedName);
  await page.getByTestId("profile-bio").fill(updatedBio);
  await page.getByTestId("profile-save").click();

  await expect(page.getByRole("heading", { name: updatedName })).toBeVisible();
  await page.reload();
  await page.getByTestId("profile-edit").click();
  await expect(page.getByTestId("profile-display-name")).toHaveValue(updatedName);
  await expect(page.getByTestId("profile-bio")).toHaveValue(updatedBio);
});

test("unauthenticated user cannot access create-post form", async ({ page }) => {
  await clearAuth(page);
  await page.goto("/posts/new");

  await expect(page.getByTestId("nav-login")).toBeVisible();
  await expect(page.getByTestId("create-post-form")).toHaveCount(0);
});

for (const withPhoto of [false, true]) {
  test("feedback and credit survive drafts, publishing and edits " + (withPhoto ? "with a photo" : "as a note"), async ({ page }) => {
    await loginAsSeedUser(page);
    await page.goto("/posts/new");
    await page.locator("#post-title").fill("Lighting study");
    await page.locator("#post-content").fill("Finishing touches");
    await page.locator("#post-question").fill("Does the light read?");
    await page.locator("#post-inspiration").fill("Evening skies");
    await page.locator("#post-inspiration").blur();
    await expect(page.getByTestId("create-post-draft-saved")).toBeVisible();
    await page.reload();
    await expect(page.locator("#post-question")).toHaveValue("Does the light read?");
    await expect(page.locator("#post-inspiration")).toHaveValue("Evening skies");
    if (withPhoto) await page.getByTestId("create-post-images").setInputFiles(SAMPLE_IMAGE_PATH);
    await page.getByTestId("create-post-submit").click();
    await expect(page.getByTestId("post-feedback-question")).toContainText("Does the light read?");
    await expect(page.getByTestId("post-inspiration")).toContainText("Evening skies");
    await page.getByTestId("post-details-edit").click();
    await expect(page.locator("#post-question")).toHaveValue("Does the light read?");
    await page.locator("#post-question").fill("How about the base?");
    await page.getByTestId("create-post-submit").click();
    await expect(page.getByTestId("post-feedback-question")).toContainText("How about the base?");
    await expect(page.getByTestId("post-inspiration")).toContainText("Evening skies");
  });
}

test("owner can add a recipe without replacing photos", async ({ page }) => {
  await loginAsSeedUser(page);
  await createPost(page, "recipe", { imagePath: SAMPLE_IMAGE_PATH });
  const photo = page.getByTestId("post-details-image");
  const original = await photo.getAttribute("src");
  await page.getByTestId("post-details-add-recipe").click();
  await expect(page.getByTestId("create-post-paints-used")).toBeFocused();
  await page.getByTestId("create-post-paints-used").fill("Burnt umber");
  await page.getByTestId("create-post-submit").click();
  await expect(page.getByTestId("post-details-recipe")).toContainText("Burnt umber");
  await expect(photo).toHaveAttribute("src", original);
});

test("create post form shows validation messages when required fields are empty", async ({ page }) => {
  await loginAsSeedUser(page);
  await page.goto("/posts/new");
  await page.getByTestId("create-post-submit").click();

  await expect(page.getByText(/Give the post a title/i)).toBeVisible();
  await expect(page.getByText(/Add a sentence about what you did/i)).toBeVisible();
});

test("post details prompt sign-in for comments when session is cleared", async ({ page }) => {
  await loginAsSeedUser(page);
  await createPost(page, "comment-auth");
  const detailsUrl = page.url();

  await clearAuth(page);
  await page.goto(detailsUrl);

  await expect(page.getByText("Sign in to answer, or join if you're new here.")).toBeVisible();
});

test("messages thread loads and sending works", async ({ page, request }) => {
  await page.setViewportSize({ width: 1144, height: 832 });
  const adminToken = await loginViaApi(request, "admin", ADMIN_PASSWORD);
  const adminProfile = await ensureProfileForToken(request, adminToken, {
    displayName: "Admin Painter",
    bio: "Seeded for smoke coverage.",
  });

  await loginAsSeedUser(page);
  const userToken = await page.evaluate(() => localStorage.getItem("authToken"));
  expect(userToken, "Expected the page login flow to store an auth token.").toBeTruthy();

  const conversationResponse = await sendAuthedRequest(
    request,
    userToken,
    "POST",
    `/api/conversations/direct/${encodeURIComponent(adminProfile.userId)}`,
  );

  const conversation = await conversationResponse.json();
  expect(conversation?.id, "Expected the conversation API to return an id.").toBeTruthy();

  await page.goto(`/messages/${conversation.id}`);
  await expect(page.getByRole("heading", { name: "Admin Painter" })).toBeVisible();

  const messageBody = `Smoke DM from Playwright ${"unbroken-message-content-".repeat(18)}`;
  await page.getByLabel("Write to Admin Painter").fill(messageBody);
  await page.getByRole("button", { name: "Send" }).click();
  await expect(page.locator(".message-thread .message-bubble").filter({ hasText: messageBody }).last()).toBeVisible();

  const desktopContainment = await page.evaluate(() => {
    const inbox = document.querySelector(".message-inbox-panel");
    const item = document.querySelector(".message-conversation-list .list-group-item.active");
    const thread = document.querySelector(".message-thread-panel");
    const bubbles = [...document.querySelectorAll(".message-bubble")];
    if (!inbox || !item || !thread || bubbles.length === 0) return false;
    const inboxBounds = inbox.getBoundingClientRect();
    const itemBounds = item.getBoundingClientRect();
    const threadBounds = thread.getBoundingClientRect();
    return document.documentElement.scrollWidth <= document.documentElement.clientWidth + 1
      && itemBounds.right <= inboxBounds.right + 1
      && bubbles.every((bubble) => bubble.getBoundingClientRect().right <= threadBounds.right + 1);
  });
  expect(desktopContainment, "Expected long previews and messages to remain inside desktop panels.").toBeTruthy();

  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto("/messages");
  await expect(page.locator(".message-conversation-list .list-group-item").first()).toBeVisible();
  const mobileContainment = await page.evaluate(() => {
    const panel = document.querySelector(".message-inbox-panel");
    const item = document.querySelector(".message-conversation-list .list-group-item");
    if (!panel || !item) return false;
    return document.documentElement.scrollWidth <= document.documentElement.clientWidth + 1
      && item.getBoundingClientRect().right <= panel.getBoundingClientRect().right + 1;
  });
  expect(mobileContainment, "Expected long previews to remain inside the mobile inbox.").toBeTruthy();
  await page.locator(".message-conversation-list a").first().click();
  await expect(page.locator(".phone-tabs")).toBeHidden();
  await expect(page.locator(".message-inbox-panel")).toBeHidden();
  await expect(page.getByLabel("Write to Admin Painter")).toBeInViewport();
  await page.getByLabel("Write to Admin Painter").fill("Phone response");
  await page.getByRole("button", { name: "Send" }).click();
  await expect(page.locator(".message-bubble").filter({ hasText: "Phone response" })).toBeInViewport();
  await page.getByLabel("Back to messages").click();
  await expect(page.locator(".phone-tabs")).toBeVisible();
});

test("support request flows from user to admin and can be reopened", async ({ page }) => {
  const subject = `Smoke support ${Date.now()}`;
  const initialMessage = "The image upload stops before the preview appears.";
  const adminReply = "Please retry with an image smaller than the upload limit.";
  const reopenReply = "I retried with a smaller image and still need help.";

  await loginAsSeedUser(page);
  await page.goto("/support/new");
  await page.getByTestId("support-category").selectOption("Bug");
  await page.getByTestId("support-subject").fill(subject);
  await page.getByTestId("support-message-input").fill(initialMessage);
  await page.getByTestId("support-create-submit").click();
  await expect(page).toHaveURL(/\/support\/\d+$/);
  await expect(page.getByTestId("support-ticket-detail")).toContainText(subject);

  await clearAuth(page);
  await loginAsAdmin(page);
  await page.goto("/admin/support");
  await page.getByTestId("admin-support-search").fill(subject);
  await page.getByTestId("admin-support-apply").click();
  await expect(page.getByTestId("admin-support-row").first()).toContainText(subject);
  await page.getByTestId("admin-support-select").first().click();
  await expect(page.getByTestId("admin-support-inspector")).toContainText(initialMessage);
  await page.getByTestId("admin-support-reply-input").fill(adminReply);
  await page.getByTestId("admin-support-reply-submit").click();
  await expect(page.getByTestId("admin-support-inspector")).toContainText(adminReply);
  await page.getByTestId("admin-support-resolve").click();
  await expect(page.getByTestId("admin-support-inspector")).toContainText("Resolved");

  await clearAuth(page);
  await loginAsSeedUser(page);
  await page.goto("/support");
  const ticketCard = page.getByTestId("support-ticket-card").filter({ hasText: subject }).first();
  await expect(ticketCard).toContainText("New reply");
  await ticketCard.click();
  await expect(page.getByTestId("support-resolved-state")).toBeVisible();
  await expect(page.getByTestId("support-thread")).toContainText(adminReply);
  await page.getByTestId("support-reply-input").fill(reopenReply);
  await page.getByTestId("support-reply-submit").click();
  await expect(page.getByTestId("support-ticket-detail")).toContainText("Waiting for us");
  await expect(page.getByTestId("support-resolved-state")).toHaveCount(0);
});

test("admin can hide and restore post from the admin inbox", async ({ page }) => {
  await loginAsAdmin(page);
  const { title } = await createPost(page, "admin-post-moderation");

  await page.goto("/admin");
  await page.getByTestId("admin-inbox-search").fill(title);
  await page.getByTestId("admin-inbox-apply").click();

  await expect(page.getByTestId("admin-inbox-row").first()).toContainText(title);
  await page.getByTestId("admin-inbox-hide").first().click();
  await expect(page.getByTestId("admin-inbox-inspector")).toContainText("Hidden");

  await page.getByTestId("admin-inbox-detail-restore").click();
  await expect(page.getByTestId("admin-inbox-inspector")).toContainText("Active");
});

test("admin can hide and restore comment using comment visibility filter", async ({ page, request }) => {
  await loginAsAdmin(page);
  const { title } = await createPost(page, "admin-comment-moderation");
  const commentText = "Admin moderation smoke comment";
  const id = Number(new URL(page.url()).pathname.split("/").pop());
  async function checkPublicCounts(expected) {
    const thread = await request.get(`/api/posts/${id}/comments`);
    expect((await thread.json()).totalCount).toBe(expected);
    for (const path of ["/api/posts", `/api/search/posts?q=${encodeURIComponent(title)}`, `/api/search/overview?q=${encodeURIComponent(title)}`]) {
      const response = await request.get(path);
      expect(response.ok(), path).toBeTruthy();
      const result = await response.json();
      expect((result.items ?? result.posts).find(post => post.id === id)?.commentCount, path).toBe(expected);
    }
  }
  await checkPublicCounts(0);

  await page.getByTestId("comment-input").fill(commentText);
  await page.getByTestId("comment-submit").click();
  await expect(page.getByTestId("comment-item").first()).toContainText(commentText);

  const adminComment = page.getByTestId("comment-item").first();
  await checkPublicCounts(1);
  const adminActions = adminComment.getByTestId("comment-admin-actions");
  const moderationControls = adminComment.getByTestId("comment-inline-moderation-controls");
  await expect(adminActions).toBeVisible();
  await expect(moderationControls).toBeVisible();
  // Read both rectangles in one frame while the inserted comment settles.
  await expect(async () => {
    const bounds = await adminActions.evaluate(actions => {
      const controls = actions.querySelector('[data-testid="comment-inline-moderation-controls"]');
      if (!controls) throw new Error("Comment moderation controls are missing.");
      const parent = actions.getBoundingClientRect();
      const child = controls.getBoundingClientRect();
      return { parentTop: parent.top, parentBottom: parent.bottom, childTop: child.top, childBottom: child.bottom };
    });
    expect(bounds.childTop).toBeGreaterThanOrEqual(bounds.parentTop - 1);
    expect(bounds.childBottom).toBeLessThanOrEqual(bounds.parentBottom + 1);
  }).toPass({ timeout: 3_000 });

  const hideResponse = page.waitForResponse(response =>
    response.request().method() === "POST" && /\/api\/moderation\/comments\/\d+\/hide$/.test(response.url()));
  await page.getByTestId("comment-inline-hide").first().click();
  expect((await hideResponse).ok()).toBeTruthy();
  await page.getByTestId("comment-visibility-select").selectOption("hidden");

  const hiddenComment = page.getByTestId("comment-item").first();
  await expect(hiddenComment).toContainText(commentText);
  await expect(hiddenComment.getByTestId("comment-hidden-badge")).toBeVisible();
  await checkPublicCounts(0);
  const restoreResponse = page.waitForResponse(response =>
    response.request().method() === "POST" && /\/api\/moderation\/comments\/\d+\/restore$/.test(response.url()));
  await hiddenComment.getByTestId("comment-inline-restore").click();
  expect((await restoreResponse).ok()).toBeTruthy();

  await page.getByTestId("comment-visibility-select").selectOption("active");
  await expect(page.getByTestId("comment-item").first()).toContainText(commentText);
  await checkPublicCounts(1);
});

test("user can submit a report and admin can resolve it", async ({ page }) => {
  await loginAsAdmin(page);
  const { title } = await createPost(page, "report-target");
  const postUrl = page.url();

  await clearAuth(page);
  await loginAsSeedUser(page);
  await page.goto(postUrl);

  await page.getByTestId("post-report-menu").click();
  await page.getByTestId("post-report-toggle").click();
  await page.getByTestId("post-report-submit").click();
  await expect(page.getByTestId("post-report-result")).toContainText("Thank you");

  await clearAuth(page);
  await loginAsAdmin(page);
  await page.goto("/admin");

  await expect(page.getByTestId("admin-inbox-row").first()).toContainText(title);
  await page.getByTestId("admin-inbox-reason").fill("Handled in smoke test.");
  await page.getByTestId("admin-inbox-review").click();
  await expect(page.getByTestId("admin-inbox-inspector")).toContainText("Reviewed");
});

test("admin can pause comments and creation is blocked until re-enabled", async ({ page, request }) => {
  await loginAsAdmin(page);
  await createPost(page, "comment-control");
  const postId = page.url().match(/\/posts\/(\d+)$/)?.[1];
  expect(postId, "Expected created post URL to contain an id.").toBeTruthy();

  const adminToken = await loginViaApi(request, "admin", ADMIN_PASSWORD);
  await setAdminControl(request, adminToken, "new-comments", false);

  const userToken = await loginViaApi(request, "user", USER_PASSWORD);
  const blocked = await request.post(`/api/posts/${postId}/comments`, {
    headers: {
      Authorization: `Bearer ${userToken}`,
    },
    data: {
      postId: Number(postId),
      text: "Blocked smoke comment",
    },
  });
  expect(blocked.status()).toBe(403);

  await setAdminControl(request, adminToken, "new-comments", true);
  const allowed = await request.post(`/api/posts/${postId}/comments`, {
    headers: {
      Authorization: `Bearer ${userToken}`,
    },
    data: {
      postId: Number(postId),
      text: "Allowed smoke comment",
    },
  });
  expect(allowed.ok(), `Comment should be allowed after re-enable, got HTTP ${allowed.status()}`).toBeTruthy();
});

test("hobby project lifecycle stays connected across diary, showcase, discovery, moves, and moderation", async ({ page, request }) => {
  test.setTimeout(120_000);

  await loginAsSeedUser(page);
  const userToken = await page.evaluate(() => localStorage.getItem("authToken"));
  expect(userToken, "Expected the seeded user session to expose its JWT.").toBeTruthy();
  const userProfile = await ensureProfileForToken(request, userToken, {
    displayName: "Project Smoke Painter",
    bio: "Builds projects for lifecycle verification.",
  });

  const projectTitle = "Smoke Alpine Expedition";
  await page.goto("/projects/new");
  await page.getByTestId("project-create-title").fill(projectTitle);
  await page.getByTestId("project-create-description").fill("A winter army diary moving from first basecoat to a curated finished showcase.");
  await page.getByTestId("project-create-kind").selectOption("Army");
  await page.getByText("More about it", { exact: false }).first().click();
  await page.getByTestId("project-create-game-system").fill("Smokehammer");
  await page.getByTestId("project-create-faction-theme").fill("Alpine expedition");
  await page.getByTestId("project-create-goal").fill("Finish and document two image-backed checkpoints");
  await page.getByTestId("project-create-submit").click();
  await expect(page).toHaveURL(/\/projects\/\d+$/);
  await expect(page.getByTestId("project-details-hero")).toContainText(projectTitle);
  await expect(page.getByTestId("project-entries-empty")).toBeVisible();

  const projectId = Number(new URL(page.url()).pathname.split("/").pop());
  expect(projectId).toBeGreaterThan(0);
  const emptyPublicRead = await request.get(`/api/projects/${projectId}`);
  expect(emptyPublicRead.status(), "Empty projects must remain owner-only.").toBe(404);

  const attachedPost = await createImagePostViaApi(request, userToken, "existing-post");
  await sendAuthedRequest(request, userToken, "POST", `/api/projects/${projectId}/posts`, {
    postId: attachedPost.id,
    milestoneLabel: "Existing post attached",
  });

  await page.goto(`/projects/${projectId}?view=diary`);
  await expect(page.getByTestId("project-diary")).toContainText(attachedPost.title);
  await expect(page.getByTestId("project-diary")).toContainText("Existing post attached");
  expect((await request.get(`/api/projects/${projectId}`)).ok(), "The first visible entry should make the project public.").toBeTruthy();

  await page.goto(`/posts/new?projectId=${projectId}`);
  await expect(page.getByTestId("create-post-project")).toHaveValue(String(projectId));
  await page.getByTestId("create-post-title").fill("Alpine command checkpoint");
  await page.getByTestId("create-post-content").fill("The command group now has its final winter palette and snow texture.");
  await page.getByTestId("create-post-project-toggle").click();
  await page.getByTestId("create-post-milestone").fill("Command group complete");
  await page.getByTestId("create-post-images").setInputFiles(SAMPLE_IMAGE_PATH);
  const publishResponsePromise = page.waitForResponse((response) =>
    response.request().method() === "POST" && response.url().endsWith("/api/posts/with-image"));
  await page.getByTestId("create-post-submit").click();
  const publishResponse = await publishResponsePromise;
  expect(publishResponse.ok(), `Project-aware image publish failed with HTTP ${publishResponse.status()}.`).toBeTruthy();
  await expect(page).toHaveURL(new RegExp(`/projects/${projectId}\\?view=diary#post-\\d+$`));
  const milestonePostId = Number(new URL(page.url()).hash.replace("#post-", ""));
  expect(milestonePostId).toBeGreaterThan(0);
  await expect(page.getByTestId("project-diary")).toContainText("Command group complete");

  await sendAuthedRequest(request, userToken, "PUT", `/api/projects/${projectId}/showcase`, {
    postIds: [attachedPost.id, milestonePostId],
  });
  let showcaseResponse = await request.get(`/api/projects/${projectId}/showcase`);
  let showcase = await showcaseResponse.json();
  expect(showcase.items.map((entry) => entry.postId)).toEqual([attachedPost.id, milestonePostId]);

  await sendAuthedRequest(request, userToken, "PUT", `/api/projects/${projectId}/showcase`, {
    postIds: [milestonePostId, attachedPost.id],
  });
  showcaseResponse = await request.get(`/api/projects/${projectId}/showcase`);
  showcase = await showcaseResponse.json();
  expect(showcase.items.map((entry) => entry.postId)).toEqual([milestonePostId, attachedPost.id]);

  await sendAuthedRequest(request, userToken, "PUT", `/api/projects/${projectId}/cover`, {
    postId: attachedPost.id,
  });
  const completedResponse = await sendAuthedRequest(request, userToken, "PUT", `/api/projects/${projectId}/status`, {
    status: "Completed",
  });
  const completed = await completedResponse.json();
  expect(completed.status).toBe("Completed");
  expect(completed.coverPostId).toBe(attachedPost.id);

  await clearAuth(page);
  await page.goto("/projects");
  await expect(page.getByTestId("project-list")).toContainText(projectTitle);
  await page.goto(`/projects/${projectId}`);
  await expect(page.getByTestId("project-showcase")).toBeVisible();
  await expect(page.getByTestId("project-showcase")).toContainText("Alpine command checkpoint");
  await page.goto(`/projects/${projectId}?view=diary`);
  await expect(page.getByTestId("project-diary")).toContainText("Command group complete");
  await page.goto(`/users/${encodeURIComponent(userProfile.userId)}`);
  await expect(page.getByTestId("profile-projects")).toContainText(projectTitle);
  await page.goto(`/search?q=${encodeURIComponent("Smoke Alpine")}&tab=projects`);
  await expect(page.getByTestId("search-projects-results")).toContainText(projectTitle);

  const reopeningPost = await createImagePostViaApi(request, userToken, "reopen", {
    projectId,
    milestoneLabel: "Reinforcements arrive",
  });
  let ownerRead = await request.get(`/api/projects/${projectId}`, {
    headers: { Authorization: `Bearer ${userToken}` },
  });
  let project = await ownerRead.json();
  expect(project.status).toBe("InProgress");
  expect(project.completedUtc).toBeNull();

  const destination = await createHobbyProjectViaApi(request, userToken, "move-target");
  const beforeMove = await request.get(`/api/posts/${attachedPost.id}`);
  expect((await beforeMove.json()).project?.id).toBe(projectId);
  await sendAuthedRequest(request, userToken, "POST", `/api/projects/${destination.id}/posts`, {
    postId: attachedPost.id,
    sourceProjectId: projectId,
    milestoneLabel: "Transferred detachment",
  });
  ownerRead = await request.get(`/api/projects/${projectId}`, {
    headers: { Authorization: `Bearer ${userToken}` },
  });
  project = await ownerRead.json();
  expect(project.selectedCoverPostId, "Moving the selected cover must clear the explicit source selection.").toBeNull();
  expect(project.coverPostId, "Moving the selected cover must remove the moved post from the effective cover.").not.toBe(attachedPost.id);
  expect(project.coverPostId, "The source project should fall back to its remaining showcase image.").toBe(milestonePostId);
  expect(project.entryCount).toBe(2);

  const afterMove = await request.get(`/api/posts/${attachedPost.id}`);
  expect((await afterMove.json()).project?.id).toBe(destination.id);

  await page.evaluate(() => localStorage.removeItem("authToken"));
  await page.context().clearCookies();
  async function checkPublicMilestone(visible, width) {
    const response = await request.get(`/api/posts/${milestonePostId}`);
    expect(response.ok()).toBeTruthy();
    const post = await response.json();
    if (visible) {
      expect(post.project?.id).toBe(projectId);
    } else {
      expect(post.project ?? null).toBeNull();
    }

    await page.setViewportSize({ width, height: 900 });
    await page.goto(`/posts/${milestonePostId}`);
    const image = page.getByTestId("post-details-image");
    await expect(image).toBeVisible();
    await expect.poll(() => image.evaluate(img => img.naturalWidth)).toBeGreaterThan(0);
    const link = page.getByTestId("post-details-project-link");
    if (visible) {
      await expect(link).toContainText(`Part of ${projectTitle}`);
      await expect(link).toContainText("Command group complete");
    } else {
      await expect(link).toHaveCount(0);
      await expect(page.locator("body")).not.toContainText(projectTitle);
    }
  }

  await checkPublicMilestone(true, 1440);
  let lifecycleResponse = await sendAuthedRequest(request, userToken, "POST", `/api/projects/${projectId}/archive`);
  project = await lifecycleResponse.json();
  expect(project.isArchived).toBeTruthy();
  await checkPublicMilestone(false, 1440);
  expect((await request.get(`/api/projects/${projectId}`)).status()).toBe(404);
  lifecycleResponse = await sendAuthedRequest(request, userToken, "POST", `/api/projects/${projectId}/restore`);
  project = await lifecycleResponse.json();
  expect(project.isArchived).toBeFalsy();
  await checkPublicMilestone(true, 390);
  expect((await request.get(`/api/projects/${projectId}`)).ok()).toBeTruthy();

  const adminToken = await loginViaApi(request, "admin", ADMIN_PASSWORD);
  await sendAuthedRequest(request, adminToken, "POST", `/api/reports/projects/${projectId}`, {
    reasonCode: "Other",
    details: "Project lifecycle moderation smoke report.",
  });
  await sendAuthedRequest(request, adminToken, "POST", `/api/moderation/projects/${projectId}/hide`, {
    reason: "Project lifecycle moderation smoke hide.",
  });
  expect((await request.get(`/api/projects/${projectId}`)).status()).toBe(404);
  await checkPublicMilestone(false, 390);
  const hiddenOwnerRead = await request.get(`/api/projects/${projectId}`, {
    headers: { Authorization: `Bearer ${userToken}` },
  });
  expect(hiddenOwnerRead.ok()).toBeTruthy();
  expect((await hiddenOwnerRead.json()).isHidden).toBeTruthy();

  await sendAuthedRequest(request, adminToken, "POST", `/api/moderation/projects/${projectId}/restore`, {
    reason: "Project lifecycle moderation smoke restore.",
  });
  expect((await request.get(`/api/projects/${projectId}`)).ok()).toBeTruthy();
  await checkPublicMilestone(true, 390);
  expect(reopeningPost.project?.id).toBe(projectId);
});
