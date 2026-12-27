# Compatibility samples

An earlier version of BeingAliveLanguage saved each Grasshopper file of this folder. A new version must open each file: no component is missing, and each component keeps its inputs, its outputs and its wires. The output values can be different in a new version. The change notes in `.github/README.md` list these differences.

| File | Saved by | Content |
|---|---|---|
| `bal-1.0.6-all.gh` | BeingAliveLanguage 1.0.6, Rhino 8.34, Windows | Each of the 47 components one time, without wires |
| `bal-1.0.6-wired.gh` | BeingAliveLanguage 1.0.6, Rhino 8.34, Windows | 133 objects: 31 components with 120 wires, and the parameters that give their input values |
| `bal-1.1.0-mac-all.gh` | BeingAliveLanguage 1.1.0, Rhino 8.38, macOS | The content of `bal-1.0.6-all.gh` |
| `bal-1.1.0-mac-wired.gh` | BeingAliveLanguage 1.1.0, Rhino 8.38, macOS | The content of `bal-1.0.6-wired.gh` |

A script made the files. Each input value is in its file, so a file needs no other file.

To use a sample, install the package of the new version and open the file in Grasshopper. Grasshopper must report no missing component, and each wire must be there.
