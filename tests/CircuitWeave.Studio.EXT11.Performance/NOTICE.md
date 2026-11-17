# EXT11 source-only NOTICE

SPDX-License-Identifier: GPL-3.0-only

This benchmark runner contains no vendored Graphviz, wellen, ELK.js, native binaries, JavaScript bundles or additional NuGet packages. It links only to existing CircuitWeave-Studio projects and the .NET 11 SDK/runtime provisioned by the host. The repository carries GPL version 3 LICENSE.

External candidates, **not bundled and not automatically executed**, have upstream licenses:
- wellen (https://github.com/ekiwi/wellen): BSD-3-Clause. Attribution and disclaimer retention required on binary distribution.
- Graphviz (https://graphviz.org/license/): EPL-2.0.
- ELK.js (https://github.com/kieler/elkjs): EPL-2.0 OR GPL-3.0-or-later. License choice and NOTICE obligations must be reviewed for a distributable bundle.

The source-only SPDX inventory in sbom.spdx.json is deliberately not a complete compiled artifact or dependency closure. Do not treat it as a cleared shipping SBOM.
