#!/usr/bin/env python3
"""Optional independent geometric check of the original, isolated shaft's analytic STEP faces (mm). Requires OCP; no edits/exports."""

import argparse
import hashlib
import json
import zipfile
from pathlib import Path
import OCP
from OCP.BRepAdaptor import BRepAdaptor_Surface
from OCP.GeomAbs import GeomAbs_Cylinder, GeomAbs_Plane
from OCP.IFSelect import IFSelect_RetDone
from OCP.STEPControl import STEPControl_Reader
from OCP.TopAbs import TopAbs_FACE
from OCP.TopExp import TopExp_Explorer
from OCP.TopoDS import TopoDS


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("shaft_step", type=Path)
    ap.add_argument("report", type=Path)
    ap.add_argument("--archive", type=Path)
    a = ap.parse_args()
    data = a.shaft_step.read_bytes()
    digest = hashlib.sha256(data).hexdigest()
    if digest != "308d7c7cee38dfd95e42364a1a0e9110c4199a60ef64f6d0fbdd64f4382e7733":
        raise ValueError("Expected archived shaft STEP bytes")
    member = "assets/instruments/grasper/parts/grasper_shaft.step"
    if a.archive:
        with zipfile.ZipFile(a.archive) as z:
            if z.read(member) != data:
                raise ValueError("Original shaft archive member mismatch")
    reader = STEPControl_Reader()
    if (
        reader.ReadFile(str(a.shaft_step)) != IFSelect_RetDone
        or reader.TransferRoots() != 1
    ):
        raise ValueError("Expected one readable root")
    ex = TopExp_Explorer(reader.OneShape(), TopAbs_FACE)
    planes = []
    cyls = []
    while ex.More():
        shape = ex.Current()
        face = (TopoDS.Face_s if hasattr(TopoDS, "Face_s") else TopoDS.Face)(shape)
        ad = BRepAdaptor_Surface(face)
        k = ad.GetType()
        if k == GeomAbs_Cylinder:
            c = ad.Cylinder()
            cyls.append(
                dict(
                    radius_mm=c.Radius(),
                    axis_direction=c.Axis().Direction().Coord(),
                    axis_origin_mm=c.Location().Coord(),
                    trimmed_axial_params_mm=[ad.FirstVParameter(), ad.LastVParameter()],
                )
            )
        elif k == GeomAbs_Plane:
            f = ad.Plane()
            planes.append(
                dict(
                    location_mm=f.Location().Coord(),
                    normal=f.Axis().Direction().Coord(),
                )
            )
        else:
            raise ValueError("Unanticipated shaft surface type")
        ex.Next()
    if (
        len(planes) != 2
        or len(cyls) != 1
        or cyls[0]["axis_direction"] != (0.0, 0.0, 1.0)
        or any(abs(p["normal"][2]) != 1.0 for p in planes)
    ):
        raise ValueError("Expected straight +Z cylinder with two planar end caps")
    levels = sorted(x["location_mm"][2] for x in planes)
    span = levels[1] - levels[0]
    report = {
        "method": "STEPControl_Reader / BRepAdaptor_Surface; analytic radius and +Z end-plane separation in kernel mm",
        "OCP_version": OCP.__version__,
        "shaft_step_sha256": digest,
        "archived_member_equal_to_input": member if a.archive else None,
        "cylinders": cyls,
        "plane_end_caps": planes,
        "shaft_z_levels_mm": levels,
        "native_cylinder_diameter_mm": 2 * cyls[0]["radius_mm"],
        "native_straight_shaft_z_length_mm": span,
    }
    a.report.write_text(json.dumps(report, indent=2) + "\n")
    print(
        "Native shaft: diameter",
        2 * cyls[0]["radius_mm"],
        "mm; straight length",
        span,
        "mm",
    )


if __name__ == "__main__":
    main()
