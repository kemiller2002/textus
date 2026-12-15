// Textus semantic-tree adapter (Limen governed adapter "textus.document" v1).
//
// Mechanism only. The F# engine decides every element, attribute and word;
// this adapter materializes that JSON tree with createElement, textContent and
// setAttribute (never innerHTML), keeps the DOM in step with a positional
// diff so focus, selection and scroll survive updates, and reports activations
// back as adapter events. It holds no application state and makes no
// decisions: it re-checks the allowlist only as defence in depth.
//
// Tree format: an element is [tag, {attributes}, ...children]; a string is text.

import { defineAdapter } from "./vendor/limen/capabilities/adapters/index.js";

const TAGS = new Set([
  "a", "abbr", "article", "aside", "b", "blockquote", "br", "button", "caption", "cite", "code", "col", "colgroup",
  "dd", "del", "details", "dfn", "div", "dl", "dt", "em", "fieldset", "figcaption", "figure", "footer", "form",
  "h1", "h2", "h3", "h4", "h5", "h6", "header", "hr", "i", "img", "input", "kbd", "label", "legend", "li", "main",
  "mark", "nav", "ol", "optgroup", "option", "output", "p", "pre", "progress", "q", "s", "samp", "section", "select", "small",
  "span", "strong", "sub", "summary", "sup", "table", "tbody", "td", "textarea", "tfoot", "th", "thead", "time", "tr", "u", "ul",
  "ef-print-document", "ef-print-title-page", "ef-print-section", "ef-print-header", "ef-print-footer",
  "ef-print-page-number", "ef-print-toc", "ef-print-figure", "ef-print-table", "ef-print-code", "ef-print-callout",
  "ef-print-note", "ef-print-keep", "ef-print-break", "ef-print-back-page",
]);

const ATTRIBUTES = new Set([
  "id", "class", "href", "src", "alt", "title", "lang", "dir", "role", "tabindex", "hidden", "colspan", "rowspan",
  "scope", "headers", "start", "reversed", "type", "name", "value", "checked", "disabled", "readonly", "required",
  "placeholder", "for", "open", "datetime", "width", "height", "loading", "decoding", "rel", "target", "download",
  "autocomplete", "inputmode", "spellcheck", "selected", "multiple", "min", "max", "step", "pattern", "maxlength",
  "slot", "format", "break-before", "break-after", "level", "kind", "label", "align", "referrerpolicy", "novalidate",
  "media", "abbr", "cite", "aria-current",
]);

const allowedAttribute = (name) =>
  ATTRIBUTES.has(name) || name.startsWith("aria-") || name.startsWith("data-");

const safeUrl = (value) => {
  const url = value.trim();
  if (url === "" || url.startsWith("#")) return true;
  const scheme = /^([a-z][a-z0-9+.-]*):/i.exec(url);
  if (scheme === null) return true; // relative to the shell or the source
  return ["http", "https", "mailto"].includes(scheme[1].toLowerCase());
};

// An image held in memory by the engine: a raster image as base64 and
// nothing else. Accepted for an image's source only, never for a link.
const IMAGE_DATA = /^data:image\/(png|jpeg|gif|webp|avif);base64,[A-Za-z0-9+/]+={0,2}$/;

const safeAttribute = (name, value) =>
  (name !== "href" && name !== "src") || safeUrl(value) || (name === "src" && IMAGE_DATA.test(value));

const safeAttributes = (attributes) =>
  Object.entries(attributes ?? {}).filter(([name, value]) =>
    typeof value === "string" && allowedAttribute(name) && safeAttribute(name, value));

const isElement = (node) => Array.isArray(node) && typeof node[0] === "string";

// --- runtime theme ------------------------------------------------------------
// token-hygiene: governed-theme-capability begin
//
// The one place appearance is written from script (TXT-111). The engine has
// already validated the theme as data: [token, value, medium] triples from
// an approved theme source. This capability can do exactly one thing with
// them: set custom properties, by name, on the document root and the report
// root, in one constructed stylesheet. It cannot add a selector, a rule, an
// import or a URL. setProperty takes one declaration value and discards
// anything that is not one, so a value cannot close the rule and start
// another. Token names are checked again here as defence in depth. The
// stylesheet is rebuilt whole in one synchronous step, so a theme is never
// half applied, and a report without a theme empties it.
const THEME_TOKEN = /^--(forma|ef-print|tx)-[a-z0-9-]+$/;
const THEME_MEDIA = ["all", "screen", "print"];

const themeSheet = (() => {
  try {
    const sheet = new CSSStyleSheet();
    document.adoptedStyleSheets = [...document.adoptedStyleSheets, sheet];
    return sheet;
  } catch {
    return null; // no constructable stylesheets: built-in styling stays
  }
})();

const themeTriples = (encoded) => {
  try {
    const parsed = JSON.parse(encoded);
    return Array.isArray(parsed)
      ? parsed.filter((triple) => Array.isArray(triple) && triple.length === 3 && triple.every((part) => typeof part === "string") && THEME_TOKEN.test(triple[0]) && THEME_MEDIA.includes(triple[2]))
      : [];
  } catch {
    return [];
  }
};

let appliedTheme = "";

const applyTheme = (encoded) => {
  const next = typeof encoded === "string" ? encoded : "";
  if (themeSheet === null || next === appliedTheme) return;
  const triples = next === "" ? [] : themeTriples(next);
  while (themeSheet.cssRules.length > 0) themeSheet.deleteRule(0);
  for (const medium of THEME_MEDIA) {
    const own = triples.filter((triple) => triple[2] === medium);
    if (own.length === 0) continue;
    const index = themeSheet.insertRule(medium === "all" ? ":root, .tx-app {}" : `@media ${medium} { :root, .tx-app {} }`, themeSheet.cssRules.length);
    const rule = medium === "all" ? themeSheet.cssRules[index] : themeSheet.cssRules[index].cssRules[0];
    for (const [name, value] of own) rule.style.setProperty(name, value);
  }
  appliedTheme = next;
  document.documentElement.toggleAttribute("data-tx-themed", triples.length > 0);
};

// The footer line of a printed report (TXT-130). The engine gives the line
// as plain text; it is written here as one CSS string in one custom
// property, which the print stylesheet places at the foot of each page after
// the cover. Every character that is not a letter, digit or space is written
// as a CSS escape, so the line cannot end the string or add a declaration.
const FOOTER_TOKEN = "--tx-print-running-footer";
const FOOTER_MAX = 200;

const cssString = (line) =>
  `"${Array.from(line, (char) => (/[A-Za-z0-9 ]/.test(char) ? char : `\\${char.codePointAt(0).toString(16)} `)).join("")}"`;

const footerSheet = (() => {
  try {
    const sheet = new CSSStyleSheet();
    document.adoptedStyleSheets = [...document.adoptedStyleSheets, sheet];
    return sheet;
  } catch {
    return null; // no constructable stylesheets: no footer line is printed
  }
})();

let appliedFooter = "";

const applyRunningFooter = (line) => {
  const next = typeof line === "string" ? line.slice(0, FOOTER_MAX) : "";
  if (footerSheet === null || next === appliedFooter) return;
  while (footerSheet.cssRules.length > 0) footerSheet.deleteRule(0);
  if (next !== "") {
    const index = footerSheet.insertRule(":root {}", 0);
    footerSheet.cssRules[index].style.setProperty(FOOTER_TOKEN, cssString(next));
  }
  appliedFooter = next;
};
// token-hygiene: governed-theme-capability end

// --- creation ---------------------------------------------------------------

const create = (node) => {
  if (!isElement(node)) return document.createTextNode(typeof node === "string" ? node : "");
  const [tag, attributes, ...children] = node;
  if (!TAGS.has(tag)) return document.createTextNode("");
  const element = document.createElement(tag);
  for (const [name, value] of safeAttributes(attributes)) element.setAttribute(name, value);
  syncProperties(element, attributes ?? {});
  for (const child of children) element.appendChild(create(child));
  return element;
};

// Form-control state is a property, not an attribute; keep them aligned so a
// projected value or checked state is what the reader sees.
const syncProperties = (element, attributes) => {
  if (element instanceof HTMLInputElement) {
    if (element.type === "checkbox" || element.type === "radio") element.checked = "checked" in attributes;
  }
  if (element instanceof HTMLDetailsElement && "open" in attributes) element.open = true;
};

// --- diff -------------------------------------------------------------------

const sameKind = (dom, node) =>
  isElement(node)
    ? dom.nodeType === Node.ELEMENT_NODE && dom.localName === node[0]
    : dom.nodeType === Node.TEXT_NODE;

const COLLAPSE_KEY = "data-tx-collapse-key";

const patchAttributes = (element, attributes) => {
  const next = new Map(safeAttributes(attributes));
  for (const { name } of Array.from(element.attributes)) {
    // A disclosure the reader opened stays open: that state is theirs.
    if ((name === "open" || name === RAIL_OPENED) && element instanceof HTMLDetailsElement) continue;
    if (!next.has(name)) element.removeAttribute(name);
  }
  for (const [name, value] of next) {
    if (element.getAttribute(name) !== value) {
      // A disclosure keyed to the route closes when the route changes: a menu
      // that has taken the reader somewhere gets out of the way.
      if (name === COLLAPSE_KEY && element instanceof HTMLDetailsElement && element.hasAttribute(name)) element.open = false;
      element.setAttribute(name, value);
      // Only a changed projected value overwrites what the reader is typing.
      if (name === "value" && "value" in element && element !== document.activeElement) element.value = value;
    }
  }
  if (element instanceof HTMLInputElement && (element.type === "checkbox" || element.type === "radio")) {
    element.checked = next.has("checked");
  }
  // Disclosure state belongs to the reader once rendered, unless the
  // projection changes it explicitly.
};

const patch = (parent, children) => {
  const existing = Array.from(parent.childNodes);
  children.forEach((node, index) => {
    const dom = existing[index];
    if (dom === undefined) {
      parent.appendChild(create(node));
    } else if (!sameKind(dom, node)) {
      parent.replaceChild(create(node), dom);
    } else if (isElement(node)) {
      if (!TAGS.has(node[0])) return;
      patchAttributes(dom, node[1]);
      patch(dom, node.slice(2));
    } else if (dom.textContent !== node) {
      dom.textContent = node;
    }
  });
  for (const extra of existing.slice(children.length)) parent.removeChild(extra);
};

// --- events -----------------------------------------------------------------

const formFields = (form) =>
  Object.fromEntries(
    Array.from(new FormData(form).entries()).filter(([, value]) => typeof value === "string"));

const payload = (element, extra) => ({ key: element.getAttribute("data-tx-key") ?? "", ...extra });

const wire = (slot, emit) => {
  const onClick = (event) => {
    const target = event.target instanceof Element ? event.target.closest("[data-tx-event]") : null;
    if (target === null || !slot.contains(target)) return;
    if (target instanceof HTMLButtonElement && target.type !== "submit") {
      event.preventDefault();
      emit(target.getAttribute("data-tx-event"), payload(target, {}));
    }
  };
  const onSubmit = (event) => {
    const form = event.target;
    if (!(form instanceof HTMLFormElement) || !form.hasAttribute("data-tx-event")) return;
    event.preventDefault();
    emit(form.getAttribute("data-tx-event"), payload(form, { fields: formFields(form) }));
  };
  const onChange = (event) => {
    const control = event.target;
    if (!(control instanceof HTMLInputElement || control instanceof HTMLSelectElement || control instanceof HTMLTextAreaElement)) return;
    if (!control.hasAttribute("data-tx-event")) return;
    const value = control instanceof HTMLInputElement && control.type === "checkbox" ? String(control.checked) : control.value;
    emit(control.getAttribute("data-tx-event"), payload(control, { value }));
  };
  slot.addEventListener("click", onClick);
  slot.addEventListener("submit", onSubmit);
  slot.addEventListener("change", onChange);
  return () => {
    slot.removeEventListener("click", onClick);
    slot.removeEventListener("submit", onSubmit);
    slot.removeEventListener("change", onChange);
  };
};

// --- reveal, title and print (projected, applied after the DOM settles) -------

// Returns whether the target exists yet; content that is still loading is
// revealed on a later update.
const reveal = (slot, target) => {
  const element = document.getElementById(target);
  if (element === null || !slot.contains(element)) return false;
  element.scrollIntoView({ block: "start" });
  if (!element.hasAttribute("tabindex") && !/^(A|BUTTON|INPUT|SELECT|TEXTAREA|SUMMARY)$/.test(element.tagName)) {
    element.setAttribute("tabindex", "-1");
  }
  element.focus({ preventScroll: true });
  return true;
};

// --- rails -------------------------------------------------------------------

// Contents, outline and the header's navigation are disclosures. Where the layout presents one as an
// always-shown rail it hides the disclosure's summary; the disclosure is then
// really opened, so its content is visible to the browser and to assistive
// technology and not merely painted. When the layout returns to a collapsed
// disclosure, one that was opened here (and not by the reader) closes again.
const RAIL_OPENED = "data-tx-rail-open";

const syncRails = (root) => {
  root.querySelectorAll(`details[data-tx-disclosure], details[${COLLAPSE_KEY}]`).forEach((details) => {
    const summary = details.querySelector(":scope > summary");
    if (summary === null) return;
    const isRail = getComputedStyle(summary).display === "none";
    if (isRail && !details.open) {
      details.open = true;
      details.setAttribute(RAIL_OPENED, "");
    } else if (!isRail && details.hasAttribute(RAIL_OPENED)) {
      details.open = false;
      details.removeAttribute(RAIL_OPENED);
    }
  });
};

export const textusDocumentAdapter = defineAdapter({
  id: "textus.document",
  version: 1,
  mount: ({ slot, emit }, initial) => {
    let lastReveal = 0;
    let pendingReveal = null;
    let lastPrint = 0;
    let first = true;
    const unwire = wire(slot, emit);
    const onResize = () => syncRails(slot);
    window.addEventListener("resize", onResize);

    const render = (props) => {
      if (typeof props !== "object" || props === null || !isElement(props.tree)) return;
      if (first) {
        // Replace the startup placeholder in one step.
        slot.replaceChildren(create(props.tree));
        first = false;
      } else {
        patch(slot, [props.tree]);
      }
      if (typeof props.title === "string" && document.title !== props.title) document.title = props.title;
      const brand = props.tree[1]?.["data-forma-brand"];
      if (typeof brand === "string") document.documentElement.setAttribute("data-forma-brand", brand);
      else document.documentElement.removeAttribute("data-forma-brand");
      applyTheme(props.tree[1]?.["data-tx-theme"]);
      applyRunningFooter(props.tree[1]?.["data-tx-print-footer"]);
      syncRails(slot);
      if (props.reveal && typeof props.reveal.seq === "number" && props.reveal.seq !== lastReveal) {
        lastReveal = props.reveal.seq;
        pendingReveal = props.reveal.id;
      }
      if (pendingReveal !== null) {
        const target = pendingReveal;
        requestAnimationFrame(() => { if (pendingReveal === target && reveal(slot, target)) pendingReveal = null; });
      }
      // A print request is a counter the engine increments; only an increase
      // after mount opens the browser's print dialog.
      if (typeof props.print === "number" && props.print > lastPrint) {
        lastPrint = props.print;
        requestAnimationFrame(() => requestAnimationFrame(() => window.print()));
      }
    };

    // The print counter at mount is history, not a request.
    lastPrint = typeof initial?.print === "number" ? initial.print : 0;
    render(initial);

    return {
      update: render,
      unmount: () => {
        unwire();
        window.removeEventListener("resize", onResize);
        slot.replaceChildren();
      },
    };
  },
});
