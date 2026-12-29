"""Rhino tests for results that must not depend on the placement of the model.

`tests/rhino_smoke.py` runs these tests with `register`.

The first test solves one chain of soil, root, tree and canopy components in ten placements
of one model (`CHAIN_VIEWS`): seven scales from 0.001 to 1000, a move, a turn of 30 degrees
about the normal of the soil plane, and a vertical soil plane. Each of its 102 results must be
the result of the view "1", in the coordinates of the view. `comparison_rule` has the two
exceptions. `.github/README.md` describes them under "Changes from 1.3.0":

- Tree 2D takes the noise of its branch angles from a hash of its inputs. The test does not
  compare the results of Tree 2D.
- After a rotation, and for a trunk that is as wide as the branch hull, the triangles of the
  Tree Energy Canopy mesh can be different. The test then compares the box of the mesh.

If a new result must not depend on the placement, add it to `run_chain`, and change the
number of labels in `compare_chains`.
"""

import math

import Rhino
import rhino_harness as harness


G = Rhino.Geometry


class View:
    """Map reference coordinates into one scaled, moved, and turned model."""

    def __init__(
        self, name, scale=1.0, origin=(0.0, 0.0, 0.0), turn_degrees=0.0, vertical=False
    ):
        self.name = name
        self.scale = scale
        self.origin = G.Point3d(*origin)
        angle = math.radians(turn_degrees)
        if vertical:
            self.x = G.Vector3d(1.0, 0.0, 0.0)
            self.y = G.Vector3d(0.0, 0.0, 1.0)
        else:
            self.x = G.Vector3d(math.cos(angle), math.sin(angle), 0.0)
            self.y = G.Vector3d(-math.sin(angle), math.cos(angle), 0.0)
        self.z = G.Vector3d.CrossProduct(self.x, self.y)

    def point(self, u, v, w=0.0):
        return self.origin + self.x * (u * self.scale) + self.y * (v * self.scale) + self.z * (
            w * self.scale
        )

    def plane(self, u=0.0, v=0.0, w=0.0):
        return G.Plane(self.point(u, v, w), self.x, self.y)

    def back(self, point):
        delta = point - self.origin
        return (delta * self.x / self.scale, delta * self.y / self.scale, delta * self.z / self.scale)


VIEWS = (
    View("1"),
    View("0.01", 0.01),
    View("100", 100.0),
    View("moved", 1.0, origin=(1000.0, 2000.0, 0.0)),
    View("turned", 1.0, turn_degrees=30.0),
    View("vertical", vertical=True),
)

CHAIN_VIEWS = (
    View("1"),
    View("0.001", 0.001),
    View("0.01", 0.01),
    View("0.1", 0.1),
    View("10", 10.0),
    View("100", 100.0),
    View("1000", 1000.0),
    View("moved", 1.0, origin=(1000.0, 2000.0, 0.0)),
    View("turned", 1.0, turn_degrees=30.0),
    View("vertical", vertical=True),
)


def rounded(value):
    result = round(float(value), 6)
    return 0.0 if result == 0.0 else result


def point_signature(point, view):
    return tuple(rounded(value) for value in view.back(point))


def value_signature(value, view):
    if value is None:
        return ("none",)
    if isinstance(value, G.Point3d):
        return ("point",) + point_signature(value, view)
    if isinstance(value, G.Line):
        return ("line",) + point_signature(value.From, view) + point_signature(value.To, view)
    if isinstance(value, G.Polyline):
        return ("polyline",) + tuple(point_signature(point, view) for point in value)
    if isinstance(value, G.Curve):
        done, polyline = value.TryGetPolyline()
        if done:
            return ("curve",) + tuple(point_signature(point, view) for point in polyline)
        return (
            "curve-endpoints",
            point_signature(value.PointAtStart, view),
            point_signature(value.PointAtEnd, view),
            rounded(value.GetLength() / view.scale),
        )
    if isinstance(value, G.Mesh):
        points = [view.back(point) for point in value.Vertices.ToPoint3dArray()]
        if not points:
            return ("mesh", value.Vertices.Count, value.Faces.Count, None, None)
        low = tuple(rounded(min(point[index] for point in points)) for index in range(3))
        high = tuple(rounded(max(point[index] for point in points)) for index in range(3))
        return ("mesh", value.Vertices.Count, value.Faces.Count, low, high)
    if isinstance(value, bool):
        return ("bool", value)
    if isinstance(value, (int, float)):
        return ("number", rounded(value))
    if isinstance(value, str):
        return ("text", value)
    return ("object", str(value.GetType().Name))


def outcome(solved, view):
    output_values = []
    output_paths = []
    for index in range(len(solved.outputs)):
        output_values.append(
            tuple(
                tuple(value_signature(value, view) for value in branch)
                for branch in solved.branches(index)
            )
        )
        output_paths.append(tuple(tuple(path) for path in solved.paths(index)))
    return {
        "values": tuple(output_values),
        "paths": tuple(output_paths),
        "errors": tuple(solved.errors),
        "warnings": tuple(solved.warnings),
        "remarks": tuple(solved.remarks),
    }


def counts(result):
    return tuple(sum(len(branch) for branch in output) for output in result["values"])


def difference(actual, expected):
    """Return a text for the difference between two results, or None for equal results."""
    if actual == expected:
        return None

    if not isinstance(actual, dict) or not isinstance(expected, dict):
        return f"values actual {actual!r}, expected {expected!r}"
    if actual["errors"] != expected["errors"]:
        return f"errors actual {actual['errors']!r}, expected {expected['errors']!r}"
    if actual["warnings"] != expected["warnings"]:
        return f"warnings actual {actual['warnings']!r}, expected {expected['warnings']!r}"
    if actual["remarks"] != expected["remarks"]:
        return f"remarks actual {actual['remarks']!r}, expected {expected['remarks']!r}"
    if actual["paths"] != expected["paths"]:
        return f"paths actual {actual['paths']!r}, expected {expected['paths']!r}"

    detail = (
        f"counts actual {counts(actual)!r}, expected {counts(expected)!r}; "
        f"branch sizes actual {tuple(tuple(map(len, output)) for output in actual['values'])!r}, "
        f"expected {tuple(tuple(map(len, output)) for output in expected['values'])!r}"
    )
    detail += f"; first actual values {str(actual['values'])[:240]!r}"
    detail += f"; first expected values {str(expected['values'])[:240]!r}"
    return detail


def get_member(value, name):
    value_type = value.GetType()
    field = value_type.GetField(name, harness.ALL_MEMBERS)
    if field is not None:
        return field.GetValue(value)
    prop = value_type.GetProperty(name, harness.ALL_MEMBERS)
    return prop.GetValue(value)


def map_unit(soil_map):
    return float(get_member(soil_map, "worldUnitLen"))


def solve(plugin, component, inputs):
    return plugin.solve(component, inputs)


def first(solved, index=0):
    if solved is None or solved.errors:
        return None
    values = solved.values(index)
    return values[0] if values else None


def run_chain(plugin, view):
    """Solve the chain in one view. Return the result of each label."""
    scale = view.scale
    size = 4.0
    results = {}

    def step(label, component, inputs):
        solved = solve(plugin, component, inputs)
        results[label] = outcome(solved, view)
        return solved

    def number(label, value):
        results[label] = ("number", round(value, 4))

    rectangle = G.Rectangle3d(view.plane(), size * scale, size * scale)
    info = first(step("soil info", "BALsoilAnalysis", [0.4, 0.3, 0.3]))
    for resolution in (3, 6):
        tag = f"res {resolution}"
        base_solved = step(f"soil base {tag}", "BALsoilBase", [rectangle, resolution, False])
        base = first(base_solved)
        if base is None or info is None:
            continue
        triangles = base_solved.values(1)
        general = step(
            f"general soil {tag}",
            "BALsoilDiagramGeneral",
            [base, info, None, 31],
        )
        for stage in (1, 4, 8):
            step(
                f"general soil with control {tag} stage {stage}",
                "BALsoilDiagramGeneral_RndControl",
                [base, info, None, 47, stage],
            )
        step(
            f"urban soil {tag} without stones",
            "BALsoilDiagramUrban",
            [base, 0.3, 0.4, 0.2, [0.0], [2.0], 0.1, 17, 0.5],
        )
        for name, ratios, sizes, clay, seed in (
            ("A", [0.5], [5.0], 0.25, 17),
            ("B", [0.2, 0.2], [1.0, 4.0], 0.3, 5),
        ):
            step(
                f"urban soil {tag} stones {name}",
                "BALsoilDiagramUrban",
                [base, 0.0, clay, clay, ratios, sizes, 0.0, seed, 0.5],
            )
            exact = step(
                f"urban soil {tag} stones {name} offset ratio 1",
                "BALsoilDiagramUrban",
                [base, 0.0, clay, clay, ratios, sizes, 0.0, seed, 1.0],
            )
            if exact is not None and not exact.errors:
                stones = exact.values(3)
                area = sum(
                    polygon_area(curve, view)
                    for curve in stones
                    if curve is not None
                )
                number(
                    f"urban soil {tag} stones {name}: stone area / target area",
                    area / (sum(ratios) * size * size),
                )
                number(
                    f"urban soil {tag} stones {name}: outlines with fewer than 3 corners",
                    sum(
                        1
                        for curve in stones
                        if curve is not None
                        and (
                            not curve.TryGetPolyline()[0]
                            or curve.TryGetPolyline()[1].Count < 4
                        )
                    ),
                )
        if general is not None and not general.errors:
            soil = general.values(3)
            step(f"water {tag}", "BALsoilWaterOffset", [info, soil, 0.5])
            step(
                f"organic matter inner {tag}",
                "BALsoilOrganicMatterInner",
                [base, info, soil, 0.4],
            )
            step(
                f"organic matter top {tag}",
                "BALsoilOrganicMatterTop",
                [base, 2, 0.4],
            )
        for kind, geometry in (("triangles", triangles), ("rectangle", [rectangle])):
            soil_map = first(
                step(
                    f"soil map 2D of {kind} {tag}",
                    "BALSoilMap2d",
                    [view.plane(), geometry],
                )
            )
            if soil_map is None:
                continue
            unit = map_unit(soil_map)
            number(f"soil map 2D of {kind} {tag}: unit length", unit / scale)
            for where, anchor in (
                ("middle", view.point(size / 2, size / 2)),
                ("top", view.point(size / 2, size)),
            ):
                for steps in (2, 5):
                    step(
                        f"root sectional {kind} {tag} anchor {where} steps {steps}",
                        "BALRootSectional",
                        [soil_map, anchor, steps, 2, 13, None, None, 5.0, False],
                    )
                for phase in (2, 4):
                    planar = step(
                        f"root planar {kind} {tag} anchor {where} phase {phase}",
                        "BALRootPlanar",
                        [soil_map, anchor, 1.0, phase, 3, None, None, 5.0, False],
                    )
                    if phase == 4 and planar is not None and not planar.errors and planar.values(0):
                        step(
                            f"root organic matter {kind} {tag} anchor {where}",
                            "BALRootOM",
                            [soil_map, planar.values(0), False, None, None],
                        )
            if kind == "triangles":
                tree = step(
                    f"tree 2D for {tag}",
                    "BALtree2d",
                    [[view.plane(size / 2, size)], [10.0 * unit], [3], [35.0], [95.0]],
                )
                tree_info = first(tree, 4)
                if tree_info is not None:
                    step(f"tree root 2D {tag}", "BALtreeRoot2d", [tree_info, soil_map])

    def compose(plane, phase):
        solved = step(
            f"tree 3D composer phase {phase}",
            "BALtree3dComposer",
            [plane, scale, 1.0, 50.0, 35.0, phase, 29, False, 0, "bal-probe"],
        )
        tree = first(solved)
        if tree is None:
            return None
        wrapper_type = plugin.find_type("Tree3DWrapper")
        wrapper = harness.System.Activator.CreateInstance(
            wrapper_type,
            harness.System.Array[harness.System.Object]([tree]),
        )
        return step(
            f"tree 3D renderer phase {phase}",
            "BALtree3dRenderer",
            [[wrapper], "bal-probe"],
        )

    for phase in (2, 6):
        rendered = compose(view.plane(), phase)
        if rendered is None or rendered.errors:
            continue
        trunks = rendered.values(0)
        branches = rendered.values(1) + rendered.values(2)
        if branches:
            step(
                f"energy canopy phase {phase} without trunk",
                "BALtreeEnergyCanopy",
                [None, None, branches],
            )
            for radius in (0.2, 1.0):
                step(
                    f"energy canopy phase {phase} trunk radius {radius}",
                    "BALtreeEnergyCanopy",
                    [trunks, [radius * scale], branches],
                )
        tree_info = first(rendered, 3)
        if phase == 6 and tree_info is not None:
            step(
                "tree root 3D without map",
                "BALtreeRoot3d",
                [[tree_info], None, False, 1.0],
            )

    corners = [
        (0.1, 0.2, 0.3),
        (1.1, 0.2, 0.3),
        (1.1, 1.2, 0.3),
        (0.1, 1.2, 0.3),
        (0.1, 0.2, 1.3),
        (1.1, 0.2, 1.3),
        (1.1, 1.2, 1.3),
        (0.1, 1.2, 1.3),
    ]
    faces = [
        (0, 3, 2, 1),
        (4, 5, 6, 7),
        (0, 1, 5, 4),
        (1, 2, 6, 5),
        (2, 3, 7, 6),
        (3, 0, 4, 7),
    ]
    world = [view.point(*corner) for corner in corners]
    mesh = harness.make_mesh(
        [(point.X, point.Y, point.Z) for point in world],
        faces,
    )
    map3d = step("soil map 3D", "BALSoilMap3d", [view.plane(), mesh, 80])
    soil_map3d = first(map3d)
    if soil_map3d is not None:
        solved = step(
            "tree 3D composer on the map",
            "BALtree3dComposer",
            [view.plane(0.6, 0.7, 0.8), scale, 1.0, 50.0, 35.0, 6, 29, False, 0, "bal-probe"],
        )
        tree = first(solved)
        if tree is not None:
            wrapper_type = plugin.find_type("Tree3DWrapper")
            wrapper = harness.System.Activator.CreateInstance(
                wrapper_type,
                harness.System.Array[harness.System.Object]([tree]),
            )
            rendered = step(
                "tree 3D renderer on the map",
                "BALtree3dRenderer",
                [[wrapper], "bal-probe"],
            )
            tree_info = first(rendered, 3)
            if tree_info is not None:
                component = harness.System.Activator.CreateInstance(
                    plugin.find_type("BALtreeRoot3d")
                )
                step(
                    "tree root 3D with map",
                    component,
                    [[tree_info], soil_map3d, False, 1.0],
                )
    return results


def mesh_boxes_only(result):
    """Return a result in which each mesh signature has its bounding box only."""

    def reduce(item):
        if isinstance(item, tuple) and item and item[0] == "mesh":
            return ("mesh box", item[3], item[4])
        return item

    reduced = dict(result)
    reduced["values"] = tuple(
        tuple(tuple(reduce(item) for item in branch) for branch in output)
        for output in result["values"]
    )
    return reduced


def comparison_rule(label, view_name):
    """Return how the test compares a result of a view with the result of the view "1"."""
    if label.startswith("tree 2D for "):
        # Tree 2D takes the noise of its branch angles from a hash of its inputs, and the inputs
        # have the position and the size of the tree. This is by design.
        return "skip"
    if label.startswith("energy canopy") and (
        view_name in ("turned", "vertical") or label.endswith("trunk radius 1.0")
    ):
        # The component makes the hull of the branches and its union with the trunk in the
        # model axes. A rotation can change the triangles of the mesh, and so can a trunk that
        # is as wide as the hull. The shape must stay the same: compare the box of each mesh.
        return "mesh boxes"
    return "all"


def compare_chains(gsp, plugin):
    """Fail if a result of a view does not agree with the view "1" by the rule of its label."""
    outputs = {view.name: run_chain(plugin, view) for view in CHAIN_VIEWS}
    reference = outputs["1"]
    differences = []
    if len(reference) != 102:
        differences.append(f"view 1 has {len(reference)} labels; expected 102")

    for label, expected in reference.items():
        if isinstance(expected, dict) and expected["errors"]:
            differences.append(f"{label} in view 1: errors {expected['errors']!r}")

    for view in CHAIN_VIEWS[1:]:
        actual_results = outputs[view.name]
        for label, expected in reference.items():
            if label not in actual_results:
                differences.append(f"{label} in view {view.name}: missing label")
                continue
            actual = actual_results[label]
            if isinstance(actual, dict) and actual["errors"]:
                differences.append(f"{label} in view {view.name}: errors {actual['errors']!r}")

            rule = comparison_rule(label, view.name)
            if rule == "skip":
                continue
            if rule == "mesh boxes":
                actual = mesh_boxes_only(actual)
                expected_value = mesh_boxes_only(expected)
            else:
                expected_value = expected
            detail = difference(actual, expected_value)
            if detail is not None:
                differences.append(f"{label} in view {view.name}: {detail}")

        for label, actual in actual_results.items():
            if label not in reference:
                if isinstance(actual, dict) and actual["errors"]:
                    differences.append(f"{label} in view {view.name}: errors {actual['errors']!r}")
                differences.append(f"{label} in view {view.name}: extra label")

    gsp.expect(
        not differences,
        f"{len(differences)} differences; first 12:\n" + "\n".join(differences[:12]),
    )


def polygon_key(curve, view):
    done, polyline = curve.TryGetPolyline()
    if not done or not polyline.IsClosed:
        return None
    points = [point_signature(polyline[index], view) for index in range(polyline.Count - 1)]
    if len(points) < 3:
        return None
    candidates = []
    for ring in (points, list(reversed(points))):
        for offset in range(len(ring)):
            candidates.append(tuple(ring[offset:] + ring[:offset]))
    return min(candidates)


def polygon_area(curve, view):
    done, polyline = curve.TryGetPolyline()
    if not done or not polyline.IsClosed:
        return 0.0
    points = [view.back(polyline[index]) for index in range(polyline.Count)]
    area = 0.0
    for first_point, second_point in zip(points, points[1:]):
        area += first_point[0] * second_point[1] - second_point[0] * first_point[1]
    return abs(area) * 0.5


def check_stones(gsp, plugin):
    view = View("1")
    base_solution = solve(
        plugin, "BALsoilBase", [G.Rectangle3d(view.plane(), 4.0, 4.0), 6, False]
    )
    base = first(base_solution, 0)
    gsp.expect(
        base is not None,
        f"soil base for the stone area test is {base!r}; "
        f"errors are {base_solution.errors!r}",
    )
    if base is None:
        return
    solved = solve(
        plugin,
        "BALsoilDiagramUrban",
        [base, 0.0, 0.25, 0.25, [0.5], [5.0], 0.0, 17, 1.0],
    )
    gsp.expect_equal(solved.errors, [], f"stone component errors are {solved.errors!r}")
    groups = solved.branches(3)
    polygons = [curve for group in groups for curve in group]
    areas = [polygon_area(curve, view) for curve in polygons]
    total_area = sum(areas)
    gsp.expect(
        0.95 * 8.0 <= total_area <= 1.10 * 8.0,
        f"stone area is {total_area!r}; target area is 8.0; polygon areas are {areas!r}",
    )
    for group_index, group in enumerate(groups):
        keys = []
        for polygon_index, curve in enumerate(group):
            key = polygon_key(curve, view)
            done, polyline = curve.TryGetPolyline()
            closed = bool(done and polyline.IsClosed)
            corners = max(0, polyline.Count - 1) if done else 0
            gsp.expect(
                key is not None,
                f"stone group {group_index} polygon {polygon_index} has closed={closed}, "
                f"corner count={corners}, curve={curve!r}; expected a closed polygon "
                f"with at least 3 corners",
            )
            keys.append(key)
        gsp.expect_equal(
            len(keys), len(set(keys)),
            f"stone group {group_index} polygon keys are {keys!r}",
        )


def mesh_box(mesh, view):
    corners = [view.back(point) for point in mesh.Vertices.ToPoint3dArray()]
    return tuple(
        min(point[index] for point in corners) for index in range(3)
    ) + tuple(max(point[index] for point in corners) for index in range(3))


def box_from_points(points, view):
    local = [view.back(point) for point in points]
    return tuple(min(point[index] for point in local) for index in range(3)) + tuple(
        max(point[index] for point in local) for index in range(3)
    )


def cylinder_orientation(trunk, branches):
    axis = trunk.TangentAtStart
    if not axis.Unitize():
        return G.Vector3d.Zero
    for branch in branches:
        direction = branch.PointAtEnd - branch.PointAtStart
        if not direction.Unitize():
            continue
        projected = direction - axis * (direction * axis)
        if projected.Length > 1e-12 and projected.Unitize():
            return projected
    return G.Vector3d.Zero


def check_canopy_union(gsp, plugin):
    mesh_utils = plugin.find_type("MeshUtils")
    cylinder_method = next(
        method
        for method in mesh_utils.GetMethods(harness.ALL_MEMBERS)
        if method.Name == "CreateCylinderMesh" and method.GetParameters().Length == 4
    )
    reference = {}
    for scale in (0.01, 1.0, 100.0):
        view = View(str(scale), scale)
        tree_solved = solve(
            plugin,
            "BALtree3dComposer",
            [view.plane(), scale, 1.0, 50.0, 35.0, 2, 29, False, 0, "bal-probe"],
        )
        tree = first(tree_solved, 0)
        gsp.expect(
            tree is not None,
            f"tree at scale {scale} is {tree!r}; errors are {tree_solved.errors!r}",
        )
        if tree is None:
            return
        wrapper_type = plugin.find_type("Tree3DWrapper")
        wrapper = harness.System.Activator.CreateInstance(
            wrapper_type,
            harness.System.Array[harness.System.Object]([tree]),
        )
        rendered = solve(plugin, "BALtree3dRenderer", [[wrapper], "bal-probe"])
        trunks = rendered.values(0)
        branches = rendered.values(1) + rendered.values(2)
        gsp.expect(
            bool(trunks),
            f"trunk count at scale {scale} is {len(trunks)}; "
            f"renderer errors {rendered.errors!r}",
        )
        gsp.expect(
            bool(branches),
            f"branch count at scale {scale} is {len(branches)}; "
            f"renderer errors {rendered.errors!r}",
        )
        if not trunks or not branches:
            return
        branch_points = [point for curve in branches for point in (curve.PointAtStart, curve.PointAtEnd)]
        for radius_ratio in (0.2, 1.0):
            radius = radius_ratio * scale
            canopy = solve(plugin, "BALtreeEnergyCanopy", [trunks, [radius], branches])
            meshes = canopy.values(0)
            gsp.expect_equal(
                len(meshes), 1,
                f"canopy mesh count at scale {scale}, radius {radius}: actual {len(meshes)}; "
                f"errors {canopy.errors!r}; warnings {canopy.warnings!r}",
            )
            if len(meshes) != 1:
                continue
            mesh = meshes[0]
            gsp.expect(
                mesh.IsValid and mesh.IsClosed,
                f"canopy at scale {scale}, radius {radius} has IsValid={mesh.IsValid}, IsClosed={mesh.IsClosed}",
            )
            if not mesh.IsValid or not mesh.IsClosed:
                continue
            disjoint_count = int(mesh.DisjointMeshCount)
            gsp.expect_equal(
                disjoint_count,
                1,
                f"canopy at scale {scale}, radius {radius} has "
                f"DisjointMeshCount={disjoint_count}; expected 1",
            )
            cylinder = cylinder_method.Invoke(
                None,
                harness.System.Array[harness.System.Object](
                    [trunks[0], radius, 8, cylinder_orientation(trunks[0], branches)]
                ),
            )
            expected_box = box_from_points(branch_points, view)
            cylinder_box = mesh_box(cylinder, view)
            expected_box = tuple(
                min(expected_box[index], cylinder_box[index]) for index in range(3)
            ) + tuple(max(expected_box[index + 3], cylinder_box[index + 3]) for index in range(3))
            actual_box = mesh_box(mesh, view)
            errors = [
                abs(actual_box[index] - expected_box[index])
                for index in range(6)
            ]
            gsp.expect(
                max(errors) <= 1e-6 * max(1.0, *(abs(value) for value in expected_box)),
                f"canopy box at scale {scale}, radius {radius} is {actual_box!r}; "
                f"expected union box {expected_box!r}; errors {errors!r}",
            )
            key = (mesh.Vertices.Count, mesh.Faces.Count, tuple(rounded(value) for value in actual_box))
            if radius_ratio in reference:
                gsp.expect_equal(
                    key, reference[radius_ratio],
                    f"canopy at scale {scale}, radius ratio {radius_ratio} is {key!r}",
                )
            else:
                reference[radius_ratio] = key


def curve_key(curve, view):
    return value_signature(curve, view)


def check_rhizome(gsp, plugin):
    view = View("1")
    for base_number in range(1, 6):
        for phase in range(1, 4):
            solved = solve(
                plugin,
                "BALorganRhizome",
                [view.plane(), base_number, phase, 1.0, False],
            )
            gsp.expect_equal(
                solved.errors, [],
                f"Rhizome errors for base number {base_number}, phase {phase}: {solved.errors!r}",
            )
            curves = solved.values(1) + solved.values(2)
            expected_count = base_number + ((phase + 1) // 2 - 1)
            keys = [curve_key(curve, view) for curve in curves]
            gsp.expect_equal(
                len(curves), expected_count,
                f"Rhizome curve count for base number {base_number}, phase {phase} is {len(curves)}",
            )
            gsp.expect_equal(
                len(keys), len(set(keys)),
                f"Rhizome keys for base number {base_number}, phase {phase} are {keys!r}",
            )


def register(report, plugin, gsp):
    report.run(
        "soil, root, tree and canopy outputs keep their results in ten placements",
        lambda: compare_chains(gsp, plugin),
    )
    report.run("Urban Soil stones reach the target area", lambda: check_stones(gsp, plugin))
    report.run("Root lines keep exact soil map vertices", lambda: check_root_points(gsp, plugin))
    report.run("Tree Energy Canopy joins the hull and trunk", lambda: check_canopy_union(gsp, plugin))
    report.run("Rhizome output has no duplicate curves", lambda: check_rhizome(gsp, plugin))


def check_root_points(gsp, plugin):
    failures = []
    for view in VIEWS:
        base_solved = solve(
            plugin,
            "BALsoilBase",
            [G.Rectangle3d(view.plane(), 4.0 * view.scale, 4.0 * view.scale), 6, False],
        )
        triangles = base_solved.values(1)
        map_result = solve(plugin, "BALSoilMap2d", [view.plane(), triangles])
        soil_map = first(map_result, 0)
        gsp.expect(
            soil_map is not None,
            f"soil map is missing in view {view.name}; errors {map_result.errors!r}",
        )
        if soil_map is None:
            continue

        map_points = []
        for triangle in triangles:
            if isinstance(triangle, G.Polyline):
                polyline = triangle
            else:
                done, polyline = triangle.TryGetPolyline()
                if not done:
                    failures.append(f"view {view.name} soil triangle {triangle!r} is not a polyline")
                    continue
            map_points.extend(polyline[index] for index in range(min(3, polyline.Count)))
        if not map_points:
            failures.append(f"view {view.name} soil map has no triangle vertices: {triangles!r}")
            continue

        unit = map_unit(soil_map)
        anchor = view.point(2.0, 2.0)
        sectional = solve(
            plugin,
            "BALRootSectional",
            [soil_map, anchor, 5, 2, 13, None, None, 5.0, False],
        )
        planar = solve(
            plugin,
            "BALRootPlanar",
            [soil_map, anchor, 1.0, 4, 3, None, None, 5.0, False],
        )
        near_count = 0
        closest = (float("inf"), None, None, None)
        for label, solved, output_indices in (
            ("sectional", sectional, (0, 1)),
            ("planar", planar, (0,)),
        ):
            for output_index in output_indices:
                for line_index, line in enumerate(solved.values(output_index)):
                    if isinstance(line, G.Line):
                        endpoints = (("start", line.From), ("end", line.To))
                    else:
                        endpoints = (
                            ("start", line.PointAtStart),
                            ("end", line.PointAtEnd),
                        )
                    for endpoint_name, endpoint in endpoints:
                        nearest = min(map_points, key=lambda point: point.DistanceTo(endpoint))
                        distance = nearest.DistanceTo(endpoint)
                        if distance < closest[0]:
                            closest = (distance, label, line_index, endpoint)
                        if distance <= 1e-6 * unit:
                            near_count += 1
                            if distance > 1e-12 * unit:
                                failures.append(
                                    f"view {view.name} {label} output {output_index} line "
                                    f"{line_index} {endpoint_name} is {endpoint!r}; map point is "
                                    f"{nearest!r}; distance is {distance!r}; unit is {unit!r}"
                                )
        if near_count == 0:
            failures.append(
                f"view {view.name} has no root endpoint within 1e-6 unit of a map vertex; "
                f"closest is {closest!r}; unit is {unit!r}"
            )
    gsp.expect(not failures, "; ".join(failures))
