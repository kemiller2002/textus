// Minimal static file server for the built site (site-dist), mirroring how
// GitHub Pages serves it: under a base path, with correct WebAssembly types.
import { createServer } from "node:http";
import { readFile, stat } from "node:fs/promises";
import { extname, join, normalize } from "node:path";

const TYPES = {
  ".html": "text/html; charset=utf-8", ".js": "text/javascript", ".mjs": "text/javascript", ".css": "text/css",
  ".json": "application/json", ".wasm": "application/wasm", ".svg": "image/svg+xml", ".png": "image/png",
  ".woff2": "font/woff2", ".dat": "application/octet-stream", ".txt": "text/plain",
};

export const serve = ({ root, base = "/", port = 0 }) =>
  new Promise((resolve) => {
    const server = createServer(async (request, response) => {
      const url = new URL(request.url, "http://localhost");
      if (!url.pathname.startsWith(base)) { response.writeHead(404).end("Not found"); return; }
      const relativePath = normalize(decodeURIComponent(url.pathname.slice(base.length))).replace(/^(\.\.[/\\])+/, "");
      let file = join(root, relativePath);
      try {
        if ((await stat(file)).isDirectory()) file = join(file, "index.html");
        const body = await readFile(file);
        response.writeHead(200, { "content-type": TYPES[extname(file)] ?? "application/octet-stream", "cache-control": "no-store" });
        response.end(body);
      } catch {
        response.writeHead(404, { "content-type": "text/plain" }).end("Not found");
      }
    });
    server.listen(port, "127.0.0.1", () => resolve({ server, url: `http://127.0.0.1:${server.address().port}${base}` }));
  });

if (import.meta.url === `file://${process.argv[1]}`) {
  const { url } = await serve({ root: process.argv[2] ?? "site-dist", base: process.argv[3] ?? "/textus/", port: Number(process.argv[4] ?? 4173) });
  console.log(`Serving at ${url}`);
}
