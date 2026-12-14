// Reads a PDF the way a reviewer would check it: page count and size, the
// text of each page, word positions and embedded images. Uses poppler
// (pdfinfo, pdftotext, pdfimages). A missing tool is an error, never a skip:
// print fidelity is not verified unless the PDF was actually read.
import { execFileSync } from "node:child_process";

const run = (tool, args) => execFileSync(tool, args, { encoding: "utf8", maxBuffer: 256 * 1024 * 1024 });

export const readPdf = (file) => {
  const info = run("pdfinfo", [file]);
  const [, width, height] = info.match(/Page size:\s+([\d.]+) x ([\d.]+)/);
  const pages = run("pdftotext", ["-layout", file, "-"]).split("\f").slice(0, -1);
  const words = [...run("pdftotext", ["-bbox", file, "-"]).matchAll(/xMin="([\d.]+)" yMin="([\d.]+)" xMax="([\d.]+)" yMax="([\d.]+)">([^<]*)</g)]
    .map(([, x0, y0, x1, y1, word]) => ({ x0: Number(x0), y0: Number(y0), x1: Number(x1), y1: Number(y1), word }));
  const images = run("pdfimages", ["-list", file]).split("\n").slice(2).filter((line) => line.trim() !== "").length;
  return {
    pageCount: Number(info.match(/Pages:\s+(\d+)/)[1]),
    width: Number(width),
    height: Number(height),
    pages,
    text: pages.join("\n"),
    words,
    images,
  };
};

/** Collapses white space so a phrase matches across line wraps. */
export const flat = (text) => text.replace(/\s+/g, " ");

/** Renders pages to PNG for visual inspection. */
export const renderPages = (file, prefix, { first = 1, last = 4, dpi = 60 } = {}) =>
  run("pdftoppm", ["-png", "-r", String(dpi), "-f", String(first), "-l", String(last), file, prefix]);
