// Boundary mechanics for /search/ — the only site-authored JavaScript.
//
// Limen's kernel owns the DOM and browser effects. The F# engine, compiled to
// .NET WebAssembly, owns every search decision: state, transitions, the index
// request, the address bar and the projected view. This file only loads the
// .NET runtime, moves one serialized Limen message across the boundary, and
// reports whether that runtime could start. It contains no application state.
import { BrowserKernel } from "./limen/kernel/browser-kernel.js";
import { decodeEngineToBrowserMessage } from "./limen/generated/core.codec.js";

const frameworkUrl = new URL("./wasm/_framework/dotnet.js", import.meta.url).href;

const isObject = (value) => typeof value === "object" && value !== null;
const hasFunction = (value, name) => isObject(value) && typeof value[name] === "function";

class WasmSearchTransport {
  #dispatch = null;

  async start() {
    const module = await import(frameworkUrl);
    const builder = isObject(module) ? module.dotnet : undefined;
    if (!hasFunction(builder, "create")) {
      throw new Error("dotnet.js did not export a .NET runtime builder.");
    }
    const runtime = await builder.withDiagnosticTracing(false).create();
    const exports = await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName);
    const container = isObject(exports) ? exports.KevinMillerSiteWasm : undefined;
    if (!hasFunction(container, "Dispatch")) {
      throw new Error("KevinMillerSiteWasm.Dispatch was not exported by the WebAssembly engine.");
    }
    this.#dispatch = (json) => String(container.Dispatch(json));
  }

  async dispatch(message) {
    if (this.#dispatch === null) {
      throw new Error("dispatch() called before start().");
    }
    // What comes back is untrusted until Limen's generated decoder accepts it.
    const decoded = decodeEngineToBrowserMessage(JSON.parse(this.#dispatch(JSON.stringify(message))));
    if (!decoded.ok) {
      throw new Error(`The F# engine answered outside the Limen contract at ${decoded.error.path}.`);
    }
    return decoded.value;
  }
}

const diagnostics = {
  report(event) {
    if (event.kind === "BridgeError") console.error(`[limen:${event.phase}]`, event.detail);
  },
};

// Runtime readiness, not application state: until the engine answers there is
// nothing to respond to input, so the controls ship inert.
const surface = document.querySelector("[data-requires-engine]");
const runtimeStatus = document.querySelector("[data-engine-runtime]");
const runtimeMessage = document.querySelector("[data-engine-runtime-message]");

const markRuntime = (state, message) => {
  document.documentElement.dataset.searchRuntime = state;
  if (surface !== null) {
    surface.setAttribute("aria-busy", "false");
    if (state === "running") surface.removeAttribute("inert");
  }
  if (runtimeStatus !== null && runtimeMessage !== null) {
    runtimeStatus.hidden = message === undefined;
    runtimeMessage.textContent = message ?? "";
  }
};

const kernel = new BrowserKernel(new WasmSearchTransport(), document, diagnostics, { requireHandshake: true });
await kernel.start();

if (kernel.status === "running") {
  markRuntime("running");
} else {
  markRuntime(
    "unavailable",
    "Search could not start in this browser. Every article is listed in the writing archive.",
  );
}
