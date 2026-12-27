"""Test soil, root, and canopy results after similarity transforms."""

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


def expect_same(gsp, actual, expected, label, view_name):
    if actual == expected:
        return

    if actual["errors"] != expected["errors"]:
        detail = f"errors actual {actual['errors']!r}, expected {expected['errors']!r}"
    elif actual["warnings"] != expected["warnings"]:
        detail = f"warnings actual {actual['warnings']!r}, expected {expected['warnings']!r}"
    elif actual["remarks"] != expected["remarks"]:
        detail = f"remarks actual {actual['remarks']!r}, expected {expected['remarks']!r}"
    elif actual["paths"] != expected["paths"]:
        detail = f"paths actual {actual['paths']!r}, expected {expected['paths']!r}"
    else:
        detail = (
            f"counts actual {counts(actual)!r}, expected {counts(expected)!r}; "
            f"branch sizes actual {tuple(tuple(map(len, output)) for output in actual['values'])!r}, "
            f"expected {tuple(tuple(map(len, output)) for output in expected['values'])!r}"
        )
        detail += f"; first actual values {str(actual['values'])[:240]!r}"
        detail += f"; first expected values {str(expected['values'])[:240]!r}"

    gsp.expect(False, f"{label} in view {view_name}: {detail}")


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


def first(solved, index):
    values = solved.values(index)
    return values[0] if values else None


def make_cube(view):
    corners = (
        (0.1, 0.2, 0.3),
        (1.1, 0.2, 0.3),
        (1.1, 1.2, 0.3),
        (0.1, 1.2, 0.3),
        (0.1, 0.2, 1.3),
        (1.1, 0.2, 1.3),
        (1.1, 1.2, 1.3),
        (0.1, 1.2, 1.3),
    )
    faces = (
        (0, 3, 2, 1),
        (4, 5, 6, 7),
        (0, 1, 5, 4),
        (1, 2, 6, 5),
        (2, 3, 7, 6),
        (3, 0, 4, 7),
    )
    points = [view.point(*corner) for corner in corners]
    return harness.make_mesh(
        [(point.X, point.Y, point.Z) for point in points], faces
    )


def run_chain(plugin, view):
    scale = view.scale
    size = 4.0
    results = {}

    base_solution = solve(
        plugin, "BALsoilBase", [G.Rectangle3d(view.plane(), size * scale, size * scale), 6, False]
    )
    base = first(base_solution, 0)
    triangles = base_solution.values(1)
    info = first(solve(plugin, "BALsoilAnalysis", [0.4, 0.3, 0.3]), 0)
    results["soil base"] = outcome(base_solution, view)
    if base is None or info is None:
        return results

    for stage in (1, 4):
        solved = solve(
            plugin,
            "BALsoilDiagramGeneral_RndControl",
            [base, info, None, 47, stage],
        )
        results[f"general soil stage {stage}"] = outcome(solved, view)

    urban = solve(
        plugin,
        "BALsoilDiagramUrban",
        [base, 0.0, 0.25, 0.25, [0.5], [5.0], 0.0, 17, 0.5],
    )
    results["urban soil"] = outcome(urban, view)

    map_2d_result = solve(plugin, "BALSoilMap2d", [view.plane(), triangles])
    soil_map = first(map_2d_result, 0)
    if soil_map is not None:
        results["soil map 2d unit length"] = (
            outcome(map_2d_result, view),
            ("unit", rounded(map_unit(soil_map) / scale)),
        )
        anchor = view.point(size / 2.0, size / 2.0)
        sectional = solve(
            plugin,
            "BALRootSectional",
            [soil_map, anchor, 5, 2, 13, None, None, 5.0, False],
        )
        results["root sectional"] = outcome(sectional, view)
        planar = solve(
            plugin,
            "BALRootPlanar",
            [soil_map, anchor, 1.0, 4, 3, None, None, 5.0, False],
        )
        results["root planar"] = outcome(planar, view)
        if planar.values(0):
            organic = solve(
                plugin,
                "BALRootOM",
                [soil_map, planar.values(0), False, None, None],
            )
            results["root organic matter"] = outcome(organic, view)

        unit_length = map_unit(soil_map)
        tree_solved = solve(
            plugin,
            "BALtree2d",
            [[view.plane(size / 2.0, size)], [10.0 * unit_length], [3], [35.0], [95.0]],
        )
        tree_info = first(tree_solved, 4)
        if tree_info is not None:
            tree_root = solve(plugin, "BALtreeRoot2d", [tree_info, soil_map])
            results["tree root 2d"] = outcome(tree_root, view)

    cube = make_cube(view)
    map_3d_result = solve(plugin, "BALSoilMap3d", [view.plane(), cube, 80])
    map_3d = first(map_3d_result, 0)
    results["soil map 3d"] = outcome(map_3d_result, view)
    if map_3d is not None:
        tree_solved = solve(
            plugin,
            "BALtree3dComposer",
            [view.plane(0.6, 0.7, 0.8), scale, 1.0, 50.0, 35.0, 6, 29, False, 0, "bal-probe"],
        )
        tree = first(tree_solved, 0)
        if tree is not None:
            tree_wrapper_type = plugin.find_type("Tree3DWrapper")
            wrapper = harness.System.Activator.CreateInstance(
                tree_wrapper_type,
                harness.System.Array[harness.System.Object]([tree]),
            )
            rendered = solve(plugin, "BALtree3dRenderer", [[wrapper], "bal-probe"])
            tree_info = first(rendered, 3)
            if tree_info is not None:
                tree_root = solve(
                    plugin,
                    "BALtreeRoot3d",
                    [[tree_info], map_3d, False, 1.0],
                )
                results["tree root 3d with map"] = outcome(tree_root, view)

    tree_solved = solve(
        plugin,
        "BALtree3dComposer",
        [view.plane(), scale, 1.0, 50.0, 35.0, 2, 29, False, 0, "bal-probe"],
    )
    tree = first(tree_solved, 0)
    if tree is not None:
        tree_wrapper_type = plugin.find_type("Tree3DWrapper")
        wrapper = harness.System.Activator.CreateInstance(
            tree_wrapper_type,
            harness.System.Array[harness.System.Object]([tree]),
        )
        rendered = solve(plugin, "BALtree3dRenderer", [[wrapper], "bal-probe"])
        trunks = rendered.values(0)
        branches = rendered.values(1) + rendered.values(2)
        if branches:
            canopy = solve(
                plugin,
                "BALtreeEnergyCanopy",
                [trunks, [0.2 * scale], branches],
            )
            results["tree energy canopy"] = outcome(canopy, view)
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


def compare_chains(gsp, plugin):
    outputs = {view.name: run_chain(plugin, view) for view in VIEWS}
    reference = outputs["1"]
    expected_labels = (
        "general soil stage 1",
        "general soil stage 4",
        "urban soil",
        "soil map 2d unit length",
        "root sectional",
        "root planar",
        "root organic matter",
        "tree root 2d",
        "soil map 3d",
        "tree root 3d with map",
        "tree energy canopy",
    )
    for view in VIEWS[1:]:
        for label in expected_labels:
            gsp.expect(
                label in reference,
                f"reference view 1 has no {label} result; available labels are "
                f"{tuple(reference)!r}",
            )
            gsp.expect(
                label in outputs[view.name],
                f"view {view.name} has no {label} result; available labels are "
                f"{tuple(outputs[view.name])!r}",
            )
            if label not in reference or label not in outputs[view.name]:
                continue
            actual = outputs[view.name][label]
            expected = reference[label]
            if label == "tree energy canopy" and view.name in ("turned", "vertical"):
                # The branch hull and the union are made in the model axes. A rotation can
                # change their triangles. It must not change their shape: compare the box.
                actual = mesh_boxes_only(actual)
                expected = mesh_boxes_only(expected)
            if isinstance(actual, dict):
                expect_same(gsp, actual, expected, label, view.name)
                gsp.expect_equal(
                    actual["errors"], (),
                    f"{label} in view {view.name} errors are {actual['errors']!r}",
                )
            else:
                gsp.expect_equal(actual, expected, f"{label} in view {view.name}")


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
        "soil, root, and canopy outputs keep their similarity results",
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
