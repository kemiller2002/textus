// A deterministic stand-in for the two GitHub hosts Textus reads at runtime
// (api.github.com and raw.githubusercontent.com), served from files on disk
// through Playwright request interception. It answers exactly the requests
// the public provider makes: revision resolution, a recursive tree listing
// and raw file content at a commit. Tests can change a file, move the ref to
// a new commit, fail a path or simulate rate limiting.

import { createHash } from "node:crypto";
import { readFileSync, readdirSync, statSync } from "node:fs";
import { join, relative, sep } from "node:path";

const CORS = {
  "access-control-allow-origin": "*",
  "access-control-expose-headers": "x-ratelimit-remaining, x-ratelimit-reset, retry-after",
};

const blobSha = (bytes) =>
  createHash("sha1").update(Buffer.concat([Buffer.from(`blob ${bytes.length}\0`), bytes])).digest("hex");

const walk = (dir) =>
  readdirSync(dir).flatMap((name) => {
    const full = join(dir, name);
    return statSync(full).isDirectory() ? walk(full) : [full];
  });

/** Snapshot a directory as repository files: { "path/in/repo": Buffer }. */
export const filesFrom = (directory, prefix) =>
  Object.fromEntries(
    walk(directory).map((full) => [
      `${prefix}/${relative(directory, full).split(sep).join("/")}`,
      readFileSync(full),
    ]));

const commitSha = (files, salt) =>
  createHash("sha1")
    .update(salt)
    .update(Object.entries(files).sort(([a], [b]) => a.localeCompare(b)).map(([p, b]) => `${p}:${blobSha(b)}`).join("\n"))
    .digest("hex");

export class GitHubDouble {
  /**
   * With `token`, the repository is private: it answers only API requests
   * that bear that token, and is "not found" to everything else, raw host
   * included, as GitHub is.
   */
  constructor({ owner, repository, ref = "main", files, token = null }) {
    this.token = token;
    this.credentialed = []; // { url, authorization } for every request that carried one
    this.owner = owner;
    this.repository = repository;
    this.ref = ref;
    this.commits = new Map();
    this.failures = new Map(); // path -> status
    this.rateLimited = false;
    this.requests = [];
    this.delayMs = 0;
    this.commit(files);
  }

  /** Record a new commit and move the ref to it. Returns its SHA. */
  commit(files) {
    const sha = commitSha(files, String(this.commits.size));
    this.commits.set(sha, files);
    this.head = sha;
    return sha;
  }

  /** Change (or with null, delete) files in a new commit on the ref. */
  change(edits) {
    const files = { ...this.commits.get(this.head) };
    for (const [path, content] of Object.entries(edits)) {
      if (content === null) delete files[path];
      else files[path] = Buffer.isBuffer(content) ? content : Buffer.from(content);
    }
    return this.commit(files);
  }

  async install(context) {
    await context.route("https://api.github.com/**", (route) => this.#api(route));
    await context.route("https://raw.githubusercontent.com/**", (route) => this.#raw(route));
  }

  /** For tests that place several repositories on the same hosts. */
  handleApi(route) { return this.#api(route); }
  handleRaw(route) { return this.#raw(route); }

  async #reply(route, status, body, headers = {}) {
    if (this.delayMs > 0) await new Promise((r) => setTimeout(r, this.delayMs));
    await route.fulfill({ status, body, headers: { ...CORS, ...headers } });
  }

  async #api(route) {
    const request = route.request();
    if (request.method() === "OPTIONS") return this.#reply(route, 204, "", { "access-control-allow-headers": "accept, authorization" });
    const url = new URL(request.url());
    this.requests.push(url.href);
    const authorization = request.headers()["authorization"] ?? null;
    if (authorization !== null) this.credentialed.push({ url: url.href, authorization });
    const own = url.pathname.startsWith(`/repos/${this.owner}/${this.repository}/`);
    if (this.token !== null && own && authorization !== `Bearer ${this.token}`) {
      return authorization === null
        ? this.#reply(route, 404, JSON.stringify({ message: "Not Found" }), { "content-type": "application/json" })
        : this.#reply(route, 401, JSON.stringify({ message: "Bad credentials" }), { "content-type": "application/json" });
    }
    if (this.rateLimited) {
      return this.#reply(route, 403, JSON.stringify({ message: "API rate limit exceeded" }), {
        "content-type": "application/json", "x-ratelimit-remaining": "0", "x-ratelimit-reset": "1893456000",
      });
    }
    const base = `/repos/${this.owner}/${this.repository}`;
    const path = decodeURIComponent(url.pathname);
    if (path.startsWith(`${base}/commits/`)) {
      const ref = path.slice(`${base}/commits/`.length);
      // HEAD names the default branch, as it does on GitHub.
      const sha = ref === this.ref || ref === "HEAD" ? this.head : this.commits.has(ref) ? ref : null;
      return sha === null
        ? this.#reply(route, 422, JSON.stringify({ message: `No commit found for SHA: ${ref}` }), { "content-type": "application/json" })
        : this.#reply(route, 200, sha, { "content-type": "application/vnd.github.sha" });
    }
    if (path.startsWith(`${base}/git/trees/`)) {
      const treeish = path.slice(`${base}/git/trees/`.length);
      const [sha, root = ""] = treeish.split(":");
      const files = this.commits.get(sha);
      if (files === undefined) return this.#reply(route, 404, JSON.stringify({ message: "Not Found" }), { "content-type": "application/json" });
      const prefix = root === "" ? "" : `${root}/`;
      const tree = Object.entries(files)
        .filter(([p]) => p.startsWith(prefix))
        .map(([p, bytes]) => ({ path: p.slice(prefix.length), mode: "100644", type: "blob", sha: blobSha(bytes), size: bytes.length }));
      return this.#reply(route, 200, JSON.stringify({ sha, tree, truncated: false }), { "content-type": "application/json" });
    }
    if (path.startsWith(`${base}/contents/`)) {
      // The contents endpoint with the raw media type returns the file itself.
      const file = path.slice(`${base}/contents/`.length);
      const bytes = this.commits.get(url.searchParams.get("ref") ?? this.head)?.[file];
      if (this.failures.has(file)) return this.#reply(route, this.failures.get(file), "failure");
      return bytes === undefined || request.headers()["accept"] !== "application/vnd.github.raw+json"
        ? this.#reply(route, 404, JSON.stringify({ message: "Not Found" }), { "content-type": "application/json" })
        : this.#reply(route, 200, bytes, { "content-type": "application/vnd.github.raw+json; charset=utf-8" });
    }
    return this.#reply(route, 404, JSON.stringify({ message: "Not Found" }), { "content-type": "application/json" });
  }

  async #raw(route) {
    const url = new URL(route.request().url());
    this.requests.push(url.href);
    const authorization = route.request().headers()["authorization"] ?? null;
    if (authorization !== null) this.credentialed.push({ url: url.href, authorization });
    if (this.token !== null && url.pathname.startsWith(`/${this.owner}/${this.repository}/`)) return this.#reply(route, 404, "404: Not Found");
    const parts = decodeURIComponent(url.pathname).split("/").slice(1);
    const [owner, repository, sha, ...rest] = parts;
    const path = rest.join("/");
    if (owner !== this.owner || repository !== this.repository) return this.#reply(route, 404, "404: Not Found");
    if (this.failures.has(path)) return this.#reply(route, this.failures.get(path), "failure");
    const bytes = this.commits.get(sha)?.[path];
    if (bytes === undefined) return this.#reply(route, 404, "404: Not Found");
    const type = path.endsWith(".png") ? "image/png" : path.endsWith(".pdf") ? "application/pdf" : "text/plain; charset=utf-8";
    if (this.delayMs > 0) await new Promise((r) => setTimeout(r, this.delayMs));
    await route.fulfill({ status: 200, body: bytes, headers: { ...CORS, "content-type": type } });
  }
}
