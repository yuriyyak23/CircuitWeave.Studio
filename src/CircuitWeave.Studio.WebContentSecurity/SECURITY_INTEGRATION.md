# S16 WebContentSecurity — isolated adapter, not activated

- Portable net11.0 assembly; no WinUI, Reactor or WebView2 dependency.
- Entry document: exact https://cwstudio-assets.example/index.html. Only
  index.html, viewer.js and viewer.css are allowed same-origin resource URLs.
- Assets are embedded in this DLL; integrator must deploy byte-for-byte trusted
  packaged copies under a private, immutable, non-reparse-point directory and set
  WebView2 virtual-host mapping (DenyCors or equivalent least privilege).
  Never map a user workspace, netlist, temp output, symlink or project folder.
- Block NavigationStarting for all URLs except EntryUrl. Block all external
  WebResourceRequested requests, including redirects; reject downloads, popups,
  permission requests, new windows and arbitrary process launches. Apply the CSP
  as a response header when available (the bundled HTML includes a meta policy).
  Disable WebView2 host objects, devtools, default context menus, and unrestricted
  web messaging. Audit WebView2 Runtime behavior and offline operation on Windows.
- Call SvgSanitizer.TrySanitize with cancellation. Reject failures; only pass
  SanitizedSvg to CreateRenderMessage and WebView2.PostWebMessageAsJson.
  Never NavigateToString arbitrary HTML or set untrusted raw innerHTML.
- For WebMessageReceived, pass the event's actual Source document URL and its
  WebMessageAsJson to TryValidateSelection, with the matching SanitizedSvg.
  Do not accept claimed origins or graphNodeIds not present in the parsed graph.
- SVG allowlist intentionally excludes scripts, event attributes, a/use/image,
  foreignObject, animation, href, CSS/style, filters, fonts from external URLs,
  and URL-valued paint references. Some Graphviz/netlistsvg output will be
  blocked until a separately reviewed versioned profile is approved.
- Bounded UTF-8 size, node/depth, attribute/text size, time and cancellation are
  defense-in-depth. Wall-time is checked between XML reads, not a preemptive
  process sandbox. No guarantee against untrusted WebView2 renderer defects.
- Integration tracking: I02 (graph canvas/WebView2), I03 (RTL/netlist viewer).
  No StudioWorkbench/DI modification in this PR. No proof of Golden↔RTL correctness.

## Post-merge security review / runtime gates

- Exposed graph-node-ID collection is a FrozenSet snapshot, not a mutable HashSet facade.
- The validator checks every received ID against the active sanitized document.
- The encoded OUTPUT is limited after XML reserialization; CDATA ampersand escaping
  can enlarge output. Grossly oversized inputs are rejected before a full UTF-8 scan.
- Bundled viewer.js now validates a constrained SVG DOM tree, rejecting foreign
  namespaces, executable/navigation elements, unknown attributes, external
  URI/CSS-valued attributes, duplicate IDs, deep/oversized content, and clears
  stale render state before processing each host message.
- Browser checks are defense in depth: never bypass the .NET sanitizer.
- The Node.js test uses a MOCK DOMParser, not Chromium/WebView2. It verifies
  bundled JS policy branches, reject/clear behavior and message emission.
- Still blocked: WebView2 virtual-host mapping and package asset provenance,
  off-origin resource/navigation interception (redirects/popups/downloads),
  permission denial, offline WebView2 runtime testing and UI wiring under I02/I03.
  These standalone smoke tests do not qualify desktop security, P5/P9 or RTL proof.
