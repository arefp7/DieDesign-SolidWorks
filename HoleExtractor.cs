using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using System;
using System.Collections.Generic;

namespace DieDesignApp03
{
    public class HoleData
    {
        public string Type { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public double Z { get; set; }
        
    }

    public class HoleExtractor
    {
        public List<HoleData> ExtractHoleCoordinates(ModelDoc2 model)
        {
            List<HoleData> holes = new List<HoleData>();

            PartDoc part = model as PartDoc;
            if (part == null) return holes;

            Feature feature = part.FirstFeature();
            Feature flatPatternFeature = null;

            while (feature != null)
            {
                if (feature.GetTypeName2() == "FlatPattern")
                {
                    flatPatternFeature = feature;
                    break;
                }
                feature = feature.GetNextFeature();
            }

            if (flatPatternFeature == null)
                return holes;

            flatPatternFeature.Select2(false, -1);


            object[] bodies = (object[])part.GetBodies2((int)swBodyType_e.swSolidBody, false);
            if (bodies == null) return holes;

            foreach (Body2 body in bodies)
            {
                object[] faces = (object[])body.GetFaces();
                if (faces == null) continue;

                foreach (Face2 face in faces)
                {
                    Surface surf = face.GetSurface();
                    if (!surf.IsPlane()) continue;

                    object[] loops = (object[])face.GetLoops();
                    if (loops == null) continue;

                    foreach (Loop2 loop in loops)
                    {
                        if (!loop.IsOuter()) continue;

                        object[] edges = (object[])loop.GetEdges();
                        if (edges == null) continue;

                        foreach (Edge edge in edges)
                        {
                            Curve curve = edge.GetCurve();

                            if (curve.IsCircle())
                            {
                                double[] center = (double[])curve.CircleParams;
                                holes.Add(new HoleData { Type = "Circle", X = center[0], Y = center[1], Z = center[2] });
                            }
                            /*else if (curve.IsEllipse())
                            {
                                double[] center = (double[])curve.EllipseParams;
                                holes.Add(new HoleData { Type = "Ellipse", X = center[0], Y = center[1], Z = center[2] });
                            }*/
                        }
                    }
                }
            }

            return holes;
        }
    }
}
