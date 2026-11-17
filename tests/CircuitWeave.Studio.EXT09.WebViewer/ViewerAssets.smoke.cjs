// SPDX-License-Identifier: GPL-3.0-only
// Extract the actual first-party C# raw-string JS, not a second test-only copy.
"use strict";
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");

const source = fs.readFileSync(path.resolve(__dirname,
  "../../src/CircuitWeave.Studio.WebContentSecurity/External/OfflineHost/OfflineViewerAssets.cs"), "utf8");
const match = source.match(/private const string JavaScript = """\s*([\s\S]*?)\s*""";/);
assert.ok(match, "embedded immutable JavaScript literal present");
const script = match[1];
new vm.Script(script, { filename: "embedded-viewer.js" });
for (const forbidden of [/\beval\s*\(/, /\bfetch\s*\(/, /\bXMLHttpRequest\b/,
                        /\bWebSocket\b/, /\binnerHTML\b/, /\bFunction\s*\(/,
                        /document\.write\s*\(/]) {
  assert.doesNotMatch(script, forbidden, "no dynamic HTML/network code");
}
assert.match(source, /connect-src 'none'/);
assert.doesNotMatch(source, /unsafe-inline|unsafe-eval/);

const received = [];
let click;
class MockElement {
  constructor(selected) { this.selected = selected; }
  closest(name) { assert.equal(name, "g.node[id]"); return this.selected ? this : null; }
  getAttribute(name) { assert.equal(name, "id"); return "alu_0"; }
}
const root = {
  dataset: {
    snapshotDigest: "a".repeat(64), artifactDigest: "b".repeat(64),
    assetDigest: "c".repeat(64), sessionId: "f".repeat(32)
  },
  addEventListener(name, fn) { assert.equal(name, "click"); click = fn; },
  contains(element) { return element.selected === true; }
};
const context = {
  Element: MockElement,
  chrome: { webview: { postMessage: value => received.push(value) } },
  document: { getElementById: id => id === "viewer" ? root : null }
};
vm.runInNewContext(script, context, { timeout: 1000 });
assert.equal(typeof click, "function");
click({ target: new MockElement(false) });
assert.equal(received.length, 0, "unselectable element never posts");
click({ target: new MockElement(true) });
assert.equal(received.length, 1);
assert.deepEqual(Object.keys(received[0]).sort(), [
  "schemaVersion", "viewerId", "snapshotDigest", "artifactDigest",
  "assetDigest", "sessionId", "elementId"
].sort(), "no unbounded / unknown fields");
assert.equal(received[0].elementId, "alu_0");
assert.equal(received[0].schemaVersion, "cwstudio.offline-selection/v1");
assert.equal(received[0].sessionId, "f".repeat(32));
console.log("EXT09 first-party JS static/mock tests PASS (not real Chromium)");
