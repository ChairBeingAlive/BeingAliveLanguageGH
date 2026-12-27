using KdTree;
using MathNet.Numerics.Distributions;
using Rhino.Geometry;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace BeingAliveLanguage
{
  class RootNode
  {
    public Point3d pos;
    public List<RootNode> nextNode = new List<RootNode>();
    public Vector3d dir = new Vector3d();

    public int curStep = 0;
    public int lifeSpan = -1; // unlimited; if > 0, then grow to 0.
    public int mBranchLevel = 0;
    public int stepCounting = 0;

    public RootNodeType nType = RootNodeType.Stem;

    public RootNode(in Point3d pt)
    {
      this.pos = pt;
      this.stepCounting = 0;
    }

    public void AddChildNode(in RootNode node, RootNodeType nT = RootNodeType.Stem)
    {
      // pos, distance, direction
      node.curStep = this.curStep + 1;
      node.stepCounting = this.stepCounting + 1;
      node.lifeSpan = this.lifeSpan - 1;
      node.mBranchLevel = this.mBranchLevel;

      node.dir = node.pos - this.pos;
      node.dir.Unitize();


      if (nType == RootNodeType.Side && nT == RootNodeType.Stem)
      {
        throw new InvalidOperationException("root node [side] cannot have root node [stem] as a child.");
      }

      node.nType = nT;
      nextNode.Add(node);
    }
  }

  class SoilMap2d
  {
    public SoilMap2d()
        : this(Plane.WorldXY)
    {
    }

    public SoilMap2d(in Plane pl)
    {
      this.kdMap = new KdTree<float, string>(3, new KdTree.Math.FloatMath(), AddDuplicateBehavior.Skip);
      this.topoMap = new ConcurrentDictionary<string, List<Tuple<float, string>>>();
      this.ptMap = new ConcurrentDictionary<string, Point3d>();
      this.worldPlane = pl;
      this.mPln = Plane.WorldXY;
      this.frame = CanonicalFrame.FromPoints(pl, Array.Empty<Point3d>(), 1.0);
      this.worldUnitLen = 1.0;
    }

    private static (double U, double V, double W) PlaneCoordinates(in Point3d point,
                                                                    in Plane plane)
    {
      var delta = point - plane.Origin;
      return (delta * plane.XAxis, delta * plane.YAxis, delta * plane.ZAxis);
    }

    private static double EstimateFrameUnitLength(Plane plane, List<Point3d> points)
    {
      if (points.Count < 2)
        return 1.0;

      var coordinates = points.Select(point => PlaneCoordinates(point, plane)).ToList();
      double minU = coordinates.Min(value => value.U);
      double minV = coordinates.Min(value => value.V);
      double minW = coordinates.Min(value => value.W);
      double sizeU = coordinates.Max(value => value.U) - minU;
      double sizeV = coordinates.Max(value => value.V) - minV;
      double sizeW = coordinates.Max(value => value.W) - minW;
      double diagonal = Math.Sqrt(sizeU * sizeU + sizeV * sizeV + sizeW * sizeW);
      double step = diagonal > 0.0 && double.IsFinite(diagonal)
          ? diagonal / 1073741824.0
          : 1.0;

      var kept = new Dictionary<(long U, long V, long W), (double U, double V, double W)>();
      foreach (var value in coordinates.OrderBy(value => value.U)
                                       .ThenBy(value => value.V)
                                       .ThenBy(value => value.W))
      {
        double u = value.U - minU;
        double v = value.V - minV;
        double w = value.W - minW;
        var key = ((long)Math.Round(u / step), (long)Math.Round(v / step),
                   (long)Math.Round(w / step));
        if (!kept.ContainsKey(key))
          kept.Add(key, (u, v, w));
      }

      var ordered = kept.OrderBy(entry => entry.Key.U)
                        .ThenBy(entry => entry.Key.V)
                        .ThenBy(entry => entry.Key.W)
                        .Select(entry => entry.Value)
                        .ToList();
      if (ordered.Count < 2)
        return 1.0;

      int sampleCount = (int)Math.Round(Math.Min(ordered.Count * 0.4, 100.0));
      double distanceSum = 0.0;
      for (int sample = 0; sample < sampleCount; sample++)
      {
        var point = ordered[sample * ordered.Count / sampleCount];
        double nearest = double.MaxValue;
        foreach (var other in ordered)
        {
          if (other.Equals(point))
            continue;
          double du = point.U - other.U;
          double dv = point.V - other.V;
          double dw = point.W - other.W;
          double distance = Math.Sqrt(du * du + dv * dv + dw * dw);
          if (distance < nearest)
            nearest = distance;
        }
        distanceSum += nearest;
      }
      return distanceSum / sampleCount;
    }

    private void AddNeighbour(string strLoc, int idx, in Point3d refP, in Point3d P)
    {
      var dist = (float)refP.DistanceTo(P);
      if (topoMap[strLoc][idx].Item1 < 0 || dist < topoMap[strLoc][idx].Item1)
      {
        topoMap[strLoc][idx] = new Tuple<float, string>(dist, Utils.PtString(P));
      }
    }

    // obsolete
    //private void AddSectionalTriPt(in Polyline poly)
    //{
    //    // tolerance for angle in the grid map
    //    double tol = 5; // considering the fact of the scaling, this should be adqueate

    //    // if triangle contains a 90deg corner, it is a side-triangle, ignore it.
    //    for (int i = 0; i < 3; i++)
    //    {
    //        var v0 = poly[1] - poly[0];
    //        var v1 = poly[2] - poly[1];
    //        var v2 = poly[0] - poly[2];

    //        double triTol = 1e-3;
    //        if (Math.Abs(Vector3d.Multiply(v0, v1)) < triTol ||
    //            Math.Abs(Vector3d.Multiply(v1, v2)) < triTol ||
    //            Math.Abs(Vector3d.Multiply(v2, v0)) < triTol)
    //            return;
    //    }

    //    // use kdTree for duplication removal
    //    // use concurrentDict for neighbour storage 
    //    for (int i = 0; i < 3; i++)
    //    {
    //        var pt = poly[i];
    //        var kdKey = new[] { (float)pt.X, (float)pt.Y, (float)pt.Z };
    //        var strLoc = Utils.PtString(pt);
    //        if (kdMap.Add(kdKey, strLoc))
    //        {
    //            ptMap.TryAdd(strLoc, pt);
    //            topoMap.TryAdd(strLoc, new List<Tuple<float, string>> {
    //                new Tuple<float, string>(-1, ""),
    //                new Tuple<float, string>(-1, ""),
    //                new Tuple<float, string>(-1, ""),
    //                new Tuple<float, string>(-1, ""),
    //                new Tuple<float, string>(-1, ""),
    //                new Tuple<float, string>(-1, ""),
    //            });
    //        }

    //        List<Point3d> surLst = new List<Point3d> { poly[(i + 1) % 3], poly[(i + 2) % 3] };
    //        foreach (var pNext in surLst)
    //        {
    //            var vP = pNext - pt;
    //            var ang = Utils.ToDegree(Vector3d.VectorAngle(mPln.XAxis, vP, mPln.ZAxis));

    //            if (Math.Abs(ang - 60) < tol)
    //                AddNeighbour(strLoc, 0, pt, pNext);
    //            else if (Math.Abs(ang - 120) < tol)
    //                AddNeighbour(strLoc, 1, pt, pNext);
    //            else if (Math.Abs(ang - 180) < tol)
    //                AddNeighbour(strLoc, 2, pt, pNext);
    //            else if (Math.Abs(ang - 240) < tol)
    //                AddNeighbour(strLoc, 3, pt, pNext);
    //            else if (Math.Abs(ang - 300) < tol)
    //                AddNeighbour(strLoc, 4, pt, pNext);
    //            else if (Math.Abs(ang) < tol || Math.Abs(ang - 360) < tol)
    //                AddNeighbour(strLoc, 5, pt, pNext);
    //            else
    //                throw new ArgumentException($"Error: point {strLoc} has no neighbour!");
    //        }
    //    }
    //}

    // obsolete
    //public void BuildMap(in ConcurrentBag<Polyline> polyBag)
    //{
    //    // for sectional version, we need to get neighbouring relations.
    //    // cannot use parallel, need sequential.
    //    if (this.mapMode == "sectional")
    //    {
    //        var polyLst = polyBag.ToList();
    //        foreach (var tri in polyLst)
    //        {
    //            // 1. add all pts 
    //            this.AddSectionalTriPt(in tri);
    //            // 2. create topology mapping
    //            //this.CreateSectionalTriTopoMap(in tri);
    //        }

    //        // check topoMap is successfully built
    //        foreach (var m in topoMap)
    //        {
    //            var sumIdx = m.Value.Select(x => x.Item1).Sum();
    //            if (sumIdx == -6)
    //                throw new ArgumentException("Error: Topo map is not built successfully. Check if the plane is aligned with the triangles.");
    //        }


    //    }
    //    // for planar version, adding to the kdTree can be parallel.
    //    else if (this.mapMode == "planar")
    //    {
    //        var ptBag = new ConcurrentBag<Point3d>();
    //        Parallel.ForEach(polyBag, pl =>
    //        {
    //            foreach (var p in pl)
    //                ptBag.Add(p);
    //        });
    //        BuildMap(ptBag);
    //    }

    //    // ! compute unitLen
    //    polyBag.TryPeek(out Polyline tmp);
    //    unitLen = polyBag.Select(x => x.Length).Average() / (tmp.Count - 1);
    //}

    public void BuildMap(
        in ConcurrentBag<Point3d> ptLst,
        in ConcurrentBag<Polyline> polyLst)
    {
      var worldPoints = ptLst.Concat(polyLst.SelectMany(polyline => polyline)).ToList();
      if (worldPoints.Count == 0)
      {
        this.frame = CanonicalFrame.FromPoints(worldPlane, worldPoints, 1.0);
        this.mPln = Plane.WorldXY;
        this.unitLen = 1.0;
        this.worldUnitLen = frame.ToWorldLength(unitLen);
        return;
      }

      double frameUnitLen = EstimateFrameUnitLength(worldPlane, worldPoints);
      this.frame = CanonicalFrame.FromPoints(worldPlane, worldPoints, frameUnitLen);
      this.mPln = Plane.WorldXY;
      kdMap.Clear();
      ptMap.Clear();

      var sortedWorldPoints = worldPoints
          .OrderBy(point => PlaneCoordinates(point, worldPlane).U)
          .ThenBy(point => PlaneCoordinates(point, worldPlane).V)
          .ThenBy(point => PlaneCoordinates(point, worldPlane).W)
          .ToList();
      foreach (var point in sortedWorldPoints)
        frame.Register(point);

      var points = sortedWorldPoints.Select(frame.ToCanonical)
                                    .OrderBy(point => point.X)
                                    .ThenBy(point => point.Y)
                                    .ThenBy(point => point.Z)
                                    .ToList();
      foreach (var point in points)
      {
        var kdKey = new[] { (float)point.X, (float)point.Y, (float)point.Z };
        var strLoc = Utils.PtString(point);
        if (!ptMap.ContainsKey(strLoc) && kdMap.Add(kdKey, strLoc))
          ptMap.TryAdd(strLoc, point);
      }

      // The unit of the frame is the unit length of the map (EstimateFrameUnitLength).
      // The unit length in canonical coordinates is thus 1.
      unitLen = 1.0;
      worldUnitLen = frame.UnitLength;
    }

    public void BuildBound()
    {
      List<double> uLst = new List<double>();
      List<double> vLst = new List<double>();
      foreach (var pt3d in ptMap.Values)
      {
        double u, v;
        if (mPln.ClosestParameter(pt3d, out u, out v))
        {
          uLst.Add(u);
          vLst.Add(v);
        }
      }
      if (uLst.Count == 0)
      {
        mBndParam = new Tuple<double, double, double, double>(0, 0, 0, 0);
        return;
      }
      mBndParam = new Tuple<double, double, double, double>(uLst.Min(), uLst.Max(), vLst.Min(), vLst.Max());
    }

    public bool IsOnBound(in Point3d pt)
    {
      double u, v;
      if (mPln.ClosestParameter(pt, out u, out v))
      {
        if ((mBndParam.Item1 - u) * (mBndParam.Item1 - u) < 1e-2
            || (mBndParam.Item2 - u) * (mBndParam.Item2 - u) < 1e-2
            || (mBndParam.Item3 - v) * (mBndParam.Item3 - v) < 1e-2
            || (mBndParam.Item4 - v) * (mBndParam.Item4 - v) < 1e-2)
          return true;
      }

      return false;
    }

    public Point3d GetNearestPoint(in Point3d pt)
    {
      var resNode = kdMap.GetNearestNeighbours(new[] { (float)pt.X, (float)pt.Y, (float)pt.Z }, 1)[0];

      return ptMap[resNode.Value];
    }

    public string GetNearestPointStr(in Point3d pt)
    {
      var resNode = kdMap.GetNearestNeighbours(new[] { (float)pt.X, (float)pt.Y, (float)pt.Z }, 1)[0];

      return resNode.Value;
    }

    public List<Point3d> GetNearestPoints(in Point3d pt, int N)
    {
      var resNode = kdMap.GetNearestNeighbours(new[] { (float)pt.X, (float)pt.Y, (float)pt.Z }, N);

      // error case
      if (resNode.Length == 0)
      {
        return new List<Point3d>();
      }

      var resL = resNode.Select(x => ptMap[x.Value]).ToList();
      return resL;
    }

    public List<string> GetNearestPointsStr(in Point3d pt, int N)
    {
      var resNode = kdMap.GetNearestNeighbours(new[] { (float)pt.X, (float)pt.Y, (float)pt.Z }, N);

      // error case
      if (resNode.Length == 0)
      {
        return new List<string>();
      }

      var resL = resNode.Select(x => x.Value).ToList();
      return resL;
    }

    private int SampleIdx(Normal distribution, int i0 = 2, int i1 = 5)
    {
      if (i0 > i1)
        return -1;

      // make sure fall into [2, 5] due to the hex arrangement and index
      var sampleIdx = (int)Math.Round(distribution.Sample());
      while (sampleIdx < i0 || sampleIdx > i1)
        sampleIdx = (int)Math.Round(distribution.Sample());

      return sampleIdx;
    }

    // sample the next point from idx range [i0, i1], using the current pt
    public (double, string) GetNextPointAndDistance(in string pt, int i0 = 2, int i1 = 5)
    {
      var hash = new StableHash64().Add(i0).Add(i1);
      foreach (char character in pt)
        hash.Add((int)character);
      var distribution = new Normal(3.5, 0.5, new Random(hash.ToSeed()));
      var idx = SampleIdx(distribution, i0, i1);

      var (dis, nextPt) = topoMap[pt][idx];
      while (nextPt == "")
      {
        idx = SampleIdx(distribution, i0, i1);
        (dis, nextPt) = topoMap[pt][idx];
      }

      return (dis, nextPt);
    }

    public Point3d GetPoint(string strKey)
    {
      return ptMap[strKey];
    }


    public Plane mPln;
    public Plane worldPlane;
    public CanonicalFrame frame;
    public double worldUnitLen;
    // boundary param based on the basePlane
    Tuple<double, double, double, double> mBndParam = new Tuple<double, double, double, double>(0, 0, 0, 0);

    public double unitLen = float.MaxValue;
    public readonly KdTree<float, string> kdMap = new KdTree<float, string>(3, new KdTree.Math.FloatMath());
    readonly ConcurrentDictionary<string, List<Tuple<float, string>>> topoMap;
    public ConcurrentDictionary<string, Point3d> ptMap;
    //public string mapMode = "sectional";

  }

  class RootNode3D
  {
    public Point3d pos;
    public List<RootNode3D> nextNode;
    public Vector3d dir;
    public int curStep;
    public int lifeSpan;
    public int mBranchLevel;
    public int stepCounting;
    public RootNodeType nType;

    public void AddChildNode(in RootNode3D node, RootNodeType nT = RootNodeType.Stem)
    {
      nextNode.Add(node);
      node.nType = nT;
    }
  }

  /// <summary>
  /// Soil Map in 3D space
  /// </summary>
  class SoilMap3d
  {
    public Plane mPln;
    public Plane worldPlane;
    public CanonicalFrame frame;
    public double worldUnitLen;
    Tuple<double, double, double, double> mBndParam = new Tuple<double, double, double, double>(0, 0, 0, 0);
    public double unitLen = float.MaxValue;
    private readonly bool frameIsExplicit;

    public SoilMap3d(in Plane pl)
        : this(pl, CanonicalFrame.FromPoints(pl, Array.Empty<Point3d>(), 1.0), false)
    {
    }

    public SoilMap3d(in Plane pl, in CanonicalFrame canonicalFrame)
        : this(pl, canonicalFrame, true)
    {
    }

    private SoilMap3d(in Plane pl, in CanonicalFrame canonicalFrame, bool isExplicit)
    {
      this.kdMap = new KdTree<float, string>(3, new KdTree.Math.FloatMath(), AddDuplicateBehavior.Skip);
      this.topoMap = new ConcurrentDictionary<string, List<Tuple<float, string>>>();
      this.ptMap = new ConcurrentDictionary<string, Point3d>();
      this.worldPlane = pl;
      this.frame = canonicalFrame;
      this.frameIsExplicit = isExplicit;
      this.mPln = Plane.WorldXY;
      this.worldUnitLen = frame.ToWorldLength(1.0);
    }

    // kd-tree map, for fast search
    public readonly KdTree<float, string> kdMap = new KdTree<float, string>(3, new KdTree.Math.FloatMath());
    // ptMap, for fast access by mapping the simplifed string of the point
    public ConcurrentDictionary<string, Point3d> ptMap;
    // topoMap, for fast access
    readonly ConcurrentDictionary<string, List<Tuple<float, string>>> topoMap;


    private void AddNeighbour(string strLoc, int idx, in Point3d refP, in Point3d P)
    {
      var dist = (float)refP.DistanceTo(P);
      if (topoMap[strLoc][idx].Item1 < 0 || dist < topoMap[strLoc][idx].Item1)
      {
        topoMap[strLoc][idx] = new Tuple<float, string>(dist, Utils.PtString(P));
      }
    }

    public void BuildMap(in List<Point3d> ptLst)
    {
      if (ptLst == null || ptLst.Count == 0)
      {
        unitLen = 1.0;
        worldUnitLen = frame.ToWorldLength(unitLen);
        return;
      }

      var inputPoints = ptLst.ToList();
      if (!frameIsExplicit)
      {
        frame = CanonicalFrame.FromPoints(worldPlane, inputPoints, 1.0);
        foreach (var point in inputPoints)
          frame.Register(point);
        inputPoints = inputPoints.Select(frame.ToCanonical).ToList();
      }

      mPln = Plane.WorldXY;
      kdMap.Clear();
      ptMap.Clear();
      var points = inputPoints.OrderBy(point => point.X)
                              .ThenBy(point => point.Y)
                              .ThenBy(point => point.Z)
                              .ToList();
      var uniquePoints = new List<Point3d>();
      foreach (var point in points)
      {
        var kdKey = new[] { (float)point.X, (float)point.Y, (float)point.Z };
        var strLoc = Utils.PtString(point);
        if (!ptMap.ContainsKey(strLoc) && kdMap.Add(kdKey, strLoc) &&
            ptMap.TryAdd(strLoc, point))
          uniquePoints.Add(point);
      }

      unitLen = EstimateCanonicalUnitLength(uniquePoints);
      worldUnitLen = frame.ToWorldLength(unitLen);
    }

    private double EstimateCanonicalUnitLength(List<Point3d> points)
    {
      if (points.Count < 2)
        return 1.0;

      int sampleCount = (int)Math.Round(Math.Min(points.Count * 0.4, 100.0));
      double sum = 0.0;
      for (int i = 0; i < sampleCount; i++)
      {
        var point = points[i * points.Count / sampleCount];
        var nearest = kdMap.GetNearestNeighbours(
            new[] { (float)point.X, (float)point.Y, (float)point.Z }, 2);
        double maximum = 0.0;
        foreach (var node in nearest)
        {
          if (ptMap.TryGetValue(node.Value, out Point3d other))
            maximum = Math.Max(maximum, point.DistanceTo(other));
        }
        sum += maximum;
      }
      return sum / sampleCount;
    }

    public Point3d GetNearestPoint(in Point3d pt)
    {
      var resNode = kdMap.GetNearestNeighbours(new[] { (float)pt.X, (float)pt.Y, (float)pt.Z }, 1)[0];

      return ptMap[resNode.Value];
    }

    public string GetNearestPointStr(in Point3d pt)
    {
      var resNode = kdMap.GetNearestNeighbours(new[] { (float)pt.X, (float)pt.Y, (float)pt.Z }, 1)[0];

      return resNode.Value;
    }

    public List<Point3d> GetNearestPoints(in Point3d pt, int N)
    {
      var resNode = kdMap.GetNearestNeighbours(new[] { (float)pt.X, (float)pt.Y, (float)pt.Z }, N);

      if (resNode.Length == 0)
      {
        return new List<Point3d>();
      }

      var resL = resNode.Select(x => ptMap[x.Value]).ToList();
      return resL;
    }

    public List<string> GetNearestPointsStr(in Point3d pt, int N)
    {
      var resNode = kdMap.GetNearestNeighbours(new[] { (float)pt.X, (float)pt.Y, (float)pt.Z }, N);

      if (resNode.Length == 0)
      {
        return new List<string>();
      }

      var resL = resNode.Select(x => x.Value).ToList();
      return resL;
    }

    private int SampleIdx(Normal distribution, int i0 = 2, int i1 = 5)
    {
      if (i0 > i1)
        return -1;

      var sampleIdx = (int)Math.Round(distribution.Sample());
      while (sampleIdx < i0 || sampleIdx > i1)
        sampleIdx = (int)Math.Round(distribution.Sample());

      return sampleIdx;
    }

    public (double, string) GetNextPointAndDistance(in string pt, int i0 = 2, int i1 = 5)
    {
      var hash = new StableHash64().Add(i0).Add(i1);
      foreach (char character in pt)
        hash.Add((int)character);
      var distribution = new Normal(3.5, 0.5, new Random(hash.ToSeed()));
      var idx = SampleIdx(distribution, i0, i1);

      var (dis, nextPt) = topoMap[pt][idx];
      while (nextPt == "")
      {
        idx = SampleIdx(distribution, i0, i1);
        (dis, nextPt) = topoMap[pt][idx];
      }

      return (dis, nextPt);
    }

    public Point3d GetPoint(string strKey)
    {
      return ptMap[strKey];
    }

    /// <summary>
    /// Compute average distance to K nearest neighbors at a given point.
    /// Returns the global unitLen if the query fails.
    /// </summary>
    public double ComputeLocalDensity(in Point3d pt, int k = 6)
    {
      var resNode = kdMap.GetNearestNeighbours(new[] { (float)pt.X, (float)pt.Y, (float)pt.Z }, k);
      if (resNode == null || resNode.Length == 0)
        return unitLen;

      double sum = 0;
      int count = 0;
      foreach (var node in resNode)
      {
        if (node == null) continue;
        if (!ptMap.TryGetValue(node.Value, out Point3d nPt)) continue;
        double d = pt.DistanceTo(nPt);
        if (d > 1e-8) { sum += d; count++; }
      }
      return count > 0 ? sum / count : unitLen;
    }

    /// <summary>
    /// Compute a boundary proximity signal at a given point.
    /// Returns a value in [0, 1+] where 0 = deep interior, >0.5 = near boundary.
    /// Computed as the magnitude of the centroid offset of K nearest neighbors
    /// normalized by local density.
    /// Also outputs the inward direction (centroid vector).
    /// </summary>
    public double ComputeBoundarySignal(in Point3d pt, out Vector3d inwardDir, int k = 12)
    {
      inwardDir = Vector3d.Zero;
      var resNode = kdMap.GetNearestNeighbours(new[] { (float)pt.X, (float)pt.Y, (float)pt.Z }, k);
      if (resNode == null || resNode.Length == 0)
        return 1.0; // assume at boundary if no neighbors

      // compute centroid of neighbors
      Point3d centroid = Point3d.Origin;
      int count = 0;
      double distSum = 0;
      foreach (var node in resNode)
      {
        if (node == null) continue;
        if (!ptMap.TryGetValue(node.Value, out Point3d nPt)) continue;
        centroid += nPt;
        double d = pt.DistanceTo(nPt);
        if (d > 1e-8) distSum += d;
        count++;
      }

      if (count == 0)
        return 1.0;

      centroid /= count;
      double localDensity = distSum / count;
      if (localDensity < 1e-8)
        localDensity = unitLen;

      // Vector from current point to centroid of neighbors
      Vector3d offset = centroid - pt;
      double signal = offset.Length / localDensity;

      if (offset.Length > 1e-8)
      {
        inwardDir = offset;
        inwardDir.Unitize();
      }

      return signal;
    }

  }
}
