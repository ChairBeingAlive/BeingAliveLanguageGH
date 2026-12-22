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

  // Inputs of the size and shape that the components give. BAL 1.0.6 (its native library on
  // macOS and on Windows) selects the same points for these inputs: a comparison program
  // checked this on 2026-12-22. The case files record the points, and Replay compares the
  // platforms.
  [Theory]
  [InlineData("soil_lattice")]
  [InlineData("rectangle_points")]
  [InlineData("root_volume_points")]
  public void SampleEliminationSelectsTheRequestedCountFromRealisticInputs(string caseName) {
    (double[] points, double area, int dimension, int count) = RealisticInput(caseName);
    // The triangle centres have many equal or nearly equal distances. A one-ULP change of a
    // coordinate breaks such a tie, and the elimination can then select other points. The math
    // libraries of Windows and macOS (std::pow) round differently, so the two platforms select
    // other points from this grid. BAL 1.0.6 does the same on each platform; equal results on
    // both platforms would change the 1.0.6 result on one of them.
    bool lattice = caseName == "soil_lattice";
    Bundle output = GspCase.Call(
        Function, caseName, Input(points, area, dimension, count),
        loose: lattice ? new[] { "P" } : null, stable: !lattice);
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
  public void SampleEliminationRejectsAreaOutsideCyFloatRange() {
    AssertFunctionError("area_too_large_for_float",
        Input(ThreePoints(), area: double.MaxValue), "positive finite float");
    AssertFunctionError("area_underflows_float",
        Input(ThreePoints(), area: double.Epsilon), "positive finite float");
    AssertFunctionError("radius_underflows",
        Input(ThreePoints(), area: 1.4e-45, outputCount: 2), "positive finite cyCodeBase radius");
    AssertFunctionError("radius_overflows",
        Input(ThreePoints(), area: float.MaxValue, outputCount: 1), "positive finite cyCodeBase radius");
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
