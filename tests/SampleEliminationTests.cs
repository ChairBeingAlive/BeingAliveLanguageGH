#nullable enable

using System;
using Gsp;
using Xunit;

namespace BeingAliveLanguage.Tests;

public class SampleEliminationTests {
  private const string Function = "bal.sample_elimination";

  [Fact]
  public void SampleEliminationReturnsTheRequestedSubsetAndRemovesOnePointFromACloserPair() {
    double[] points = {
      0, 0, 0,
      0.01, 0, 0,
      10, 0, 0
    };
    Bundle output = GspCase.Call(
        Function, "close_pair", Input(points, area: 0.1, dimension: 2, outputCount: 2));
    double[] selected = output.GetDoubles("P", 3);

    Assert.Equal(2L, output.Rows("P"));
    AssertSelectedPointsAreSubset(points, selected);
    Assert.True(Contains(selected, 10, 0, 0));
    Assert.NotEqual(Contains(selected, 0, 0, 0), Contains(selected, 0.01, 0, 0));
  }

  // The components give these points. The case files record the outputs on this platform.
  // Replay checks each recorded output on macOS and on Windows.
  [Theory]
  [InlineData("soil_lattice")]
  [InlineData("rectangle_points")]
  [InlineData("root_volume_points")]
  [InlineData("stable")]
  public void SampleEliminationSelectsTheRequestedCountFromRealisticInputs(string caseName) {
    (double[] points, double area, int dimension, int count) = RealisticInput(caseName);
    Bundle output = caseName == "stable"
        ? GspCase.Call(Function, caseName, Input(points, area, dimension, count), stable: true)
        : GspCase.Call(Function, caseName, Input(points, area, dimension, count));
    double[] selected = output.GetDoubles("P", 3);

    Assert.Equal(count, selected.Length / 3);
    AssertSelectedPointsAreSubset(points, selected);
    Assert.Equal(count, DistinctPointCount(selected));
  }

  internal static (double[] Points, double Area, int Dimension, int Count) RealisticInput(
      string caseName) {
    switch (caseName) {
      case "soil_lattice": {
        // The soil components give triangle centres and the radius dimension 3 (as v1 does).
        double[] centres = TriangleCentres(4, 4, 8);
        return (centres, 16, 3, (int)Math.Round(centres.Length / 3 * 0.1));
      }
      case "rectangle_points":
        // The rectangle overload gives 16 random points for each output point, in a plane.
        return (UniformPoints(new Random(17), 160, 4, 3, 0), 12, 2, 10);
      case "root_volume_points":
        // The 3D soil map gives random points in a box and the box volume.
        return (UniformPoints(new Random(23), 150, 3, 3, 2), 18, 3, 15);
      case "stable":
        // Keep a regular triangle grid as a byte-for-byte cross-platform case.
        return (TriangleCentres(4, 4, 8), 16, 2, 5);
      default:
        throw new ArgumentException(caseName);
    }
  }

  // The centres of an equilateral triangle grid in a width x height rectangle: many equal
  // distances, as in a soil base.
  private static double[] TriangleCentres(double width, double height, int rows) {
    double rowHeight = height / rows;
    double side = rowHeight * 2 / Math.Sqrt(3);
    var centres = new System.Collections.Generic.List<double>();
    for (int row = 0; row < rows; row++) {
      double shift = (row % 2) * side / 2;
      for (int column = -1; column * side + shift <= width; column++) {
        double x0 = column * side + shift;
        double[] xs = { x0 + side / 2, x0 + side };
        double[] ys = { row * rowHeight + rowHeight / 3, row * rowHeight + 2 * rowHeight / 3 };
        for (int t = 0; t < 2; t++) {
          if (xs[t] > 0 && xs[t] < width) {
            centres.AddRange(new[] { xs[t], ys[t], 0.0 });
          }
        }
      }
    }
    return centres.ToArray();
  }

  private static double[] UniformPoints(Random random, int count, double x, double y, double z) {
    var points = new double[3 * count];
    for (int i = 0; i < count; i++) {
      points[3 * i] = random.NextDouble() * x;
      points[3 * i + 1] = random.NextDouble() * y;
      points[3 * i + 2] = random.NextDouble() * z;
    }
    return points;
  }

  private static double[] Canonicalize(double[] points, double scale, double xOffset,
                                       double yOffset) {
    double[] transformed = new double[points.Length];
    double minX = double.PositiveInfinity;
    double minY = double.PositiveInfinity;
    double minZ = double.PositiveInfinity;
    for (int index = 0; index < points.Length; index += 3) {
      transformed[index] = points[index] * scale + xOffset;
      transformed[index + 1] = points[index + 1] * scale + yOffset;
      transformed[index + 2] = points[index + 2] * scale;
      minX = Math.Min(minX, transformed[index]);
      minY = Math.Min(minY, transformed[index + 1]);
      minZ = Math.Min(minZ, transformed[index + 2]);
    }

    for (int index = 0; index < transformed.Length; index += 3) {
      transformed[index] = RoundCanonical((transformed[index] - minX) / scale);
      transformed[index + 1] = RoundCanonical((transformed[index + 1] - minY) / scale);
      transformed[index + 2] = RoundCanonical((transformed[index + 2] - minZ) / scale);
    }
    return transformed;
  }

  private static double RoundCanonical(double value) => Math.Round(value * 65536.0) / 65536.0;

  private static int[] SelectedIndices(double[] input, double[] selected) {
    var indices = new System.Collections.Generic.List<int>();
    var used = new bool[input.Length / 3];
    for (int selectedRow = 0; selectedRow < selected.Length; selectedRow += 3) {
      int found = -1;
      for (int inputRow = 0; inputRow < input.Length; inputRow += 3) {
        int index = inputRow / 3;
        if (!used[index] && selected[selectedRow] == input[inputRow] &&
            selected[selectedRow + 1] == input[inputRow + 1] &&
            selected[selectedRow + 2] == input[inputRow + 2]) {
          found = index;
          used[index] = true;
          break;
        }
      }
      Assert.True(found >= 0,
          $"Selected point {selectedRow / 3} did not match an unused input point. " +
          $"Actual coordinates: ({selected[selectedRow]}, {selected[selectedRow + 1]}, " +
          $"{selected[selectedRow + 2]}).");
      indices.Add(found);
    }
    return indices.ToArray();
  }

  private static int DistinctPointCount(double[] points) {
    var keys = new System.Collections.Generic.HashSet<(double, double, double)>();
    for (int row = 0; row < points.Length; row += 3) {
      keys.Add((points[row], points[row + 1], points[row + 2]));
    }
    return keys.Count;
  }

  [Fact]
  public void SampleEliminationRejectsInvalidPointArrays() {
    Bundle wrongColumns = new Bundle()
        .Add("P", new double[] { 0, 0, 1, 0 }, 2, 2)
        .Add("area", 1.0)
        .Add("dimension", 2)
        .Add("output_count", 1);
    AssertBadInput("points_wrong_columns", wrongColumns, "P");
    AssertBadInput("points_nonfinite_coordinate",
        Input(new double[] { 0, 0, 0, double.NaN, 0, 0, 0, 1, 0 }), "P");
  }

  [Fact]
  public void SampleEliminationRejectsNonPositiveArea() {
    AssertBadInput("area_zero", Input(ThreePoints(), area: 0), "area");
    AssertBadInput("area_negative", Input(ThreePoints(), area: -1), "area");
  }

  [Fact]
  public void SampleEliminationAcceptsAreaAboveTheFloatRange() {
    Bundle output = GspCase.Call(
        Function, "area_above_float_range",
        Input(ThreePoints(), area: double.MaxValue, outputCount: 1));
    double[] selected = output.GetDoubles("P", 3);

    Assert.Equal(1L, output.Rows("P"));
    AssertSelectedPointsAreSubset(ThreePoints(), selected);
  }

  [Fact]
  public void SampleEliminationRejectsAreaWhenTheDoubleRadiusUnderflows() {
    AssertFunctionError("radius_underflows_double",
        Input(ThreePoints(), area: double.Epsilon, outputCount: 1), "positive finite radius");
  }

  [Fact]
  public void SampleEliminationRejectsDimensionsOutsideTheDeclaredRange() {
    AssertBadInput("dimension_below_range", Input(ThreePoints(), dimension: 1), "dimension");
    AssertBadInput("dimension_above_range", Input(ThreePoints(), dimension: 4), "dimension");
  }

  [Fact]
  public void SampleEliminationRejectsOutputCountsOutsideTheDeclaredRange() {
    AssertBadInput("output_count_zero", Input(ThreePoints(), outputCount: 0), "output_count");
    AssertBadInput("output_count_above_range",
        Input(ThreePoints(), outputCount: 100001), "output_count");
  }

  [Fact]
  public void SampleEliminationRejectsCountsThatAreNotSmallerThanInput() {
    double[] twoPoints = { 0, 0, 0, 1, 0, 0 };
    AssertFunctionError("output_count_equals_input",
        Input(twoPoints, outputCount: 2), "less than the number of input points");
    AssertFunctionError("output_count_exceeds_input",
        Input(twoPoints, outputCount: 3), "less than the number of input points");
    AssertFunctionError("empty_input",
        Input(Array.Empty<double>(), outputCount: 1),
        "less than the number of input points");
  }

  [Fact]
  public void SampleEliminationKeepsCanonicalTriangleGridIndicesAcrossViews() {
    double[] basePoints = TriangleCentres(4, 4, 8);
    const int outputCount = 5;
    double[] canonicalBase = Canonicalize(basePoints, 1, 0, 0);
    int[] reference = SelectedIndices(
        canonicalBase,
        GspCase.Call(Function, "canonical_grid_scale_1",
            Input(canonicalBase, area: 16, dimension: 2, outputCount: outputCount))
            .GetDoubles("P", 3));

    var views = new (string Name, double Scale, double X, double Y)[] {
      ("canonical_grid_scale_0001", 0.001, 0, 0),
      ("canonical_grid_scale_1000_moved", 1000, 1000, 2000),
    };
    foreach ((string name, double scale, double x, double y) in views) {
      double[] canonicalPoints = Canonicalize(basePoints, scale, x, y);
      int[] selected = SelectedIndices(
          canonicalPoints,
          GspCase.Call(Function, name,
              Input(canonicalPoints, area: 16, dimension: 2, outputCount: outputCount))
              .GetDoubles("P", 3));
      Assert.Equal(reference, selected);
    }
  }

  private static Bundle Input(double[] points, double area = 1, int dimension = 2, int outputCount = 1) =>
      new Bundle()
          .Add("P", points, points.Length / 3, 3)
          .Add("area", area)
          .Add("dimension", dimension)
          .Add("output_count", outputCount);

  private static double[] ThreePoints() => new double[] {
    0, 0, 0,
    1, 0, 0,
    0, 1, 0
  };

  private static void AssertBadInput(string caseName, Bundle input, string messagePart) {
    GspException error = GspCase.CallExpectError(
        Function, caseName, input, messagePart, GspStatus.BadInput);
    Assert.Equal(GspStatus.BadInput, error.Status);
  }

  private static void AssertFunctionError(string caseName, Bundle input, string messagePart) {
    GspException error = GspCase.CallExpectError(
        Function, caseName, input, messagePart, GspStatus.FunctionError);
    Assert.Equal(GspStatus.FunctionError, error.Status);
  }

  private static void AssertSelectedPointsAreSubset(double[] input, double[] selected) {
    Assert.Equal(0, input.Length % 3);
    Assert.Equal(0, selected.Length % 3);
    for (int selectedRow = 0; selectedRow < selected.Length; selectedRow += 3) {
      bool found = false;
      for (int inputRow = 0; inputRow < input.Length; inputRow += 3) {
        if (selected[selectedRow] == input[inputRow] &&
            selected[selectedRow + 1] == input[inputRow + 1] &&
            selected[selectedRow + 2] == input[inputRow + 2]) {
          found = true;
          break;
        }
      }
      Assert.True(found, $"Selected point at row {selectedRow / 3} is not an input point.");
    }
  }

  private static bool Contains(double[] points, double x, double y, double z) {
    for (int row = 0; row < points.Length; row += 3) {
      if (points[row] == x && points[row + 1] == y && points[row + 2] == z) {
        return true;
      }
    }
    return false;
  }

}
