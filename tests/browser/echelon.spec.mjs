// Functional end-to-end checks for the Echelon-native site (dist-v2/).
//
// Every page but /search/ is static HTML and must work without JavaScript.
// /search/ runs the F# search engine compiled to .NET WebAssembly behind
// Limen's browser kernel; these tests drive the real runtime (no mocks of the
// engine) and use request interception only to create the loading and failure
// conditions a reader can meet. Measurements are written to
// test-results/echelon-evidence.json.
import { expect, test } from "@playwright/test";
import AxeBuilder from "@axe-core/playwright";
import { mkdir, writeFile } from "node:fs/promises";

const base = process.env.SITE_BASE_URL ?? "http://127.0.0.1:4001";
const wcag = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa"];
const article = "/2026/07/12/Requirements-Disagreement.html";
const evidence = {};

const record = (key, value) => {
  evidence[key] = value;
};

test.afterAll(async () => {
  await mkdir("test-results", { recursive: true });
  const path = `test-results/echelon-evidence-${test.info().workerIndex}.json`;
  await writeFile(path, JSON.stringify(evidence, null, 2));
});

// Collects every response a page makes, so a test can assert what was (and
// was not) downloaded.
const watchResponses = (page) => {
  const responses = [];
  page.on("response", (response) => responses.push(response));
  return responses;
};

const searchRunning = (page) =>
  page.waitForFunction(() => document.documentElement.dataset.searchRuntime === "running", null, { timeout: 30_000 });

const status = (page) => page.locator("#search-status");

test.describe("static pages", () => {
  test("home presents the latest essay and reaches every primary destination", async ({ page }) => {
    await page.goto(base + "/");
    await expect(page.getByRole("heading", { level: 1 })).toHaveText("Kevin M. Miller");
    const latest = page.locator("#latest-title a");
    await expect(latest).toBeVisible();

    const primary = page.getByRole("navigation", { name: "Primary" });
    for (const [name, heading] of [
      ["Writing", "Writing"],
      ["Search", "Search"],
      ["Work", "Echelon Foundry"],
      ["Speaking", "Speaking"],
      ["About", "About"],
      ["Contact", "Contact"],
    ]) {
      await page.goto(base + "/");
      await primary.getByRole("link", { name, exact: true }).click();
      await expect(page.getByRole("heading", { level: 1 })).toHaveText(heading);
      await expect(page.getByRole("navigation", { name: "Primary" }).locator('[aria-current="page"]')).toHaveText(name);
    }
  });

  test("the archive lists every essay and its year navigation jumps to the year", async ({ page }) => {
    await page.goto(base + "/blog/");
    const index = await (await page.request.get(base + "/search/index.json")).json();
    const listed = await page.locator("main a[href$='.html']").evaluateAll((links) =>
      [...new Set(links.map((link) => new URL(link.href).pathname))],
    );
    for (const entry of index.entries) {
      expect(listed, `archive omits ${entry.route}`).toContain(decodeURI(entry.route));
    }
    const years = page.getByRole("list", { name: "Years" }).getByRole("link");
    const first = years.first();
    const year = (await first.textContent()).trim().slice(0, 4);
    await first.click();
    await expect(page).toHaveURL(new RegExp(`#writing-${year}$`));
    await expect(page.locator(`#writing-${year}`)).toBeInViewport();
  });

  test("an article is static HTML composed with Folio's article recipe", async ({ page }) => {
    const responses = watchResponses(page);
    await page.goto(base + article, { waitUntil: "load" });
    await expect(page.locator("article.ef-article h1")).toHaveText("When Disagreement Doesn't Mean Ambiguity");
    await expect(page.locator(".ef-article-header [data-kicker]")).toContainText("July 12, 2026");
    await expect(page.locator(".ef-meta-list")).toContainText("Reading time");
    await expect(page.locator(".ef-longform p").first()).toBeVisible();
    // The outline's links target headings that exist.
    const targets = await page.getByRole("navigation", { name: "On this page" }).getByRole("link").evaluateAll((links) =>
      links.map((link) => link.getAttribute("href")),
    );
    expect(targets.length).toBeGreaterThan(1);
    for (const target of targets) await expect(page.locator(target)).toHaveCount(1);
    // Reading an article downloads no script and no WebAssembly.
    const executable = responses.map((response) => response.url()).filter((url) => /\.(m?js|wasm)(\?|$)/.test(url));
    expect(executable).toEqual([]);
    const bytes = (await Promise.all(responses.map(async (response) => (await response.body().catch(() => Buffer.alloc(0))).length)))
      .reduce((sum, size) => sum + size, 0);
    record("articleRequests", responses.length);
    record("articleBytes", bytes);
  });

  test("an article's previous and next links and every internal link resolve", async ({ page }) => {
    await page.goto(base + article);
    await expect(page.locator('a[rel="prev"]')).toHaveCount(1);
    const hrefs = await page.locator("a[href^='/']").evaluateAll((links) => [...new Set(links.map((link) => link.getAttribute("href")))]);
    for (const href of hrefs) {
      const response = await page.request.get(base + href.split("#")[0]);
      expect(response.status(), href).toBe(200);
    }
  });

  test("the narrow-screen menu keeps every destination reachable without overflow", async ({ page }) => {
    for (const width of [390, 320]) {
      await page.setViewportSize({ width, height: 800 });
      await page.goto(base + "/");
      const links = page.getByRole("navigation", { name: "Primary" }).getByRole("link");
      await expect(links).toHaveCount(6);
      for (const link of await links.all()) {
        await expect(link).toBeVisible();
        const box = await link.boundingBox();
        expect(box.x).toBeGreaterThanOrEqual(0);
        expect(box.x + box.width).toBeLessThanOrEqual(width + 1);
        expect(box.height).toBeGreaterThanOrEqual(24);
      }
      const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
      expect(overflow).toBeLessThanOrEqual(1);
    }
  });

  test("keyboard: skip link, then the primary navigation in order", async ({ page }) => {
    await page.goto(base + article);
    await page.keyboard.press("Tab");
    await expect(page.locator(".forma-skip-link")).toBeFocused();
    await page.keyboard.press("Enter");
    await expect(page.locator("#main-content")).toBeFocused();
    await page.goto(base + "/");
    const order = [];
    for (let step = 0; step < 8; step += 1) {
      await page.keyboard.press("Tab");
      order.push(await page.evaluate(() => (document.activeElement?.textContent ?? "").replace(/\s+/g, " ").trim()));
    }
    expect(order.slice(0, 8)).toEqual(["Skip to main content", "KM Kevin M. Miller", "Writing", "Search", "Work", "Speaking", "About", "Contact"]);
  });

  test("print uses Folio's print stylesheet and produces a PDF without site chrome", async ({ page }) => {
    await page.goto(base + article);
    await page.emulateMedia({ media: "print" });
    const printSheet = await page.evaluate(() =>
      [...document.styleSheets].some((sheet) => sheet.href?.endsWith("/assets/folio/print.css") && sheet.media.mediaText === "print"),
    );
    expect(printSheet).toBe(true);
    // Forma hides the site navigation for print; Folio lays out the article.
    await expect(page.locator(".forma-site-nav")).toBeHidden();
    await expect(page.locator("article.ef-article h1")).toBeVisible();
    const longform = await page.locator(".ef-longform h2").first().evaluate((heading) => ({
      breakAfter: getComputedStyle(heading).breakAfter,
      orphans: getComputedStyle(heading.closest(".ef-longform")).orphans,
    }));
    expect(longform.breakAfter).toBe("avoid");
    await page.emulateMedia({ media: "screen" });
    expect(await page.locator(".ef-longform h2").first().evaluate((heading) => getComputedStyle(heading).breakAfter)).toBe("auto");
    await page.emulateMedia({ media: "print" });
    const pdf = await page.pdf({ format: "Letter" });
    const pages = (pdf.toString("latin1").match(/\/Type\s*\/Page[^s]/g) ?? []).length;
    expect(pages).toBeGreaterThan(0);
    record("articlePdfBytes", pdf.length);
    record("articlePdfPages", pages);
  });

  test("Atom, RSS and sitemap are well-formed and list published articles", async ({ page }) => {
    const index = await (await page.request.get(base + "/search/index.json")).json();
    await page.goto(base + "/");
    const parse = (xml) =>
      page.evaluate((text) => {
        const document = new DOMParser().parseFromString(text, "application/xml");
        return {
          error: document.querySelector("parsererror")?.textContent ?? null,
          root: document.documentElement.localName,
          entries: document.getElementsByTagName("entry").length,
          items: document.getElementsByTagName("item").length,
          locs: [...document.getElementsByTagName("loc")].map((loc) => loc.textContent),
        };
      }, xml);

    const atom = await parse(await (await page.request.get(base + "/feed.xml")).text());
    expect(atom.error).toBeNull();
    expect(atom.root).toBe("feed");
    expect(atom.entries).toBeGreaterThan(0);

    const rss = await parse(await (await page.request.get(base + "/rss.xml")).text());
    expect(rss.error).toBeNull();
    expect(rss.root).toBe("rss");
    expect(rss.items).toBe(atom.entries);

    const sitemap = await parse(await (await page.request.get(base + "/sitemap.xml")).text());
    expect(sitemap.error).toBeNull();
    const paths = sitemap.locs.map((loc) => decodeURI(new URL(loc).pathname));
    expect(paths).toContain("/search/");
    for (const entry of index.entries) expect(paths, entry.route).toContain(decodeURI(entry.route));
  });

  test("an unknown URL is answered by the static 404 page", async ({ page }) => {
    await page.goto(base + "/404.html");
    await expect(page.getByRole("heading", { level: 1 })).toHaveText("That page is not here.");
  });
});

test.describe("search (F# engine on .NET WebAssembly via Limen)", () => {
  test("the real runtime starts, restores the query from the URL and finds essays", async ({ page }) => {
    const responses = watchResponses(page);
    const started = Date.now();
    await page.goto(base + "/search/?q=negotiation");
    await searchRunning(page);
    record("searchRuntimeReadyMs", Date.now() - started);

    const wasm = responses.filter((response) => response.url().endsWith(".wasm"));
    expect(wasm.length).toBeGreaterThan(5);
    expect(wasm.every((response) => response.status() === 200)).toBe(true);
    expect(responses.some((response) => /KevinMiller\.Site\.Engine\.[^/]*\.wasm$/.test(response.url()))).toBe(true);
    const wasmBytes = (await Promise.all(wasm.map(async (response) => (await response.body()).length))).reduce((sum, size) => sum + size, 0);
    record("searchWasmFiles", wasm.length);
    record("searchWasmBytesUncompressed", wasmBytes);

    // The engine, not this page, wrote the status and the results.
    await expect(page.locator("#search-query")).toHaveValue("negotiation");
    await expect(status(page)).toHaveAttribute("data-state", "ready");
    await expect(status(page)).toContainText("match “negotiation”");
    const results = page.getByRole("list", { name: "Search results" }).getByRole("link");
    expect(await results.count()).toBeGreaterThan(0);
    await expect(page.locator("[data-requires-engine]")).not.toHaveAttribute("inert");
  });

  test("typing updates results and the address, the year narrows them, clear resets", async ({ page }) => {
    await page.goto(base + "/search/");
    await searchRunning(page);
    await expect(status(page)).toContainText("Search ");

    await page.locator("#search-query").fill("f#");
    await expect(page).toHaveURL(/\/search\/\?q=f%23$/);
    await expect(status(page)).toContainText("match “f#”");
    const all = await page.getByRole("list", { name: "Search results" }).getByRole("listitem").count();

    const year = page.getByRole("combobox", { name: "Year" });
    await year.selectOption("2014");
    await expect(page).toHaveURL(/\?q=f%23&year=2014$/);
    const dates = await page.getByRole("list", { name: "Search results" }).locator(".forma-index__marker").allTextContents();
    expect(dates.length).toBeGreaterThan(0);
    expect(dates.length).toBeLessThanOrEqual(all);
    for (const date of dates) expect(date).toContain("2014");

    await page.getByRole("button", { name: "Clear", exact: true }).click();
    await expect(page.locator("#search-query")).toHaveValue("");
    await expect(page).toHaveURL(/\/search\/$/);
    await expect(page.getByRole("list", { name: "Search results" })).toBeHidden();
  });

  test("no matches shows the empty state with a way out", async ({ page }) => {
    await page.goto(base + "/search/?q=zzzzqqq");
    await searchRunning(page);
    await expect(page.getByRole("heading", { name: "No essays match" })).toBeVisible();
    await page.getByRole("button", { name: "Clear the search" }).click();
    await expect(page.getByRole("heading", { name: "No essays match" })).toBeHidden();
  });

  test("keyboard: type a query, tab to a result, open it", async ({ page }) => {
    await page.goto(base + "/search/");
    await searchRunning(page);
    await page.locator("#search-query").focus();
    await page.keyboard.type("concrete");
    await expect(status(page)).toContainText("match");
    // Clear, year, then the first result.
    await page.keyboard.press("Tab");
    await page.keyboard.press("Tab");
    await page.keyboard.press("Tab");
    const focused = await page.evaluate(() => document.activeElement?.getAttribute("href"));
    expect(focused).toMatch(/\.html$/);
    await page.keyboard.press("Enter");
    await expect(page).toHaveURL(new RegExp(focused.replace(/[.*+?^${}()|[\]\\]/g, "\\$&") + "$"));
    await expect(page.locator("article.ef-article h1")).toBeVisible();
  });

  test("while the index loads, the page says so and the controls wait", async ({ page }) => {
    let release;
    const gate = new Promise((resolve) => {
      release = resolve;
    });
    await page.route("**/search/index.json", async (route) => {
      await gate;
      await route.continue();
    });
    await page.goto(base + "/search/?q=negotiation");
    // Limen applies the engine's first view at once; kernel.start() itself
    // settles only after that view's effects (the index request) complete.
    await expect(status(page)).toHaveAttribute("data-state", "loading");
    await expect(status(page)).toHaveText("Loading the search index…");
    await expect(page.locator("#search-query")).toBeDisabled();
    await expect(page.locator("[data-requires-engine]")).toHaveAttribute("aria-busy", "true");
    release();
    await searchRunning(page);
    await expect(status(page)).toHaveAttribute("data-state", "ready");
    await expect(page.locator("#search-query")).toBeEnabled();
    await expect(page.locator("[data-requires-engine]")).toHaveAttribute("aria-busy", "false");
  });

  test("an index failure is explained and retry recovers", async ({ page }) => {
    let failures = 1;
    await page.route("**/search/index.json", async (route) => {
      if (failures > 0) {
        failures -= 1;
        await route.fulfill({ status: 500, body: "unavailable" });
      } else {
        await route.continue();
      }
    });
    await page.goto(base + "/search/?q=negotiation");
    await searchRunning(page);
    await expect(status(page)).toHaveAttribute("data-state", "error");
    await expect(status(page)).toContainText("HTTP 500");
    const alert = page.getByRole("alert");
    await expect(alert).toContainText("Search is unavailable.");
    await expect(alert.getByRole("link", { name: "writing archive" })).toHaveAttribute("href", "/blog/");
    await alert.getByRole("button", { name: "Try again" }).click();
    await expect(status(page)).toHaveAttribute("data-state", "ready");
    await expect(alert).toBeHidden();
  });

  test("if WebAssembly cannot start, the page says so and keeps the archive path", async ({ page }) => {
    await page.route(/dotnet\.native\.[^/]*\.wasm$/, (route) => route.abort());
    await page.goto(base + "/search/");
    await page.waitForFunction(() => document.documentElement.dataset.searchRuntime === "unavailable", null, { timeout: 30_000 });
    await expect(page.locator("[data-engine-runtime]")).toBeVisible();
    await expect(page.locator("[data-engine-runtime]")).toContainText("writing archive");
    await expect(page.locator("[data-requires-engine]")).toHaveAttribute("inert", "");
  });

  test("without JavaScript the search page explains itself", async ({ browser, request }) => {
    // Playwright disables script execution but not the parser's scripting
    // flag, so Chromium does not render <noscript> here; its content is
    // checked in the served HTML, and its effect (inert controls) in a page.
    const html = await (await request.get(base + "/search/")).text();
    const fallback = html.match(/<noscript>([\s\S]*?)<\/noscript>/)?.[1] ?? "";
    expect(fallback).toContain("Search needs JavaScript.");
    expect(fallback).toContain('<a href="/blog/">writing archive</a>');

    const context = await browser.newContext({ javaScriptEnabled: false });
    const page = await context.newPage();
    await page.goto(base + "/search/");
    await expect(page.locator("[data-requires-engine]")).toHaveAttribute("inert", "");
    await expect(page.getByRole("heading", { level: 1 })).toHaveText("Search");
    await expect(page.getByRole("navigation", { name: "Primary" }).getByRole("link", { name: "Writing" })).toBeVisible();
    await context.close();
  });

  test("search has no detectable WCAG 2.2 A/AA violations when ready, empty and failed", async ({ page }) => {
    for (const path of ["/search/?q=negotiation", "/search/?q=zzzzqqq"]) {
      await page.goto(base + path);
      await searchRunning(page);
      await expect(status(page)).toHaveAttribute("data-state", "ready");
      const results = await new AxeBuilder({ page }).withTags(wcag).analyze();
      expect(results.violations, JSON.stringify(results.violations, null, 2)).toEqual([]);
    }
    await page.route("**/search/index.json", (route) => route.fulfill({ status: 503, body: "" }));
    await page.goto(base + "/search/");
    await searchRunning(page);
    await expect(status(page)).toHaveAttribute("data-state", "error");
    const failed = await new AxeBuilder({ page }).withTags(wcag).analyze();
    expect(failed.violations, JSON.stringify(failed.violations, null, 2)).toEqual([]);
  });
});
