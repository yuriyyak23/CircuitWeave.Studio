"use strict";
// Viewer-internal defense in depth: the host must still send only a SanitizedSvg
// via WebContentIsolationPolicy.CreateRenderMessage, from the pinned static origin.
const canvas = document.getElementById("canvas");
const schema = "cwstudio.webview-message/v1";
const svgNs = "http://www.w3.org/2000/svg";
const xmlnsNs = "http://www.w3.org/2000/xmlns/";
const allowedElements = new Set([
  "svg", "g", "path", "rect", "circle", "ellipse", "line",
  "polyline", "polygon", "text", "tspan", "title", "desc"
]);
const allowedAttributes = new Set([
  "id", "class", "transform", "viewBox", "width", "height", "x", "y",
  "x1", "x2", "y1", "y2", "cx", "cy", "rx", "ry", "r",
  "d", "points", "fill", "stroke", "stroke-width", "stroke-dasharray",
  "stroke-linecap", "stroke-linejoin", "stroke-miterlimit",
  "opacity", "fill-opacity", "stroke-opacity", "fill-rule",
  "font-family", "font-size", "font-weight", "font-style", "text-anchor",
  "preserveAspectRatio"
]);
const nodeIdPattern = /^[A-Za-z_][A-Za-z0-9_.:-]{0,127}$/;
const classPattern = /^[A-Za-z_][A-Za-z0-9_-]{0,63}(?:\s+[A-Za-z_][A-Za-z0-9_-]{0,63})*$/;
const forbiddenValue = /(?:url\s*\(|@import|javascript\s*:|data\s*:|file\s*:|https?\s*:)/i;
const textElements = new Set(["text", "tspan", "title", "desc"]);

// Never import an arbitrary parsed XML subtree just because its root is <svg>.
// Reject all executable, navigable, and unsupported descendants and attributes.
function validateSvgTree(root, parsed) {
  if (!root || root.namespaceURI !== svgNs || root.localName !== "svg" ||
      parsed.doctype || parsed.getElementsByTagName("parsererror").length !== 0) return false;
  const seenIds = new Set();
  const pending = [{ node: root, depth: 1, parent: "" }];
  let nodes = 0;
  let textChars = 0;
  while (pending.length) {
    const { node, depth, parent } = pending.pop();
    if (++nodes > 12000 || depth > 32) return false;
    if (node.nodeType === 3) {
      textChars += node.nodeValue.length;
      if (textChars > 131072 ||
          (!textElements.has(parent) && node.nodeValue.trim() !== "")) return false;
      continue;
    }
    if (node.nodeType !== 1 || node.namespaceURI !== svgNs ||
        !allowedElements.has(node.localName) || node.attributes.length > 32) return false;
    const element = node.localName;
    for (const attr of node.attributes) {
      if (++nodes > 12000 || attr.value.length > 16384) return false;
      if (attr.namespaceURI === xmlnsNs &&
          attr.name === "xmlns" && node === root && attr.value === svgNs) continue;
      if (attr.namespaceURI || !allowedAttributes.has(attr.name) ||
          forbiddenValue.test(attr.value)) return false;
      if (attr.name === "id") {
        if (!nodeIdPattern.test(attr.value) || seenIds.has(attr.value)) return false;
        seenIds.add(attr.value);
      }
      if (attr.name === "class" && !classPattern.test(attr.value)) return false;
    }
    for (let i = node.childNodes.length - 1; i >= 0; i--) {
      pending.push({ node: node.childNodes[i], depth: depth + 1, parent: element });
    }
  }
  return true;
}

if (window.chrome && window.chrome.webview) {
  window.chrome.webview.addEventListener("message", function (event) {
    // A rejected render must not leave a stale, apparently current graph visible.
    canvas.replaceChildren();
    const packet = event.data;
    if (!packet || typeof packet !== "object" || Array.isArray(packet) ||
        Object.keys(packet).length !== 3 ||
        packet.schemaVersion !== schema || packet.type !== "renderSvg" ||
        typeof packet.svg !== "string" || packet.svg.length > 1048576 ||
        !packet.svg.startsWith("<svg") ||
        /<!|<\?/.test(packet.svg)) return;
    try {
      const parsed = new DOMParser().parseFromString(packet.svg, "image/svg+xml");
      if (!validateSvgTree(parsed.documentElement, parsed)) return;
      canvas.replaceChildren(document.importNode(parsed.documentElement, true));
    } catch (_) {
      // Fail closed. The canvas was already cleared.
    }
  });
}
canvas.addEventListener("click", function (event) {
  const node = event.target instanceof Element ? event.target.closest("g.node[id]") : null;
  if (!node || !canvas.contains(node)) return;
  const graphNodeId = node.getAttribute("id");
  if (!graphNodeId || !nodeIdPattern.test(graphNodeId)) return;
  if (window.chrome && window.chrome.webview)
    window.chrome.webview.postMessage({
      schemaVersion: schema, type: "graphNodeSelected", graphNodeId: graphNodeId
    });
});
