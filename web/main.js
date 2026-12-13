// The composition root: the only module that touches the browser directly.
// It starts the Limen kernel with the .NET WebAssembly engine and registers
// the one governed adapter Textus uses. All application state, transitions
// and projection live in the F# engine.

import { BrowserKernel } from "./vendor/limen/index.js";
import { DotnetWasmTransport } from "./vendor/limen/hosts/dotnet-wasm-transport.js";
import { adaptersCapability } from "./vendor/limen/capabilities/adapters/index.js";
import { textusDocumentAdapter } from "./tree-adapter.js";

const startup = document.getElementById("tx-startup");
const setStartup = (state) => startup?.setAttribute("data-forma-state", state);
const slow = setTimeout(() => setStartup("slow"), 6000);

const fail = (reason) => {
  clearTimeout(slow);
  setStartup("failed");
  const detail = document.getElementById("tx-startup-reason");
  if (detail) detail.textContent = `${reason} Nothing was changed. Reload the page to try again.`;
};

const transport = new DotnetWasmTransport({
  loadRuntime: () => import("./_framework/dotnet.js"),
  exportPath: ["TextusWasm", "Dispatch"],
});

// Bridge errors only: never request URLs, bodies or document content, so a
// protected report cannot leak into a log.
const diagnostics = {
  report: (event) => {
    if (event?.kind === "BridgeError") console.error(`[textus] ${event.phase}: ${event.detail}`);
  },
};

try {
  if (typeof WebAssembly !== "object") throw new Error("This browser does not support WebAssembly.");
  const kernel = new BrowserKernel(transport, document, diagnostics, {
    capabilities: [adaptersCapability({ adapters: [textusDocumentAdapter] })],
    requireHandshake: true,
  });
  await kernel.start();
  clearTimeout(slow);
  if (kernel.status !== "running") fail(`The reader stopped (${kernel.status}).`);
} catch (error) {
  console.error(error);
  fail(error instanceof Error ? error.message : "The reader could not start.");
}
