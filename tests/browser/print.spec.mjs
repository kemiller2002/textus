// Successful print verification (TXT-024, TXT-025, TXT-065, TXT-117).
//
// The incomplete fixture proves that formal print is blocked when content is
// missing. These tests prove the other half: a complete report prints, and
// the PDF Chromium produces actually contains every selected document, in
// order, with its cover, contents, tables, figures, captions, footnotes and
// source references. Each PDF is read back with poppler and compared with
// the source; nothing here trusts the DOM alone.
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { test, expect, reportHash, ORDINARY, ORDINARY_ROOT, repositoryFiles } from "./support/fixtures.mjs";
import { GitHubDouble } from "./support/github-double.mjs";

// Only Chromium can write a PDF from a test. In other engines these tests are
// skipped and reported as skipped, never as passed.
test.skip(({ browserName }) => browserName !== "chromium", "PDF output can be produced and read back only in Chromium");
import { readPdf, flat, renderPages } from "./support/pdf.mjs";

const OUT = "test-results/print";
const EVIDENCE = "docs/evidence/print";
mkdirSync(OUT, { recursive: true });
mkdirSync(EVIDENCE, { recursive: true });

// One phrase that occurs only in the body of each document, in report order.
const BODY_MARKERS = [
  ["monitoring-report", "Eighty readings were taken across six bays"],
  ["construction-site-a-notes", "stepped crack follows the bed joints"],
  ["construction-site-b-notes", "Corrosion staining at both bearings"],
  ["reading-notes-2024", "Capillary rise is limited by evaporation"],
  ["visit-summary", "Intermittent wheeze after exposure"],
  ["api-reference", "The gateway exposes readings over HTTP"],
  ["evidence-summary", "Fictional Holdings v. Imaginary Builders"],
  ["berlieferung-1887", "Translator's note"],
  ["old-notes", "tab-indented child"],
];

const TITLES = ["Monitoring Report", "Site A notes", "Site B notes", "Reading notes", "Visit Summary", "Sensor Gateway API", "Evidence Summary", "Überlieferung, 1887", "Legacy notes"];

const stubPrint = (page) =>
  page.addInitScript(() => { window.__printed = 0; window.print = () => { window.__printed += 1; }; });

/** Opens a print view, waits until it is ready and every image has decoded, and prints it to a PDF file. */
const printToPdf = async (page, open, hash, name, documents) => {
  await stubPrint(page);
  await open(hash);
  await expect(page.locator(".tx-print-ready")).toContainText(`Ready to print: ${documents} document`);
  await expect(page.locator(".tx-print-blocked")).toHaveCount(0);
  await expect.poll(() => page.evaluate(() =>
    [...document.querySelectorAll("ef-print-document img")].every((i) => i.complete && i.naturalWidth > 0))).toBe(true);
  await page.getByRole("button", { name: "Print or save as PDF" }).click();
  await expect.poll(() => page.evaluate(() => window.__printed)).toBe(1);
  await page.emulateMedia({ media: "print" });
  const started = Date.now();
  const file = join(OUT, `${name}.pdf`);
  await page.pdf({ path: file, preferCSSPageSize: true, printBackground: true });
  return { file, ms: Date.now() - started, pdf: readPdf(file) };
};

const order = (text, phrases) => phrases.map((p) => text.indexOf(p));

/** Layout defects measurable in the PDF itself. */
const defects = (pdf) => {
  const edge = 18; // 0.25 in
  const clipped = pdf.words.filter((w) => w.x0 < edge || w.x1 > pdf.width - edge).map((w) => w.word);
  const blankPages = pdf.pages.map((p, i) => [i + 1, p.replace(/Page \d+ of \d+/g, "").trim().length]).filter(([, n]) => n === 0).map(([n]) => n);
  return { clipped: clipped.slice(0, 10), blankPages };
};

const record = (name, data) => writeFileSync(join(EVIDENCE, `${name}.json`), JSON.stringify(data, null, 2) + "\n");

test("the complete report prints every document in order with cover, contents and references", async ({ page, open }) => {
  const { file, ms, pdf } = await printToPdf(page, open, reportHash(ORDINARY, "&view=print&print=all"), "complete-report", 9);
  const text = flat(pdf.text);

  // Branded title page.
  const cover = flat(pdf.pages[0]);
  expect(cover).toContain("Damp Investigation, Lot 14");
  expect(cover).toContain("Collected working papers (synthetic)");
  expect(cover).toContain("Example Harbor");
  expect(cover).toContain("Example Surveying Co-operative (fictional)");
  expect(cover).not.toContain("INCOMPLETE");

  // Table of contents lists every document, in order, before the first document.
  const contentsAt = text.indexOf("Contents");
  const firstBody = text.indexOf(BODY_MARKERS[0][1]);
  expect(contentsAt).toBeGreaterThan(0);
  expect(contentsAt).toBeLessThan(firstBody);
  const toc = text.slice(contentsAt, firstBody);
  const tocOrder = order(toc, TITLES);
  expect(tocOrder.every((i) => i >= 0), `contents entries: ${tocOrder}`).toBe(true);
  expect([...tocOrder].sort((a, b) => a - b)).toEqual(tocOrder);

  // Every selected document, once, in the configured order.
  const positions = order(text, BODY_MARKERS.map(([, phrase]) => phrase));
  expect(positions.every((i) => i >= 0), `document bodies: ${positions}`).toBe(true);
  expect([...positions].sort((a, b) => a - b)).toEqual(positions);
  for (const [, phrase] of BODY_MARKERS) expect(text.split(phrase).length - 1, phrase).toBe(1);

  // Headings and original text.
  for (const heading of ["Moisture movement in solid masonry", "Presenting concern", "Error codes", "Chronology", "Entry of 14 März 1887", "Setext level two"]) {
    expect(text, heading).toContain(heading);
  }
  expect(text).toContain("Maurermeister");
  expect(text).toContain("測量");

  // The large table: header and all eighty rows.
  expect(text).toContain("Relative humidity");
  const rows = Array.from({ length: 80 }, (_, i) => String(i + 1).padStart(3, "0"));
  const missingRows = rows.filter((n) => !new RegExp(`(^|\\s)${n}\\s+Bay [A-F]\\d`, "m").test(pdf.text));
  expect(missingRows).toEqual([]);

  // Figures and captions.
  expect(pdf.images).toBeGreaterThanOrEqual(3);
  for (const caption of ["Figure A-1. Crack gauge readings (synthetic).", "Figure A-2. Site plan with the affected elevation (synthetic).", "Figure B-1. Lintel detail (synthetic)."]) {
    expect(text, caption).toContain(caption);
  }

  // Footnotes, including a multi-paragraph one.
  expect(text).toContain("Patient's own description.");
  expect(text).toContain("The second paragraph of the footnote stays with it.");
  expect(text).toContain("Memo ref. M-17");

  // The printed report is the report alone (TXT-128): no source file names,
  // source register, revision or software versions unless the project file asks.
  expect(text).not.toContain("Source register");
  expect(text).not.toContain("Source revision");
  expect(text).not.toMatch(/Document \d+ of \d+/i);
  expect(text).not.toMatch(/commit [0-9a-f]{40}/);
  expect(text).not.toMatch(/Textus \d+\.\d+\.\d+ · Forma/);
  for (const path of ["long-form/monitoring-report.md", "construction/site-a/notes.md", "construction/site-b/notes.md", "medical/visit-summary.md", "legacy/OLD-NOTES.markdown"]) {
    expect(text, path).not.toContain(`Source: ${path}`);
  }

  // Unsupported syntax stays visible in print.
  expect(text).toContain("graph LR");
  expect(text).toContain("<details>");

  // Page numbering (Chromium supports CSS page-margin boxes).
  expect(pdf.pages[0]).not.toMatch(/Page 1 of/);
  expect(flat(pdf.pages[1])).toContain(`Page 2 of ${pdf.pageCount}`);
  expect(flat(pdf.pages.at(-1))).toContain(`Page ${pdf.pageCount} of ${pdf.pageCount}`);

  // Layout defects.
  const found = defects(pdf);
  expect(found.clipped, "words within 0.25 in of the page edge").toEqual([]);
  expect(found.blankPages, "blank pages").toEqual([]);
  expect(`${pdf.width}x${pdf.height}`).toBe("612x792");

  renderPages(file, join(OUT, "complete-report-page"), { first: 1, last: 6 });
  record("complete-report", {
    fixture: ORDINARY_ROOT, renderer: test.info().project.name, documents: 9, pages: pdf.pageCount, images: pdf.images,
    pdfMs: ms, pageSizePt: `${pdf.width}x${pdf.height}`, tableRowsFound: rows.length - missingRows.length, defects: found,
  });
});

test("several selected documents print together, and only those", async ({ page, open }) => {
  const hash = reportHash(ORDINARY, "&view=print&print=selected&pick=construction-site-a-notes&pick=visit-summary&pick=evidence-summary");
  const { pdf } = await printToPdf(page, open, hash, "selected-documents", 3);
  const text = flat(pdf.text);
  const included = ["stepped crack follows the bed joints", "Intermittent wheeze after exposure", "Fictional Holdings v. Imaginary Builders"];
  const positions = order(text, included);
  expect(positions.every((i) => i >= 0)).toBe(true);
  expect([...positions].sort((a, b) => a - b)).toEqual(positions);
  for (const excluded of ["Corrosion staining at both bearings", "Eighty readings were taken", "The gateway exposes readings over HTTP", "tab-indented child"]) {
    expect(text, excluded).not.toContain(excluded);
  }
  expect(text).toContain("Contents");
  expect(text).toContain("Selected documents");
  expect(pdf.images).toBeGreaterThanOrEqual(2);
  expect(defects(pdf)).toEqual({ clipped: [], blankPages: [] });
  record("selected-documents", { documents: 3, pages: pdf.pageCount, images: pdf.images });
});

test("one document prints alone with its figures and footnotes, without source details", async ({ page, open }) => {
  const { pdf } = await printToPdf(page, open, reportHash(ORDINARY, "&view=print&print=doc&doc=visit-summary"), "one-document", 1);
  const text = flat(pdf.text);
  expect(text).toContain("Visit Summary");
  expect(text).toContain("Peak flow (L/min)");
  expect(text).toContain("2026-02-24");
  expect(text).toContain("The second paragraph of the footnote stays with it.");
  // TXT-128: the source file name and register are not printed unless asked for.
  expect(text).not.toContain("medical/visit-summary.md");
  expect(text).not.toContain("Source register");
  expect(text).not.toContain("stepped crack");
  expect(defects(pdf)).toEqual({ clipped: [], blankPages: [] });
  record("one-document", { documents: 1, pages: pdf.pageCount });
});

test("a white-label report prints its own logo and footer and never the application's name (TXT-129)", async ({ page, open, github, browserName }) => {
  const project = `${ORDINARY_ROOT}/textus.report.yaml`;
  const original = repositoryFiles()[project].toString("utf8");
  github.change({
    [project]: original
      .replace("  brand: example-harbor\n", "  logo: figures/site-plan.png\n")
      .replace("print:\n", "print:\n  footer: Prepared for the client. Confidential.\n"),
  });
  const hash = `#/report?gh=kemiller2002/textus&ref=main&dir=${encodeURIComponent(ORDINARY_ROOT)}&view=print&print=all`;
  const { pdf } = await printToPdf(page, open, hash, "white-label", 9);

  // The logo is the report's own file, loaded and laid out on the cover at logo size.
  const logo = page.locator("ef-print-title-page img.tx-print-cover__logo");
  await expect(logo).toHaveCount(1);
  expect(await logo.evaluate((img) => ({ loaded: img.naturalWidth > 0, own: img.src.includes("/figures/site-plan.png"), height: img.getBoundingClientRect().height > 20 })))
    .toEqual({ loaded: true, own: true, height: true });

  const text = flat(pdf.text);
  expect(text).toContain("Damp Investigation, Lot 14");
  // The footer line runs at the foot of the pages after the cover (TXT-130), where the
  // browser prints page-margin text; the cover itself carries it only when asked.
  await expect(page.locator("ef-print-title-page ef-print-footer")).toHaveCount(0);
  expect(await page.evaluate(() => getComputedStyle(document.documentElement).getPropertyValue("--tx-print-running-footer")))
    .toContain("Prepared for the client");
  if (browserName === "chromium") {
    const first = flat(pdf.text).indexOf("Prepared for the client. Confidential.");
    expect(first).toBeGreaterThan(flat(pdf.text).indexOf("Contents"));
  }
  expect(text).not.toContain("Textus");
  expect(text).not.toContain("Example Harbor");
  expect(defects(pdf)).toEqual({ clipped: [], blankPages: [] });
  record("white-label", { pages: pdf.pageCount, logo: "figures/site-plan.png", footer: true, applicationNameInPdf: false });
});

// Long reports: 25, 50 and 100 pages and more. Each generated document
// carries a unique marker so omission is detectable.
const longRepository = (count) => {
  const root = "reports/long";
  const paragraph = "The survey team recorded conditions at each station and compared them with the previous visit, noting any change in moisture, movement or staining, and photographing each location from the same marked position. ";
  const doc = (i) => [
    `# Station ${i}`, "", `UNIQUE-MARKER-${String(i).padStart(3, "0")} opens this document.`, "",
    ...Array.from({ length: 5 }, (_, s) => [`## Visit ${s + 1}`, "", paragraph.repeat(5), "", "| Reading | Value |", "|---|---|", ...Array.from({ length: 6 }, (_, r) => `| R${r + 1} | ${i * 10 + s + r} |`), ""]).flat(),
  ].join("\n");
  const config = [
    "version: 1", "report:", `  title: Long report (${count} documents)`, "  brand: textus", "  visibility: public",
    "source:", "  provider: github", "  owner: kemiller2002", "  repository: textus", "  ref: main", `  root: ${root}`,
    "documents:", ...Array.from({ length: count }, (_, i) => `  - path: station-${i + 1}.md`), "",
  ].join("\n");
  return {
    config: `${root}/long.yaml`,
    files: Object.fromEntries([[`${root}/long.yaml`, Buffer.from(config)], ...Array.from({ length: count }, (_, i) => [`${root}/station-${i + 1}.md`, Buffer.from(doc(i + 1))])]),
  };
};

for (const [count, minimumPages] of [[12, 25], [25, 50], [50, 100]]) {
  test(`a long report of ${count} documents prints at least ${minimumPages} pages with nothing omitted`, async ({ browser, site }) => {
    test.setTimeout(180_000);
    const repository = longRepository(count);
    const context = await browser.newContext({ viewport: { width: 816, height: 1056 } });
    const github = new GitHubDouble({ owner: "kemiller2002", repository: "textus", files: repository.files });
    await github.install(context);
    const page = await context.newPage();
    const open = async (hash) => { await page.goto(site + hash); await expect(page.locator(".tx-app")).toBeVisible(); };
    const { file, ms, pdf } = await printToPdf(page, open, reportHash(repository.config, "&view=print&print=all"), `long-${count}`, count);
    const missing = Array.from({ length: count }, (_, i) => `UNIQUE-MARKER-${String(i + 1).padStart(3, "0")}`).filter((m) => !pdf.text.includes(m));
    expect(missing).toEqual([]);
    expect(pdf.pageCount).toBeGreaterThanOrEqual(minimumPages);
    expect(flat(pdf.pages.at(-1))).toContain(`Page ${pdf.pageCount} of ${pdf.pageCount}`);
    expect(defects(pdf)).toEqual({ clipped: [], blankPages: [] });
    // A heading is never the last line of a page (orphaned heading).
    const orphaned = pdf.pages.filter((p) => /Visit \d+\s*(Page \d+ of \d+)?\s*$/.test(p.trimEnd())).length;
    expect(orphaned, "pages ending in a heading").toBe(0);
    record(`long-${count}`, { documents: count, pages: pdf.pageCount, pdfMs: ms, pdfKiB: Math.round(readFileSync(file).length / 1024), orphanedHeadings: orphaned });
    await context.close();
  });
}
