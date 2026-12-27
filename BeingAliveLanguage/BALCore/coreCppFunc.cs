using System;
using System.Collections.Generic;
using System.Linq;
using Gsp;
using Rhino.Geometry;

namespace BeingAliveLanguage {
  static class cppUtils {
    public static void SampleElim(in List<Point3d> inPt,
                                  double generalArea,
                                  int dim,
                                  int num,
                                  out List<Point3d> outPt) {
      outPt = new List<Point3d>();

      if (num <= 0) {
        return;
      }

      if (inPt == null || inPt.Count == 0) {
        return;
      }

      if (num >= inPt.Count) {
        outPt = new List<Point3d>(inPt);
        return;
      }

      outPt = NativeApi.SampleElimination(inPt, generalArea, dim, num).P.ToList();
    }

    public static List<int> SampleElimIndices(List<Point3d> inPt,
                                              double generalArea,
                                              int dim,
                                              int num) {
      var indicesByPoint = new Dictionary<Point3d, Queue<int>>();
      if (inPt != null) {
        for (int index = 0; index < inPt.Count; index++) {
          Point3d point = inPt[index];
          if (!indicesByPoint.TryGetValue(point, out Queue<int> indices)) {
            indices = new Queue<int>();
            indicesByPoint.Add(point, indices);
          }
          indices.Enqueue(index);
        }
      }

      SampleElim(inPt, generalArea, dim, num, out List<Point3d> selectedPoints);
      var selectedIndices = new List<int>(selectedPoints.Count);
      foreach (Point3d point in selectedPoints) {
        if (!indicesByPoint.TryGetValue(point, out Queue<int> indices) || indices.Count == 0) {
          throw new InvalidOperationException("Sample elimination returned a point that was not an input point.");
        }
        selectedIndices.Add(indices.Dequeue());
      }

      return selectedIndices;
    }

    public static void SampleElim(in Rectangle3d bnd,
                                  int num,
                                  out List<Point3d> genPt,
                                  out List<Point3d> outPt,
                                  int seed = -1,
                                  double bndScale = 1.0,
                                  int initPtRange = 8,
                                  int dim = 2) {
      var rnd = seed >= 0 ? new Random(seed) : new Random(Guid.NewGuid().GetHashCode());

      var toLocal = Transform.ChangeBasis(Plane.WorldXY, bnd.Plane);
      var toWorld = Transform.ChangeBasis(bnd.Plane, Plane.WorldXY);

      var curBnd = bnd;
      // Transform "scale" into "offset" to have equal distance in borders
      if (bndScale != 1.0) {
        curBnd.Transform(toWorld);
        var w = (curBnd.Corner(1) - curBnd.Corner(0)).Length;
        var h = (curBnd.Corner(3) - curBnd.Corner(0)).Length;

        double wScale = (w - h * (1 - bndScale)) / w;

        var tmpPln = Plane.WorldXY;
        tmpPln.Translate(curBnd.Center - Plane.WorldXY.Origin);
        curBnd.Transform(Transform.Scale(tmpPln, wScale, bndScale, 1));

        curBnd.Transform(toLocal);
      }

      // Generate random points
      var lowerLeft = curBnd.Corner(0);
      var diagVec = curBnd.Corner(2) - curBnd.Corner(0);

      genPt = new List<Point3d>();
      for (int i = 0; i < num * initPtRange * 2; i++) {
        genPt.Add(new Point3d(rnd.NextDouble() * diagVec.X,
                              rnd.NextDouble() * diagVec.Y,
                              rnd.NextDouble() * diagVec.Z) + lowerLeft);
      }

      outPt = new List<Point3d>();
      if (num <= 0 || genPt.Count == 0) {
        return;
      }

      if (num >= genPt.Count) {
        outPt = new List<Point3d>(genPt);
        return;
      }

      outPt = NativeApi.SampleElimination(genPt, curBnd.Area, dim, num).P.ToList();
    }
  }
}
