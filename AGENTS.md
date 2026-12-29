# Repository instructions

## Read first

Read `core/AGENTS.md` before you change native code, bridge code or tests.
Read `core/UPGRADING.md` before you change the core version or its API.

## Layout

- `core/` contains the upstream GeoSharPlus core. Do not edit it here.
- `gsp.lock` records the core version and file hashes. Do not edit it by hand.
- `native/` contains this plug-in's C++ functions and CMake files.
- `BeingAliveLanguage/` contains the Grasshopper plug-in project and C# code.
- `tests/` contains native tests, case files and the Rhino smoke test (`rhino_smoke.py`). `rhino_similarity.py` is a part of that test.
- `tests/compat/` contains Grasshopper files that earlier versions saved. Its README gives their content and their use. Before and after a release, run the install test with the installed package: `python3 core/tools/gsp_install_test.py run --version X.Y.Z`.
- `scripts/` contains version and package tools.
- `artifacts/` contains generated build and package files. Do not commit its output.

## Component compatibility

Keep each v1 component GUID and its input and output contract. Preserve the
count, order, parameter type, access and optional state in `tests/v1_components.json`.
Keep the JSON contract test in `tests/rhino_smoke.py` in sync with that file.

## Placement of the model

The soil, stone, root, soil map and tree root components must give the same
result when the model has another scale, another position or another rotation.
The Rhino smoke test checks this: `tests/rhino_similarity.py` solves one chain of
components in 10 placements of one model and compares 102 results with the
reference placement. `.github/README.md` gives the two exceptions under
"Changes from 1.3.0".

If you add a component, or change how a component makes a decision from
coordinates, add its result to the chain of that file. If a result must depend on
the placement, add a rule with the reason to `comparison_rule` of that file, and
describe the exception in the README.

## Acceptance

Run the full check from the repository root:

```sh
python3 core/tools/gsp.py check
```

Run the Rhino 8 smoke test after a successful build:

```sh
python3 core/tools/gsp_rhino.py
```

## File size

Keep `BeingAliveLanguage/BALorgan.cs` below 2,000 lines. If a change would
bring it close to that limit, stop and propose a split before you edit it.
