"""Surface-to-surface liver evidence and area measures, in each native case's mm frame."""

import numpy as np
import vtk
from vtk.util.numpy_support import numpy_to_vtk, numpy_to_vtkIdTypeArray


def signed_distance(mesh):
    pd = vtk.vtkPolyData()
    verts = vtk.vtkPoints()
    verts.SetData(numpy_to_vtk(np.ascontiguousarray(mesh.vertices), deep=True))
    pd.SetPoints(verts)
    cells = vtk.vtkCellArray()
    cells.SetData(
        numpy_to_vtkIdTypeArray(
            np.arange(0, 3 * len(mesh.faces) + 1, 3, dtype=np.int64), deep=True
        ),
        numpy_to_vtkIdTypeArray(
            np.ascontiguousarray(mesh.faces, dtype=np.int64).ravel(), deep=True
        ),
    )
    pd.SetPolys(cells)
    distance = vtk.vtkImplicitPolyDataDistance()
    distance.SetInput(pd)
    return distance


def nearest(distance, p):
    cp = [0.0, 0.0, 0.0]
    s = distance.EvaluateFunctionAndGetClosestPoint(p, cp)
    assert abs(np.linalg.norm(np.asarray(cp) - p) - abs(s)) < 1e-7
    return dict(
        gallbladder_surface_m=np.asarray(p) / 1000,
        liver_closest_surface_m=np.array(cp) / 1000,
        signed_distance_to_liver_mm=s,
    )


def contour_evidence(loop, distance, L, n=96):
    """Deterministically order perimeter then query one midpoint per equal arclength bin."""
    assert np.linalg.norm(loop[0] - loop[-1]) < 1e-7
    p = loop[:-1]
    k = np.lexsort(p.T[::-1])[0]
    p = np.roll(p, -k, axis=0)
    p = np.r_[p, p[:1]]
    ds = np.linalg.norm(np.diff(p, axis=0), axis=1)
    lens = np.r_[0.0, np.cumsum(ds)]
    stations = (np.arange(n) + 0.5) * lens[-1] / n
    i = np.searchsorted(lens, stations, side="right") - 1
    pts = p[i] + ((stations - lens[i]) / ds[i])[:, None] * (p[i + 1] - p[i])
    sd = np.array([distance.EvaluateFunction(pt) for pt in pts])
    # Check winding sign by independent native-solid ray cast to a distant exterior point.
    for k in (0, 33, 71):
        v = np.array([1100.0, 391.0, 701.0])
        rs = L.ray_cast(pts[k], pts[k] + v)
        inside = bool(rs) and np.dot(rs[0].normal, v) > 0
        assert inside == (sd[k] < 0) or abs(sd[k]) < 1e-5
    return sd


def ends(m, G, L, dist, a, q, lo, hi, sections, distances):
    out = {}
    s0 = q @ a + lo
    length = hi - lo
    for tail in ("low", "high"):
        k = 0 if tail == "low" else -1
        proj = (m.vertices - q) @ a
        id = int(np.argmin(proj) if k == 0 else np.argmax(proj))
        ext = nearest(dist, m.vertices[id])
        ext["axis_line_endpoint_m"] = (q + a * (lo if k == 0 else hi)) / 1000
        ext["native_extreme_vertex_index_after_weld"] = id
        local = {}
        for n in (10, 20):
            seq = np.arange(1, n + 1)
            indices = seq if tail == "low" else 100 - seq
            ss = [sections[int(i)] for i in indices]
            d = np.concatenate([distances[int(i)] for i in indices])
            threshold = (
                (s0 + length * n / 100)
                if tail == "low"
                else (s0 + length * (1 - n / 100))
            )
            sl = (
                G.trim_by_plane(-a, -threshold)
                if tail == "low"
                else G.trim_by_plane(a, threshold)
            )
            clipv = sl.volume()
            shared = max(0, (sl ^ L).volume())
            ww = np.array([s["min_feret_mm"] for s in ss])
            ar = np.array([s["section_area_mm2"] for s in ss])
            local[str(n)] = dict(
                stations_s_percent=indices.tolist(),
                mean_min_feret_mm=ww.mean(),
                mean_section_area_mm2=ar.mean(),
                width_OLS_slope_mm_per_inward_percentage_point=np.polyfit(seq, ww, 1)[
                    0
                ],
                first_section_width_mm=ww[0],
                last_section_width_mm=ww[-1],
                first_section_area_mm2=ar[0],
                last_section_area_mm2=ar[-1],
                n_equal_station_and_perimeter_samples=len(d),
                median_signed_liver_distance_mm=np.median(d),
                quartiles_signed_liver_distance_mm=np.percentile(d, [25, 75]),
                fraction_inside_liver=np.mean(d < 0),
                fraction_outside_or_on_liver=np.mean(d >= 0),
                fraction_within_2mm_of_liver_surface=np.mean(abs(d) <= 2),
                fraction_outside_and_over_2mm_from_liver=np.mean(d > 2),
                cap_volume_mm3=clipv,
                cap_liver_overlap_mm3=shared,
                cap_volume_fraction_in_liver=shared / clipv,
            )
        out[tail] = dict(endpoint=ext, end_neighborhoods_percent_inward=local)
    return out
