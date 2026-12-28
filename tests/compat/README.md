# Compatibility samples

An earlier version of BeingAliveLanguage saved each Grasshopper file of this folder. A new version must open each file: no component is missing, and each component keeps its inputs, its outputs and its wires. The output values can be different in a new version. The change notes in `.github/README.md` list these differences.

| File | Saved by | Content |
|---|---|---|
| `bal-1.0.6-all.gh` | BeingAliveLanguage 1.0.6, Rhino 8.34, Windows | Each of the 47 components one time, without wires |
| `bal-1.0.6-wired.gh` | BeingAliveLanguage 1.0.6, Rhino 8.34, Windows | 133 objects: 31 components with 120 wires, and the parameters that give their input values |
| `bal-1.1.0-mac-all.gh` | BeingAliveLanguage 1.1.0, Rhino 8.38, macOS | The content of `bal-1.0.6-all.gh` |
| `bal-1.1.0-mac-wired.gh` | BeingAliveLanguage 1.1.0, Rhino 8.38, macOS | The content of `bal-1.0.6-wired.gh` |

A script made the files. Each input value is in its file, so a file needs no other file.

## The install test

The install test opens and solves each file of `install-test.json` with the package that is installed in Rhino 8. It fails if a component is missing, if a component lost an input, an output or a wire, or if a component of the plugin has a runtime error.

```
python3 core/tools/gsp_install_test.py run --version X.Y.Z
```

Run the test before a release with the package of the CI run, and after the release with the package from the package server. With `--start-rhino`, the tool starts a Rhino for the run and closes it. `core/AGENTS.md` has the procedure.

`recipes.py` has the recipes that made the files with wires. To add the samples of a new version, install that version, then run:

```
python3 core/tools/gsp_install_test.py save --recipe all-components --file bal-X.Y.Z-all.gh
python3 core/tools/gsp_install_test.py save --recipe wired --file bal-X.Y.Z-wired.gh
```

Add the new files to `install-test.json` and to the table above.

You can also open a sample by hand: install the package of the new version and open the file in Grasshopper. Grasshopper must report no missing component, and each wire must be there.
