using System;
using System.Windows.Forms;
using System.Collections.Generic;

using Grasshopper.Kernel;
using GH_IO.Serialization;
using Rhino.Geometry;
using BeingAliveLanguage.BalCore;
using Grasshopper.Kernel.Geometry;
using System.Linq;

namespace BeingAliveLanguage {
// The organ components without a base number: each one draws a single organ.
// BALorgan.cs has the base class and the components with a base number.
/// <summary>
/// Organ Type: TapRoot
/// </summary>
public class BALorganTapRoot : BALorganBase {
  public BALorganTapRoot()
      : base("Organ_TapRoot",
             "balTapRoot",
             "Organ of resistance -- 'Tap Root.'",
             "BAL",
             "04::organ") {
    mHorizontalScale = 2;
    mDisSurfaceRatio = 1;
  }

  protected override System.Drawing.Bitmap Icon => Properties.Resources.balOrganTapRoot;
  public override Guid ComponentGuid => new Guid("7366c871-8267-4087-a9d4-9bb8edaa40df");
  public override GH_Exposure Exposure => GH_Exposure.primary;

  Polyline baseOrgan = new Polyline();
  Polyline activeOrgan = new Polyline();
  Curve centerLine = null;

  protected override void RegisterInputParams(GH_InputParamManager pManager) {
    pManager.AddPlaneParameter(
        "Plane", "pln", "Base plane to draw the organ.", GH_ParamAccess.item);
    // pManager.AddIntegerParameter("Base Number", "num", "Number of the organ in the initial
    // phase.", GH_ParamAccess.item, 3);
    pManager.AddIntegerParameter("Phase", "phase", "Phase of the organ.", GH_ParamAccess.item, 1);
    pManager.AddNumberParameter("Scale", "s", "Scale of the organ.", GH_ParamAccess.item, 1.0);
    // pManager.AddBooleanParameter("Symmetric", "sym", "Symmetric or not.", GH_ParamAccess.item,
    // true);
  }

  protected override void RegisterOutputParams(GH_OutputParamManager pManager) {
    pManager.AddTextParameter(
        "State", "state", "State of the organ (active or inactive).", GH_ParamAccess.item);
    pManager.AddCurveParameter("ExistingOrgan",
                               "exiOrg",
                               "Existing organs from current or previous years.",
                               GH_ParamAccess.list);
    pManager.AddCurveParameter(
        "NewOrgan", "newOrg", "New organs from the current year.", GH_ParamAccess.list);
    pManager.AddLineParameter("ExistingGrassyPart",
                              "exiGrass",
                              "Existing grassy part of the organ.",
                              GH_ParamAccess.list);
    pManager.AddLineParameter(
        "NewGrassyPart", "newGrass", "Newly grown grassy part of the organ.", GH_ParamAccess.list);
    pManager.AddLineParameter("RootPart", "Root", "Root of the organ.", GH_ParamAccess.list);
  }

  protected override void prepareGeo() {
    mDisSurfaceRatio = 0.5;

    // compose inner semi-circle of tapRoot's top
    var semiCircle = new Arc(mPln, 0.5, Math.PI).ToNurbsCurve();
    semiCircle.Rebuild(6, 1, false).TryGetPolyline(out Polyline polyCrv);

    activeOrgan = polyCrv.Duplicate();
    var outPolyPts = activeOrgan.GetRange(1, activeOrgan.Count - 2);
    outPolyPts.Reverse();

    var outPolyPtsTranslated = new List<Point3d>();
    foreach (var pt in outPolyPts) {
      var xTrans = Transform.Translation(0.7 * (pt - mPln.Origin));
      pt.Transform(xTrans);
      outPolyPtsTranslated.Add(pt);
    }

    activeOrgan.AddRange(outPolyPtsTranslated);
    activeOrgan.Add(activeOrgan[0]);

    baseOrgan = polyCrv.Duplicate();
    var downPt = mPln.Origin - 7 * mPln.YAxis;
    baseOrgan.Add(downPt);
    baseOrgan.Add(baseOrgan[0]);
  }

  protected override void SolveInstance(IGH_DataAccess DA) {
    base.GetInputs(DA, false);

    prepareGeo();
    base.prepareParam();

    var geoCol = new List<Curve>() { mGeo };
    var exiOrganLst = new List<Curve>();
    var newOrganLst = new List<Curve>();
    var exiGrassLst = new List<Line>();
    var newGrassLst = new List<Line>();
    var rootLst = new List<Line>();

    // Find the highest Y value in outPoly (relative to mPln)
    double maxY = double.MinValue;
    int maxYIndex = -1;
    for (int i = 0; i < activeOrgan.Count; i++) {
      // Project point to plane and get Y coordinate
      var pt = activeOrgan[i];
      mPln.ClosestParameter(pt, out double u, out double v);
      var localPt = mPln.PointAt(u, v) - mPln.Origin;
      double y = localPt * mPln.YAxis;
      if (y > maxY) {
        maxY = y;
        maxYIndex = i;
      }
    }

    // Calculate translation vector to move highest Y to origin.Y (downwards)
    if (maxYIndex >= 0) {
      var highestPt = activeOrgan[maxYIndex];
      var vecToOrigin = mPln.Origin - highestPt;
      // Only move in Y direction of the plane
      var yOffset = (highestPt - mPln.Origin) * mPln.YAxis;
      var translation = -yOffset * mPln.YAxis;
      var trans = Transform.Translation(translation);
      baseOrgan.Transform(trans);
      activeOrgan.Transform(trans);
    }

    // Now scale as before
    var xScale = Transform.Scale(mPln.Origin, mScale);
    baseOrgan.Transform(xScale);
    activeOrgan.Transform(xScale);

    for (int i = 0; i < mPhase; i++) {
      xScale = Transform.Scale(mPln.Origin, 1.15);
      baseOrgan.Transform(xScale);
      activeOrgan.Transform(xScale);
    }

    // Global root/Grass build based on active state
    exiOrganLst.Add(baseOrgan.ToPolylineCurve());
    if (mActive) {
      // draw the grass of active state
      newOrganLst.Add(activeOrgan.ToPolylineCurve());
    }

    var topPt = activeOrgan.ClosestPoint(mPln.Origin);

    var grass0 = DrawGrassOrRoot(topPt, mPln.YAxis, 2, mScale, mRadius * 2, 20);
    newGrassLst.AddRange(grass0);

    var grass1 = DrawGrassOrRoot(topPt, mPln.YAxis, 2, mScale, mRadius * 10, 5);
    exiGrassLst.AddRange(grass1);

    // for root generate
    centerLine = new Line(mPln.Origin, baseOrgan[baseOrgan.Count - 2]).ToNurbsCurve();
    centerLine.Domain = new Interval(0, 1);

    // !R oot on the existing part of tapRoot
    var pt0 = centerLine.PointAtNormalizedLength(0.5);
    var pt1 = centerLine.PointAtNormalizedLength(0.75);

    // For each of pt0 and pt1, draw two straight lines representing roots, pointing downwards
    // (+/- xAxis + yAxis)
    Vector3d[] rootDirs = { (-mPln.XAxis - 2 * mPln.YAxis), (mPln.XAxis - 2 * mPln.YAxis) };
    // Normalize rootDirs
    for (int i = 0; i < rootDirs.Length; i++) {
      rootDirs[i] = rootDirs[i];
      rootDirs[i].Unitize();
    }
    double rootLen = mRadius * 3.5 * mScale;

    foreach (var pt in new[] { pt0, pt1 }) {
      foreach (var dir in rootDirs) {
        var rootLine = new Line(pt, pt + dir * rootLen);
        rootLst.Add(rootLine);
      }
    }

    if (!mActive) {
      newOrganLst.Clear();
      newGrassLst.Clear();
      exiGrassLst.Clear();
    }

    DA.SetDataList("ExistingOrgan", exiOrganLst);
    DA.SetDataList("NewOrgan", newOrganLst);
    DA.SetDataList("ExistingGrassyPart", exiGrassLst);
    DA.SetDataList("NewGrassyPart", newGrassLst);
    DA.SetDataList("RootPart", rootLst);
    base.SetOutputs(DA);
  }
}

/// <summary>
/// Organ Type: MultiRoot
/// </summary>
public class BALorganMultiRoot : BALorganBase {
  public BALorganMultiRoot()
      : base("Organ_MultiRoot",
             "balMultiRoot",
             "Organ of resistance -- 'Multi Root.'",
             "BAL",
             "04::organ") {
    mHorizontalScale = 2;
    mDisSurfaceRatio = 1;
  }

  protected override System.Drawing.Bitmap Icon => Properties.Resources.balOrganMultiRoot;
  public override Guid ComponentGuid => new Guid("9e0f6b8c-3fb4-430e-88c2-063855a179d1");
  public override GH_Exposure Exposure => GH_Exposure.primary;

  List<Curve> baseOrgan = new List<Curve>();
  List<Curve> centerLine = new List<Curve>();
  Polyline activeOrgan = null;

  protected override void RegisterInputParams(GH_InputParamManager pManager) {
    pManager.AddPlaneParameter(
        "Plane", "pln", "Base plane to draw the organ.", GH_ParamAccess.item);
    // pManager.AddIntegerParameter("Base Number", "num", "Number of the organ in the initial
    // phase.", GH_ParamAccess.item, 3);
    pManager.AddIntegerParameter("Phase", "phase", "Phase of the organ.", GH_ParamAccess.item, 1);
    pManager.AddNumberParameter("Scale", "s", "Scale of the organ.", GH_ParamAccess.item, 1.0);
    // pManager.AddBooleanParameter("Symmetric", "sym", "Symmetric or not.", GH_ParamAccess.item,
    // true);
  }

  protected override void RegisterOutputParams(GH_OutputParamManager pManager) {
    pManager.AddTextParameter(
        "State", "state", "State of the organ (active or inactive).", GH_ParamAccess.item);
    pManager.AddCurveParameter("ExistingOrgan",
                               "exiOrg",
                               "Existing organs from current or previous years.",
                               GH_ParamAccess.list);
    pManager.AddCurveParameter(
        "NewOrgan", "newOrg", "New organs from the current year.", GH_ParamAccess.list);
    pManager.AddLineParameter("ExistingGrassyPart",
                              "exiGrass",
                              "Existing grassy part of the organ.",
                              GH_ParamAccess.list);
    pManager.AddLineParameter(
        "NewGrassyPart", "newGrass", "Newly grown grassy part of the organ.", GH_ParamAccess.list);
    pManager.AddLineParameter("RootPart", "Root", "Root of the organ.", GH_ParamAccess.list);
  }

  protected override void prepareGeo() {
    mDisSurfaceRatio = 0.5;
    activeOrgan = null;

    // Parameters for leaf shape
    int leafCount = 4;
    double leafLength = 10.0 * mScale;
    double leafWidth = 1.5 * mScale;
    double angleStep = Math.PI / (leafCount + 1);

    var origin = mPln.Origin;
    var yDir = -mPln.YAxis;
    var xDir = mPln.XAxis;

    List<Curve> leaves = new List<Curve>();
    centerLine.Clear();

    for (int i = 0; i < leafCount; i++) {
      double angle = (i + 1) * angleStep;

      // Rotate the center direction for each leaf
      Vector3d dir = mPln.XAxis;
      dir.Rotate(-angle, mPln.ZAxis);
      var perpDir = dir;
      perpDir.Rotate(Math.PI * 0.5, mPln.ZAxis);

      // Control points for the leaf
      List<Point3d> pts = new List<Point3d>();
      pts.Add(origin);  // start at origin

      // First control point: a bit outwards, close to origin
      pts.Add(origin + dir * (leafLength * 0.5) + perpDir * (leafWidth * 0.4));

      // Second control point: farthest point, tip of the leaf
      double tipLength = leafLength;
      if (i == 0 || i == leafCount - 1) {
        tipLength *= 0.7;  // Make first and last leaves shorter
      }
      pts.Add(origin + dir * tipLength);

      // Third control point: symmetric to first, but mirrored
      pts.Add(origin + dir * (leafLength * 0.5) - perpDir * (leafWidth * 0.4));

      // End at origin
      pts.Add(origin);

      var nurbs = NurbsCurve.Create(false, 3, pts);
      leaves.Add(nurbs);
      centerLine.Add(new Line(mPln.Origin, nurbs.PointAtNormalizedLength(0.5)).ToNurbsCurve());
    }

    // Store the leaves as baseOrgan
    baseOrgan = leaves;

    // --- "Hat" shape at the top ---

    // Get the centerline of the first and last leaves (the line from origin to tip)
    // Use 0.3 location along the centerline for both
    Point3d ptA = origin;
    Point3d ptB = origin;
    if (leaves.Count >= 2) {
      // First leaf
      var firstLeaf = leaves[0];
      var firstTip = firstLeaf.PointAtNormalizedLength(0.5);
      ptA = centerLine[0].PointAtNormalizedLength(0.3);

      // Last leaf
      var lastLeaf = leaves[leaves.Count - 1];
      var lastTip = lastLeaf.PointAtNormalizedLength(0.5);
      var lastCenterline = new Line(origin, lastTip).ToNurbsCurve();
      ptB = centerLine[centerLine.Count - 1].PointAtNormalizedLength(0.3);
    }

    var hatArc = new Arc(ptA, mPln.Origin + 0.5 * mPln.YAxis, ptB).ToNurbsCurve();

    var hatPoly = hatArc.Rebuild(7, 1, true).TryGetPolyline(out Polyline resPoly);
    // Build the "hat" as a closed polyline, symmetric on yAxis
    double hatHeight = leafLength * 0.18;
    var hatBottom = origin - mPln.YAxis * hatHeight * 0.2;

    resPoly.Add(hatBottom);
    resPoly.Add(ptA);

    // Add the hat as the first element of baseOrgan
    activeOrgan = resPoly;
  }

  protected override void SolveInstance(IGH_DataAccess DA) {
    base.GetInputs(DA, false);

    prepareGeo();
    base.prepareParam();

    var geoCol = new List<Curve>() { mGeo };
    var exiOrganLst = new List<Curve>();
    var newOrganLst = new List<Curve>();
    var exiGrassLst = new List<Line>();
    var newGrassLst = new List<Line>();
    var rootLst = new List<Line>();

    // Find the highest Y value in outPoly (relative to mPln)
    double maxY = double.MinValue;
    int maxYIndex = -1;
    for (int i = 0; i < activeOrgan.Count; i++) {
      // Project point to plane and get Y coordinate
      var pt = activeOrgan[i];
      mPln.ClosestParameter(pt, out double u, out double v);
      var localPt = mPln.PointAt(u, v) - mPln.Origin;
      double y = localPt * mPln.YAxis;
      if (y > maxY) {
        maxY = y;
        maxYIndex = i;
      }
    }

    // Now scale as before
    var xScale = Transform.Scale(mPln.Origin, mScale);
    foreach (var crv in baseOrgan) {
      crv.Transform(xScale);
    }
    foreach (var crv in centerLine) {
      crv.Transform(xScale);
    }
    activeOrgan.Transform(xScale);

    for (int i = 0; i < mPhase; i++) {
      xScale = Transform.Scale(mPln.Origin, 1.15);
      foreach (var crv in baseOrgan) {
        crv.Transform(xScale);
      }

      foreach (var crv in centerLine) {
        crv.Transform(xScale);
      }

      activeOrgan.Transform(xScale);
    }

    // Calculate translation vector to move highest Y to origin.Y (downwards)
    if (maxYIndex >= 0) {
      var highestPt = activeOrgan[maxYIndex];
      var vecToOrigin = mPln.Origin - highestPt;
      // Only move in Y direction of the plane
      var yOffset = (highestPt - mPln.Origin) * mPln.YAxis;
      var translation = -yOffset * mPln.YAxis;

      var trans = Transform.Translation(translation);

      foreach (var crv in centerLine) {
        crv.Transform(trans);
      }
      foreach (var crv in baseOrgan) {
        crv.Transform(trans);
      }
      activeOrgan.Transform(trans);
    }

    // Global root/Grass build based on active state
    exiOrganLst.AddRange(baseOrgan);
    if (mActive) {
      // draw the grass of active state
      newOrganLst.Add(activeOrgan.ToPolylineCurve());
    }

    var topPt = activeOrgan.ClosestPoint(mPln.Origin);

    var grass0 = DrawGrassOrRoot(topPt, mPln.YAxis, 2, mScale, mRadius * 2, 20);
    newGrassLst.AddRange(grass0);

    var grass1 = DrawGrassOrRoot(topPt, mPln.YAxis, 2, mScale, mRadius * 10, 5);
    exiGrassLst.AddRange(grass1);

    // for root generate
    // !R oot on the existing part of tapRoot
    var pt0 = centerLine[1].ToNurbsCurve().PointAtNormalizedLength(0.6);
    var pt1 = centerLine[2].ToNurbsCurve().PointAtNormalizedLength(0.6);

    // For each of pt0 and pt1, draw two straight lines representing roots, pointing downwards
    // (+/- xAxis + yAxis)
    Vector3d[] rootDirs = { (-mPln.XAxis - mPln.YAxis), (mPln.XAxis - mPln.YAxis) };
    // Normalize rootDirs
    double rootLen = mRadius * 10 * mScale;

    var rootLine0 = new Line(pt0, pt0 + rootDirs[1] * rootLen);
    var rootLine1 = new Line(pt1, pt1 + rootDirs[0] * rootLen);
    rootLst.Add(rootLine0);
    rootLst.Add(rootLine1);

    if (!mActive) {
      newOrganLst.Clear();
      newGrassLst.Clear();
      exiGrassLst.Clear();
    }

    exiOrganLst = baseOrgan;
    newOrganLst.Add(activeOrgan.ToNurbsCurve());

    if (!mActive) {
      newOrganLst.Clear();
      newGrassLst.Clear();
      exiGrassLst.Clear();
    }

    DA.SetDataList("ExistingOrgan", exiOrganLst);
    DA.SetDataList("NewOrgan", newOrganLst);
    DA.SetDataList("ExistingGrassyPart", exiGrassLst);
    DA.SetDataList("NewGrassyPart", newGrassLst);
    DA.SetDataList("RootPart", rootLst);
    base.SetOutputs(DA);
  }
}

/// <summary>
/// Organ Type: Bulb
/// </summary>
public class BALorganBulb : BALorganBase {
  public BALorganBulb()
      : base("Organ_Bulb", "balBulb", "Organ of resistance -- 'Bulb.'", "BAL", "04::organ") {
    mHorizontalScale = 2;
    mDisSurfaceRatio = 1;
  }

  protected override System.Drawing.Bitmap Icon => Properties.Resources.balOrganBulb;
  public override Guid ComponentGuid => new Guid("41A466A0-A800-4DC3-9B2B-D26906D390C2");
  public override GH_Exposure Exposure => GH_Exposure.primary;

  List<Curve> baseOrgan = null;
  Point3d mAnchorPt = new Point3d();

  protected override void RegisterInputParams(GH_InputParamManager pManager) {
    pManager.AddPlaneParameter(
        "Plane", "pln", "Base plane to draw the organ.", GH_ParamAccess.item);
    // pManager.AddIntegerParameter("Base Number", "num", "Number of the organ in the initial
    // phase.", GH_ParamAccess.item, 3);
    pManager.AddIntegerParameter("Phase", "phase", "Phase of the organ.", GH_ParamAccess.item, 1);
    pManager.AddNumberParameter("Scale", "s", "Scale of the organ.", GH_ParamAccess.item, 1.0);
    // pManager.AddBooleanParameter("Symmetric", "sym", "Symmetric or not.", GH_ParamAccess.item,
    // true);
  }

  protected override void RegisterOutputParams(GH_OutputParamManager pManager) {
    pManager.AddTextParameter(
        "State", "state", "State of the organ (active or inactive).", GH_ParamAccess.item);
    pManager.AddCurveParameter("ExistingOrgan",
                               "exiOrg",
                               "Existing organs from current or previous years.",
                               GH_ParamAccess.list);
    pManager.AddCurveParameter(
        "NewOrgan", "newOrg", "New organs from the current year.", GH_ParamAccess.list);
    pManager.AddLineParameter("ExistingGrassyPart",
                              "exiGrass",
                              "Existing grassy part of the organ.",
                              GH_ParamAccess.list);
    pManager.AddLineParameter(
        "NewGrassyPart", "newGrass", "Newly grown grassy part of the organ.", GH_ParamAccess.list);
    pManager.AddLineParameter("RootPart", "Root", "Root of the organ.", GH_ParamAccess.list);
  }

  protected override void prepareGeo() {
    mDisSurfaceRatio = 0.5;

    var origin = mPln.Origin;
    List<Point3d> pts = new List<Point3d>();

    // Create control points for a bulb shape
    mRadius = 2.0;
    double tipHeight = 1.2;  // Additional height for the tip

    // Create points around an ellipse with a pointed top
    int numPoints = 8;  // More points for a smoother curve
    for (int i = 0; i <= numPoints; i++) {
      double angle = 2.0 * Math.PI * i / numPoints;

      // For the top point, create a sharper tip
      double r = (Math.Abs(angle) % (Math.PI * 2) < 0.1)
                     ? mRadius + tipHeight
                     : mRadius * Math.Sin(angle) * Math.Sin(angle) +
                           mRadius * Math.Cos(angle) * Math.Cos(angle);

      // Calculate position - make the bulb point upward (along -Y axis)
      double x = r * Math.Sin(angle);
      double y = -r * Math.Cos(angle);  // Negative to point upward

      pts.Add(new Point3d(origin.X + x, origin.Y + y, origin.Z));
    }

    mAnchorPt = pts[numPoints / 2];

    mGeo = NurbsCurve.Create(true, 3, pts);
    var xform = Transform.Rotation(Math.PI, mPln.ZAxis, mPln.Origin);
    mGeo.Transform(xform);
    mAnchorPt.Transform(xform);

    // Calculate translation vector to move the top point to the origin
    Vector3d translation = -(mPln.Origin - pts[0]);
    mGeo.Translate(translation);
    mAnchorPt += translation;

    baseOrgan = new List<Curve>() { mGeo };
  }

  protected override void SolveInstance(IGH_DataAccess DA) {
    base.GetInputs(DA, false);

    prepareGeo();
    base.prepareParam();

    var exiOrganLst = new List<Curve>();
    var newOrganLst = new List<Curve>();
    var exiGrassLst = new List<Line>();
    var newGrassLst = new List<Line>();
    var rootLst = new List<Line>();

    // Now scale as before
    var xScale = Transform.Scale(mPln.Origin, mScale);
    foreach (var crv in baseOrgan) {
      crv.Transform(xScale);
    }
    mAnchorPt.Transform(xScale);

    // Global root/Grass build based on active state
    exiOrganLst.AddRange(baseOrgan);

    // new Bulb shape, manually adjusted
    List<Point3d> dropPts = new List<Point3d>();
    dropPts.Add(mAnchorPt);

    var midPt = 0.5 * (mAnchorPt + mPln.Origin);
    dropPts.Add(midPt + mRadius * (1.1 * mPln.XAxis - 0.7 * mPln.YAxis) * mScale);

    dropPts.Add(midPt + mRadius * (mPln.XAxis + 0.1 * mPln.YAxis) * mScale);
    dropPts.Add(midPt + mRadius * (1.5 * mPln.XAxis + 0.5 * mPln.YAxis) * mScale);  // top pt
    dropPts.Add(midPt + mRadius * (2.0 * mPln.XAxis + 0.1 * mPln.YAxis) * mScale);
    dropPts.Add(midPt + mRadius * (1.8 * mPln.XAxis - 0.9 * mPln.YAxis) * mScale);

    var dropCurve = NurbsCurve.Create(true, 3, dropPts);

    var mirror = Transform.Mirror(mPln.Origin, mPln.XAxis);

    var mirrorCrv = dropCurve.Duplicate() as NurbsCurve;
    mirrorCrv.Transform(mirror);

    var grassAnchor = dropPts[3];
    var grassAnchorMirror = grassAnchor;
    grassAnchorMirror.Transform(mirror);

    // Only add it to newOrganLst if the organ is active
    if (mActive) {
      newOrganLst.Add(dropCurve);
      if (mPhase >= 3)
        newOrganLst.Add(mirrorCrv);
    }

    // grass part
    var grassNew = DrawGrassOrRoot(grassAnchor, mPln.YAxis, 2, mScale, mRadius, 20);
    newGrassLst.AddRange(grassNew);
    var grassNewMirror = DrawGrassOrRoot(grassAnchorMirror, mPln.YAxis, 2, mScale, mRadius, 20);
    newGrassLst.AddRange(grassNewMirror);

    var grass1 = DrawGrassOrRoot(mPln.Origin, mPln.YAxis, 2, mScale, mRadius * 10, 5);
    exiGrassLst.AddRange(grass1);

    // For the bottom PT, draw two straight lines representing roots, pointing downwards (+/-
    // xAxis + yAxis)
    var rootL = DrawGrassOrRoot(mAnchorPt, -mPln.YAxis, 3, mScale, mRadius * 3, 15);
    rootLst.AddRange(rootL);

    if (!mActive) {
      newOrganLst.Clear();
      newGrassLst.Clear();
      exiGrassLst.Clear();
    }

    exiOrganLst = baseOrgan;

    DA.SetDataList("ExistingOrgan", exiOrganLst);
    DA.SetDataList("NewOrgan", newOrganLst);
    DA.SetDataList("ExistingGrassyPart", exiGrassLst);
    DA.SetDataList("NewGrassyPart", newGrassLst);
    DA.SetDataList("RootPart", rootLst);
    base.SetOutputs(DA);
  }
}

/// <summary>
/// Organ Type: Stem Tuber
/// </summary>
public class BALorganStemTuber : BALorganBase {
  public BALorganStemTuber()
      : base("Organ_StemTuber",
             "balStemTuber",
             "Organ of resistance -- 'Stem Tuber.'",
             "BAL",
             "04::organ") {
    mHorizontalScale = 2;
    mDisSurfaceRatio = 1;
  }

  protected override System.Drawing.Bitmap Icon => Properties.Resources.balOrganStemTuber;
  public override Guid ComponentGuid => new Guid("DC1E7683-80E1-4C62-B03C-F43A1FAF6F0D");
  public override GH_Exposure Exposure => GH_Exposure.primary;

  List<Curve> baseOrgan = null;
  Point3d mAnchorPt = new Point3d();

  protected override void RegisterInputParams(GH_InputParamManager pManager) {
    pManager.AddPlaneParameter(
        "Plane", "pln", "Base plane to draw the organ.", GH_ParamAccess.item);
    // pManager.AddIntegerParameter("Base Number", "num", "Number of the organ in the initial
    // phase.", GH_ParamAccess.item, 3);
    pManager.AddIntegerParameter("Phase", "phase", "Phase of the organ.", GH_ParamAccess.item, 1);
    pManager.AddNumberParameter("Scale", "s", "Scale of the organ.", GH_ParamAccess.item, 1.0);
    // pManager.AddBooleanParameter("Symmetric", "sym", "Symmetric or not.", GH_ParamAccess.item,
    // true);
  }

  protected override void RegisterOutputParams(GH_OutputParamManager pManager) {
    pManager.AddTextParameter(
        "State", "state", "State of the organ (active or inactive).", GH_ParamAccess.item);
    pManager.AddCurveParameter("ExistingOrgan",
                               "exiOrg",
                               "Existing organs from current or previous years.",
                               GH_ParamAccess.list);
    pManager.AddCurveParameter(
        "NewOrgan", "newOrg", "New organs from the current year.", GH_ParamAccess.list);
    pManager.AddLineParameter("ExistingGrassyPart",
                              "exiGrass",
                              "Existing grassy part of the organ.",
                              GH_ParamAccess.list);
    pManager.AddLineParameter(
        "NewGrassyPart", "newGrass", "Newly grown grassy part of the organ.", GH_ParamAccess.list);
    pManager.AddLineParameter("RootPart", "Root", "Root of the organ.", GH_ParamAccess.list);
  }

  protected override void prepareGeo() {
    mDisSurfaceRatio = 0.5;

    var origin = mPln.Origin;
    List<Point3d> pts = new List<Point3d>();

    // Create control points for a bulb shape
    mRadius = 2.0;
    double tipHeight = 1.2;  // Additional height for the tip

    // Create points around an ellipse with a pointed top
    int numPoints = 8;  // More points for a smoother curve
    for (int i = 0; i <= numPoints; i++) {
      double angle = 2.0 * Math.PI * i / numPoints;

      // For the top point, create a sharper tip
      double r = (Math.Abs(angle) % (Math.PI * 2) < 0.1)
                     ? mRadius + tipHeight
                     : mRadius * Math.Sin(angle) * Math.Sin(angle) +
                           mRadius * Math.Cos(angle) * Math.Cos(angle);

      // Calculate position - make the bulb point upward (along -Y axis)
      double x = r * Math.Sin(angle);
      double y = -r * Math.Cos(angle);  // Negative to point upward

      pts.Add(new Point3d(origin.X + x, origin.Y + y, origin.Z));
    }

    mAnchorPt = pts[numPoints / 2];

    mGeo = NurbsCurve.Create(true, 3, pts);
    var xform = Transform.Rotation(Math.PI, mPln.ZAxis, mPln.Origin);
    mGeo.Transform(xform);
    mAnchorPt.Transform(xform);

    // Calculate translation vector to move the top point to the origin
    Vector3d translation = -(mPln.Origin - pts[0]);
    mGeo.Translate(translation);
    mAnchorPt += translation;

    baseOrgan = new List<Curve>() { mGeo };
  }

  protected override void SolveInstance(IGH_DataAccess DA) {
    base.GetInputs(DA, false);

    prepareGeo();
    base.prepareParam();

    var exiOrganLst = new List<Curve>();
    var newOrganLst = new List<Curve>();
    var exiGrassLst = new List<Line>();
    var newGrassLst = new List<Line>();
    var rootLst = new List<Line>();

    // Now scale as before
    var xScale = Transform.Scale(mPln.Origin, mScale);
    foreach (var crv in baseOrgan) {
      crv.Transform(xScale);
    }

    // Global root/Grass build based on active state
    exiOrganLst.AddRange(baseOrgan);

    var grass0 = DrawGrassOrRoot(mPln.Origin, mPln.YAxis, 2, mScale, mRadius, 20);
    newGrassLst.AddRange(grass0);

    var grass1 = DrawGrassOrRoot(mPln.Origin, mPln.YAxis, 2, mScale, mRadius * 10, 5);
    exiGrassLst.AddRange(grass1);

    // For the bottom PT, draw two straight lines representing roots, pointing downwards (+/-
    // xAxis + yAxis)
    var rootL = DrawGrassOrRoot(mAnchorPt, -mPln.YAxis, 3, mScale, mRadius * 3, 15);
    rootLst.AddRange(rootL);

    if (!mActive) {
      newOrganLst.Clear();
      newGrassLst.Clear();
      exiGrassLst.Clear();
    }

    exiOrganLst = baseOrgan;

    DA.SetDataList("ExistingOrgan", exiOrganLst);
    DA.SetDataList("NewOrgan", newOrganLst);
    DA.SetDataList("ExistingGrassyPart", exiGrassLst);
    DA.SetDataList("NewGrassyPart", newGrassLst);
    DA.SetDataList("RootPart", rootLst);
    base.SetOutputs(DA);
  }
}

/// <summary>
/// Organ Type: Hidden-Reserved-Organ
/// </summary>
public class BALorganHiddenReserved : BALorganBase {
  public BALorganHiddenReserved()
      : base("Organ_HiddenReserved",
             "balHiddenReserved",
             "Organ of resistance -- 'Hidden Reserved Organ.'",
             "BAL",
             "04::organ") {
    mHorizontalScale = 2;
    mDisSurfaceRatio = 1;
  }

  protected override System.Drawing.Bitmap Icon => Properties.Resources.balOrganHiddenReserved;
  public override Guid ComponentGuid => new Guid("424C8DD2-8568-4B5A-89E7-3D27659415EC");
  public override GH_Exposure Exposure => GH_Exposure.primary;

  Polyline baseOrgan = new Polyline();
  Polyline activeOrgan = new Polyline();

  protected override void RegisterInputParams(GH_InputParamManager pManager) {
    pManager.AddPlaneParameter(
        "Plane", "pln", "Base plane to draw the organ.", GH_ParamAccess.item);
    // pManager.AddIntegerParameter("Base Number", "num", "Number of the organ in the initial
    // phase.", GH_ParamAccess.item, 3);
    pManager.AddIntegerParameter("Phase", "phase", "Phase of the organ.", GH_ParamAccess.item, 1);
    pManager.AddNumberParameter("Scale", "s", "Scale of the organ.", GH_ParamAccess.item, 1.0);
    // pManager.AddBooleanParameter("Symmetric", "sym", "Symmetric or not.", GH_ParamAccess.item,
    // true);
  }

  protected override void RegisterOutputParams(GH_OutputParamManager pManager) {
    pManager.AddTextParameter(
        "State", "state", "State of the organ (active or inactive).", GH_ParamAccess.item);
    pManager.AddCurveParameter("ExistingOrgan",
                               "exiOrg",
                               "Existing organs from current or previous years.",
                               GH_ParamAccess.list);
    pManager.AddCurveParameter(
        "NewOrgan", "newOrg", "New organs from the current year.", GH_ParamAccess.list);
    pManager.AddLineParameter("ExistingGrassyPart",
                              "exiGrass",
                              "Existing grassy part of the organ.",
                              GH_ParamAccess.list);
    pManager.AddLineParameter(
        "NewGrassyPart", "newGrass", "Newly grown grassy part of the organ.", GH_ParamAccess.list);
    pManager.AddLineParameter("RootPart", "Root", "Root of the organ.", GH_ParamAccess.list);
  }

  protected override void prepareGeo() {
    mDisSurfaceRatio = 0.5;
    mRadius = 0.5;

    // compose inner semi-circle of tapRoot's top
    var circle = new Circle(mPln, mRadius).ToNurbsCurve();
    circle.Rebuild(12, 1, false).TryGetPolyline(out Polyline polyCrv);

    var semiCircle = new Arc(mPln, mRadius, Math.PI).ToNurbsCurve();
    semiCircle.Rebuild(6, 1, false).TryGetPolyline(out activeOrgan);

    var outPolyPts = activeOrgan.GetRange(1, activeOrgan.Count - 2);
    outPolyPts.Reverse();

    var outPolyPtsTranslated = new List<Point3d>();
    foreach (var pt in outPolyPts) {
      var xTrans = Transform.Translation(0.7 * (pt - mPln.Origin));
      pt.Transform(xTrans);
      outPolyPtsTranslated.Add(pt);
    }

    activeOrgan.AddRange(outPolyPtsTranslated);
    activeOrgan.Add(activeOrgan[0]);

    baseOrgan = polyCrv.Duplicate();
    mGeo = circle;
  }

  protected override void SolveInstance(IGH_DataAccess DA) {
    base.GetInputs(DA, false);

    prepareGeo();
    base.prepareParam();

    var geoCol = new List<Curve>() { mGeo };
    var exiOrganLst = new List<Curve>();
    var newOrganLst = new List<Curve>();
    var exiGrassLst = new List<Line>();
    var newGrassLst = new List<Line>();
    var rootLst = new List<Line>();

    // Find the highest Y value in outPoly (relative to mPln)
    double maxY = double.MinValue;
    int maxYIndex = -1;
    for (int i = 0; i < activeOrgan.Count; i++) {
      // Project point to plane and get Y coordinate
      var pt = activeOrgan[i];
      mPln.ClosestParameter(pt, out double u, out double v);
      var localPt = mPln.PointAt(u, v) - mPln.Origin;
      double y = localPt * mPln.YAxis;
      if (y > maxY) {
        maxY = y;
        maxYIndex = i;
      }
    }

    // Calculate translation vector to move highest Y to origin.Y (downwards)
    if (maxYIndex >= 0) {
      var highestPt = activeOrgan[maxYIndex];
      var vecToOrigin = mPln.Origin - highestPt;
      // Only move in Y direction of the plane
      var yOffset = (highestPt - mPln.Origin) * mPln.YAxis;
      var translation = -yOffset * mPln.YAxis;
      var trans = Transform.Translation(translation);
      baseOrgan.Transform(trans);
      activeOrgan.Transform(trans);
    }

    // Now scale as before
    var xScale = Transform.Scale(mPln.Origin, mScale);
    baseOrgan.Transform(xScale);
    activeOrgan.Transform(xScale);

    for (int i = 0; i < mPhase; i++) {
      xScale = Transform.Scale(mPln.Origin, 1.15);
      baseOrgan.Transform(xScale);
      activeOrgan.Transform(xScale);
    }

    // Global root/Grass build based on active state
    exiOrganLst.Add(baseOrgan.ToPolylineCurve());
    if (mActive) {
      // draw the grass of active state
      newOrganLst.Add(activeOrgan.ToPolylineCurve());
    }

    var topPt = activeOrgan.ClosestPoint(mPln.Origin);

    var grass0 = DrawGrassOrRoot(topPt, mPln.YAxis, 2, mScale, mRadius * 4, 20);
    newGrassLst.AddRange(grass0);

    var grass1 = DrawGrassOrRoot(topPt, mPln.YAxis, 2, mScale, mRadius * 20, 5);
    exiGrassLst.AddRange(grass1);

    // !R oot on the existing part of tapRoot
    var botPt = baseOrgan.ToNurbsCurve().PointAtNormalizedLength(0.75);

    // For the bottom PT, draw two straight lines representing roots, pointing downwards (+/-
    // xAxis + yAxis)
    var rootL = DrawGrassOrRoot(botPt, -mPln.YAxis, 3, mScale, mRadius * 6);
    rootLst.AddRange(rootL);

    if (!mActive) {
      newOrganLst.Clear();
      newGrassLst.Clear();
      exiGrassLst.Clear();
    }

    DA.SetDataList("ExistingOrgan", exiOrganLst);
    DA.SetDataList("NewOrgan", newOrganLst);
    DA.SetDataList("ExistingGrassyPart", exiGrassLst);
    DA.SetDataList("NewGrassyPart", newGrassLst);
    DA.SetDataList("RootPart", rootLst);
    base.SetOutputs(DA);
  }
}

/// <summary>
/// Organ Type: Succulent Plant
/// Fleshy basal leaves are a characteristic feature of succulent plants
/// </summary>
public class BALorganSucculentPlant : BALorganBase {
  public BALorganSucculentPlant()
      : base("Organ_SucculentPlant",
             "balSucculentPlant",
             "Organ of resistance -- 'Succulent Plant.'",
             "BAL",
             "04::organ") {
    mHorizontalScale = 2;
    mDisSurfaceRatio = 1;
  }

  protected override System.Drawing.Bitmap Icon => Properties.Resources.balOrganSucculentPlant;
  public override Guid ComponentGuid => new Guid("0E82D584-AF74-4795-8EFF-3A4924D7132F");
  public override GH_Exposure Exposure => GH_Exposure.primary;

  List<Curve> baseOrgan = null;

  protected override void RegisterInputParams(GH_InputParamManager pManager) {
    pManager.AddPlaneParameter(
        "Plane", "pln", "Base plane to draw the organ.", GH_ParamAccess.item);
    // pManager.AddIntegerParameter("Base Number", "num", "Number of the organ in the initial
    // phase.", GH_ParamAccess.item, 3);
    pManager.AddIntegerParameter("Phase", "phase", "Phase of the organ.", GH_ParamAccess.item, 1);
    pManager.AddNumberParameter("Scale", "s", "Scale of the organ.", GH_ParamAccess.item, 1.0);
    // pManager.AddBooleanParameter("Symmetric", "sym", "Symmetric or not.", GH_ParamAccess.item,
    // true);
  }

  protected override void RegisterOutputParams(GH_OutputParamManager pManager) {
    pManager.AddTextParameter(
        "State", "state", "State of the organ (active or inactive).", GH_ParamAccess.item);
    pManager.AddCurveParameter("ExistingOrgan",
                               "exiOrg",
                               "Existing organs from current or previous years.",
                               GH_ParamAccess.list);
    pManager.AddCurveParameter(
        "NewOrgan", "newOrg", "New organs from the current year.", GH_ParamAccess.list);
    pManager.AddLineParameter("ExistingGrassyPart",
                              "exiGrass",
                              "Existing grassy part of the organ.",
                              GH_ParamAccess.list);
    pManager.AddLineParameter(
        "NewGrassyPart", "newGrass", "Newly grown grassy part of the organ.", GH_ParamAccess.list);
    pManager.AddLineParameter("RootPart", "Root", "Root of the organ.", GH_ParamAccess.list);
  }

  protected override void prepareGeo() {
    mDisSurfaceRatio = 0.5;

    // Parameters for leaf shape
    double leafLength = 5.0 * mScale;
    double leafWidth = 2 * mScale;
    double angle = Math.PI * 0.2;  // wider angle between leaves

    var origin = mPln.Origin;

    // Build the first leaf (right side)
    Vector3d dir = mPln.XAxis;
    dir.Rotate(angle, mPln.ZAxis);
    Vector3d perpDir = dir;
    perpDir.Rotate(Math.PI * 0.5, mPln.ZAxis);

    // Control points for a sharper tip
    List<Point3d> pts = new List<Point3d>();
    pts.Add(origin);  // start at origin
    pts.Add(origin + dir * (leafLength * 0.25) + perpDir * (leafWidth * 0.5));
    pts.Add(origin + dir * (leafLength * 1.1));  // sharper, longer tip
    pts.Add(origin + dir * (leafLength * 0.25) - perpDir * (leafWidth * 0.5));
    pts.Add(origin);

    mGeo = NurbsCurve.Create(false, 3, pts);

    // Mirror the first leaf to create the second (left side)
    var mirrorXform = Transform.Mirror(mPln.Origin, mPln.XAxis);
    var mGeoMirrored = mGeo.DuplicateCurve();
    mGeoMirrored.Transform(mirrorXform);

    baseOrgan = new List<Curve>() { mGeo, mGeoMirrored };
  }

  protected override void SolveInstance(IGH_DataAccess DA) {
    base.GetInputs(DA, false);

    prepareGeo();
    base.prepareParam();

    var exiOrganLst = new List<Curve>();
    var newOrganLst = new List<Curve>();
    var exiGrassLst = new List<Line>();
    var newGrassLst = new List<Line>();
    var rootLst = new List<Line>();

    // Now scale as before
    var xScale = Transform.Scale(mPln.Origin, mScale);
    foreach (var crv in baseOrgan) {
      crv.Transform(xScale);
    }

    // Global root/Grass build based on active state
    exiOrganLst.AddRange(baseOrgan);

    var grass0 = DrawGrassOrRoot(mPln.Origin, mPln.YAxis, 2, mScale, mRadius * 3, 20);
    newGrassLst.AddRange(grass0);

    var grass1 = DrawGrassOrRoot(mPln.Origin, mPln.YAxis, 2, mScale, mRadius * 10, 5);
    exiGrassLst.AddRange(grass1);

    // For the bottom PT, draw two straight lines representing roots, pointing downwards (+/-
    // xAxis + yAxis)
    var rootL = DrawGrassOrRoot(mPln.Origin, -mPln.YAxis, 3, mScale, mRadius * 3, 15);
    rootLst.AddRange(rootL);

    if (!mActive) {
      newOrganLst.Clear();
      newGrassLst.Clear();
      exiGrassLst.Clear();
    }

    exiOrganLst = baseOrgan;

    DA.SetDataList("ExistingOrgan", exiOrganLst);
    DA.SetDataList("NewOrgan", newOrganLst);
    DA.SetDataList("ExistingGrassyPart", exiGrassLst);
    DA.SetDataList("NewGrassyPart", newGrassLst);
    DA.SetDataList("RootPart", rootLst);
    base.SetOutputs(DA);
  }
}

}
