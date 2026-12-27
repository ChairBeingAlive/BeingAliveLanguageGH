using System;
using System.Collections.Generic;
using Rhino.Geometry;

namespace BeingAliveLanguage {
  internal sealed class CanonicalFrame {
    private const double Grid = 65536.0;

    private readonly Plane axes;
    private readonly double u0;
    private readonly double v0;
    private readonly double w0;
    private readonly Dictionary<Point3d, Point3d> worldPoints = new Dictionary<Point3d, Point3d>();

    public double UnitLength { get; }
    public Transform WorldToCanonical { get; }
    public Transform CanonicalToWorld { get; }

    private CanonicalFrame(Plane axes, double u0, double v0, double w0, double unitLength) {
      this.axes = axes;
      this.u0 = u0;
      this.v0 = v0;
      this.w0 = w0;
      UnitLength = double.IsFinite(unitLength) && unitLength > 0.0 ? unitLength : 1.0;

      Point3d frameOrigin = axes.Origin + u0 * axes.XAxis + v0 * axes.YAxis + w0 * axes.ZAxis;
      var framePlane = new Plane(frameOrigin, axes.XAxis, axes.YAxis);
      var worldToPlane = Transform.ChangeBasis(Plane.WorldXY, framePlane);
      var planeToWorld = Transform.ChangeBasis(framePlane, Plane.WorldXY);
      WorldToCanonical = Transform.Scale(Point3d.Origin, 1.0 / UnitLength) * worldToPlane;
      CanonicalToWorld = planeToWorld * Transform.Scale(Point3d.Origin, UnitLength);
    }

    public static CanonicalFrame FromPoints(Plane axes, IEnumerable<Point3d> points, double unitLength) {
      bool hasPoint = false;
      double minU = 0.0;
      double minV = 0.0;
      double minW = 0.0;

      foreach (Point3d point in points) {
        Vector3d delta = point - axes.Origin;
        double u = delta * axes.XAxis;
        double v = delta * axes.YAxis;
        double w = delta * axes.ZAxis;
        if (!hasPoint) {
          minU = u;
          minV = v;
          minW = w;
          hasPoint = true;
        } else {
          minU = Math.Min(minU, u);
          minV = Math.Min(minV, v);
          minW = Math.Min(minW, w);
        }
      }

      return new CanonicalFrame(axes, minU, minV, minW, unitLength);
    }

    public Point3d ToCanonical(Point3d point) {
      Vector3d delta = point - axes.Origin;
      return new Point3d(
          Round((delta * axes.XAxis - u0) / UnitLength),
          Round((delta * axes.YAxis - v0) / UnitLength),
          Round((delta * axes.ZAxis - w0) / UnitLength));
    }

    public Plane ToCanonical(Plane plane) {
      Vector3d x = CanonicalAxis(plane.XAxis);
      Vector3d y = CanonicalAxis(plane.YAxis);
      return new Plane(ToCanonical(plane.Origin), x, y);
    }

    // A length gets 21 significant bits (a relative step of about 1e-6), not the grid of the
    // points: a length far below one unit must not become zero.
    public double ToCanonicalLength(double length) => RoundSignificant(length / UnitLength);

    public double ToWorldLength(double length) => length * UnitLength;

    public void Register(Point3d point) {
      Point3d canonical = ToCanonical(point);
      if (!worldPoints.ContainsKey(canonical)) {
        worldPoints.Add(canonical, point);
      }
    }

    public Point3d ToWorld(Point3d point) {
      if (worldPoints.TryGetValue(point, out Point3d worldPoint)) {
        return worldPoint;
      }

      return axes.Origin +
             (point.X * UnitLength + u0) * axes.XAxis +
             (point.Y * UnitLength + v0) * axes.YAxis +
             (point.Z * UnitLength + w0) * axes.ZAxis;
    }

    private Vector3d CanonicalAxis(Vector3d axis) {
      return new Vector3d(
          Round(axis * axes.XAxis),
          Round(axis * axes.YAxis),
          Round(axis * axes.ZAxis));
    }

    private static double RoundSignificant(double value) {
      if (value == 0.0 || !double.IsFinite(value))
        return value;

      double scale = Math.ScaleB(1.0, 20 - Math.ILogB(Math.Abs(value)));
      return Math.Round(value * scale) / scale;
    }

    private static double Round(double value) {
      double rounded = Math.Round(value * Grid) / Grid;
      // A negative zero is equal to zero, but it has another hash code. The dictionary of the
      // registered points needs one value.
      return rounded == 0.0 ? 0.0 : rounded;
    }
  }
}
