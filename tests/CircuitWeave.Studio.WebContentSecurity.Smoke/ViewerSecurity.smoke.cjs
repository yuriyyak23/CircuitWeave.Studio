// Isolated Node.js regression harness for bundled viewer.js.
// Mock DOMParser deliberately tests policy/clearing, NOT Chromium/WebView2 behavior.
"use strict";
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");

const viewerPath = path.resolve(__dirname,
  "../../src/CircuitWeave.Studio.WebContentSecurity/Assets/viewer.js");
const viewer = fs.readFileSync(viewerPath, "utf8");
const svgNs = "http://www.w3.org/2000/svg";
const xmlnsNs = "http://www.w3.org/2000/xmlns/";
const xlinkNs = "http://www.w3.org/1999/xlink";

class FakeElement {
  constructor(localName, properties = {}, childNodes = [], namespaceURI = svgNs) {
    this.nodeType = 1;
    this.namespaceURI = namespaceURI;
    this.localName = localName;
    this.attributes = Object.entries(properties).map(([name, value]) => ({
      name, value: String(value),
      namespaceURI: name === "xmlns" ? xmlnsNs :
        name.startsWith("xlink:") ? xlinkNs : null
    }));
    this.childNodes = childNodes;
  }
  getAttribute(name) {
    return this.attributes.find(attr => attr.name === name)?.value ?? null;
  }
  closest(selector) {
    return selector === "g.node[id]" && this.localName === "g" &&
      this.getAttribute("id") && this.getAttribute("class")?.split(/\s+/).includes("node")
        ? this : null;
  }
}
const txt = nodeValue => ({ nodeType: 3, nodeValue, childNodes: [] });
const svg = (...children) => new FakeElement("svg", { xmlns: svgNs }, children);
const doc = (root, properties = {}) => ({
  documentElement: root,
  doctype: properties.doctype ?? null,
  getElementsByTagName: name => name === "parsererror" && properties.parsererror ? [{}] : []
});
const validNode = new FakeElement("g", { id: "alu_0", class: "node" },
  [new FakeElement("title", {}, [txt("ALU")]), new FakeElement("rect", {
    width: "40", height: "20", fill: "white"
  })]);
const good = doc(svg(validNode));
const fixtures = new Map([["<svg id=\"good\"/>", good]]);
const state = { received: [], visible: [], imports: 0, clears: 0, parses: 0 };
let incoming = null;
let clicked = null;
const canvas = {
  replaceChildren(...children) {
    state.visible = children;
    if (!children.length) state.clears++;
  },
  addEventListener(name, fn) {
    if (name === "click") clicked = fn;
  },
  contains(node) {
    const pending = [...state.visible];
    while (pending.length) {
      const current = pending.pop();
      if (current === node) return true;
      pending.push(...(current.childNodes || []));
    }
    return false;
  }
};
const sandbox = {
  document: {
    getElementById: id => id === "canvas" ? canvas : null,
    importNode: root => { state.imports++; return root; }
  },
  window: { chrome: { webview: {
    addEventListener(name, fn) {
      if (name === "message") incoming = fn;
    },
    postMessage: message => state.received.push(message)
  } } },
  DOMParser: class {
    parseFromString(input, mimeType) {
      state.parses++;
      assert.equal(mimeType, "image/svg+xml");
      assert.ok(fixtures.has(input), "fixture parser has the requested input");
      return fixtures.get(input);
    }
  },
  Element: FakeElement
};
vm.runInNewContext(viewer, sandbox, { filename: viewerPath, timeout: 1000 });
assert.equal(typeof incoming, "function");
assert.equal(typeof clicked, "function");
const packet = value => ({
  schemaVersion: "cwstudio.webview-message/v1",
  type: "renderSvg",
  svg: value
});
let assertions = 0;
function checkInvalid(label, invalidRoot, properties = {}) {
  const key = "<svg id=\"case_" + assertions++ + "\"/>";
  fixtures.set(key, doc(invalidRoot, properties));
  const before = state.imports;
  incoming({ data: packet(key) });
  assert.equal(state.imports, before, label + ": must not import");
  assert.equal(state.visible.length, 0, label + ": must clear stale graph");
}

incoming({ data: packet("<svg id=\"good\"/>") });
assert.equal(state.imports, 1, "safe SVG imported");
assert.equal(state.visible[0], good.documentElement, "safe SVG shown");
clicked({ target: validNode });
assert.equal(state.received.length, 1, "valid graph selection posted");
assert.equal(state.received[0].graphNodeId, "alu_0");
assert.equal(state.received[0].schemaVersion, "cwstudio.webview-message/v1");

// Root-only checks would import these malicious descendants. They must fail closed.
for (const element of ["script", "foreignObject", "image", "use", "a", "animate",
                       "style", "iframe", "filter"]) {
  checkInvalid("element:" + element, svg(new FakeElement(element)));
}
checkInvalid("onload attribute", svg(new FakeElement("g", { onload: "alert(1)" })));
checkInvalid("style attribute", svg(new FakeElement("rect", { style: "fill:red" })));
checkInvalid("remote href", svg(new FakeElement("g", { href: "https://evil.invalid" })));
checkInvalid("internal xlink href", svg(new FakeElement("g", { "xlink:href": "#foo" })));
checkInvalid("CSS url", svg(new FakeElement("rect", { fill: "url(https://evil.invalid/x)" })));
checkInvalid("data URL", svg(new FakeElement("rect", { fill: "data:text/html,x" })));
checkInvalid("unknown namespace", svg(new FakeElement("g", {}, [], "http://evil.invalid")));
checkInvalid("duplicate id", svg(
  new FakeElement("g", { id: "same" }), new FakeElement("g", { id: "same" })));
checkInvalid("oversized attribute", svg(new FakeElement("path", { d: "M".repeat(16385) })));
checkInvalid("text in group", svg(new FakeElement("g", {}, [txt("arbitrary text")])));
checkInvalid("oversized text", svg(new FakeElement("text", {}, [txt("x".repeat(131073))])));
checkInvalid("unsupported root", new FakeElement("html", {}, [], "http://www.w3.org/1999/xhtml"));
checkInvalid("DTD", svg(), { doctype: { name: "svg" } });
checkInvalid("parse error", svg(), { parsererror: true });
let nested = new FakeElement("g");
for (let index = 0; index < 40; index++) nested = new FakeElement("g", {}, [nested]);
checkInvalid("depth budget", svg(nested));
checkInvalid("node budget", svg(...Array.from({ length: 12001 }, () => new FakeElement("g"))));

let beforeParse = state.parses;
incoming({ data: packet("<!DOCTYPE svg><svg/>") });
assert.equal(state.parses, beforeParse, "DTD rejected before XML parsing");
assert.equal(state.visible.length, 0);
beforeParse = state.parses;
incoming({ data: packet("<svg xmlns=\"x\"><!ENTITY x></svg>") });
assert.equal(state.parses, beforeParse, "entity declaration rejected before parsing");
incoming({ data: {
  schemaVersion: "untrusted/v1", type: "renderSvg", svg: "<svg id=\"good\"/>"
} });
assert.equal(state.visible.length, 0, "wrong schema clears old content");
incoming({ data: packet("x".repeat(1048577)) });
assert.equal(state.visible.length, 0, "oversized message clears old content");

// A valid render after a blocked one must still work.
incoming({ data: packet("<svg id=\"good\"/>") });
assert.equal(state.imports, 2);
assert.equal(state.visible[0], good.documentElement);
console.log("S16 viewer mock-DOM security PASS: " +
  assertions + " hostile subtree fixtures; clearing, selected-node message, budgets and recovery.");
