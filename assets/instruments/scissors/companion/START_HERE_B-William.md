# @B-William / Devin — full scissors, local review

Place the actual `scissors.glb` with the loose `frames.json` and `physics_profile.json`. The visual has six primitives, two independent moving jaws and no animation player. Never render `proxy_reference.glb` on top of it. [Tool contract](https://github.com/changxlu/nychackathon/blob/459f0895a377e6a042e22318d7dc1ab4e6e5bc86/assets/instruments/TOOL_SPEC.md)

1. Import once at scale 1. For the existing tracked-tip mount use the wrapper in `../physics_profile.json`; `scissors_closed_tip_ref` is a fixed axial station, not tissue contact.
2. Bind `scissors_jaw_left` (upper) and `scissors_jaw_right` (lower) by name. Both are siblings with root-space pivot (0,0,0.330 m); rotate about authored local +X: −22J/+22J degrees. Do not add their hinge translations again.
3. Read the actual upper child `scissors_cutting_point` and lower child `scissors_opposing_edge_point`; check the three root-space poses in `scissors_frames.json`. Finite triangle polygons and barycentric witnesses are in `scissors_contact_reference.json`; require two eligible opposing lands, same structure and closing state. The physical tip, broad backs and proxy overlaps are **not** cut triggers.
4. Read `proxy_spec.json` for proxy-to-visual parents. Its preview at rest includes pivot offsets for display only. Use parent-local vertices when attaching; the two separate ears must not become a solid obstructing the central slot.
5. Review [all failures and gates](../README.md) before enabling anything. The thinnest fitted-plane reserve is 0.220 mm, five of twelve separate wall placements hit the artery, and no import, collider, cut event, scoring, runtime performance, XR or surgical acceptance has been established. Hook gets the first public handoff.
