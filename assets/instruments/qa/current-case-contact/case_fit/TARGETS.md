# Clearance at each authored target

Selected rigid-mesh path only. `rim not registered` means the active rim misses the fat-wall registration gate, **not** a critical-wall collision. Any other nonqualifying row is labeled with its recorded reason, not a usable approach. All five columns are distances in **mm**, measured across the entire 120 mm approach and, for jawed tools, full closure. `lo…hi` encloses the minimum; bounds below are rounded outwards. `HIT` = observed triangle intersection; `target` = intentional anatomy, tested separately for entry/engagement. For every closest part, jaw fraction, insertion depth and target-contact check, see [machine results](results.json) and [flat data](per_structure.csv).

CD = cystic duct; CA = cystic artery; CBD = common bile duct; CHD = **common hepatic duct**; RHA = **right hepatic artery**. Vectors below point inwards (tool +Z, glTF case space); rolls are degrees. Printed vectors are rounded for reading; replay the full matrices in JSON. Index numbers match zero-based source arrays.

## case_001 · [pinned source targets](https://github.com/changxlu/nychackathon/blob/69cc63df7d9c3062cb56e4356f3798248b5ec2ac/assets/case_001/step_targets.json)

| Source step / index (s) | Outcome | Tool +Z (x, y, z); roll | CD | CA | CBD | CHD | RHA |
|---|---|---|---:|---:|---:|---:|---:|
| clear_triangle / 0 front (0.1) | candidate | (-0.637, +0.245, +0.731); 0° | 3.485…3.564 | 4.430…4.523 | 27.055…27.122 | 18.260…18.347 | 12.493…12.550 |
| clear_triangle / 0 back (0.1) | candidate | (-0.006, -0.853, -0.522); 0° | 5.466…5.526 | 5.299…5.394 | 27.898…27.995 | 8.752…8.849 | 10.147…10.232 |
| clear_triangle / 1 front (0.26) | candidate | (+0.003, -0.782, +0.623); 270° | 2.810…2.892 | 4.724…4.806 | 23.550…23.645 | 14.353…14.445 | 4.178…4.275 |
| clear_triangle / 1 back (0.26) | candidate | (-0.942, -0.106, -0.317); 90° | 5.329…5.403 | 5.333…5.430 | 25.886…25.932 | 13.526…13.586 | 9.481…9.546 |
| clear_triangle / 2 front (0.42) | candidate | (+0.003, -0.782, +0.623); 180° | 4.662…4.702 | 7.451…7.545 | 20.288…20.383 | 12.213…12.309 | 3.747…3.837 |
| clear_triangle / 2 back (0.42) | candidate | (-0.649, -0.242, -0.722); 90° | 5.364…5.442 | 6.270…6.347 | 22.014…22.081 | 10.017…10.085 | 5.825…5.898 |
| clear_triangle / 3 front (0.58) | candidate | (+0.006, -0.366, +0.930); 90° | 7.561…7.659 | 8.152…8.223 | 13.773…13.860 | 9.215…9.289 | 7.657…7.723 |
| clear_triangle / 3 back (0.58) | candidate | (-0.003, +0.782, -0.623); 180° | 4.095…4.189 | 6.564…6.658 | 19.694…19.778 | 7.390…7.459 | 3.302…3.395 |
| clear_triangle / 4 front (0.74) | candidate | (+0.006, +0.853, +0.522); 0° | 8.196…8.267 | 8.492…8.586 | 13.389…13.480 | 8.179…8.249 | 7.592…7.658 |
| clear_triangle / 4 back (0.74) | **rim not registered** (1.2281 mm to fat) | (-0.008, -0.318, -0.948); 0° | 5.894…5.961 | 7.962…8.052 | 18.061…18.137 | 5.298…5.385 | 2.552…2.614 |
| clear_triangle / 5 front (0.9) | candidate | (-0.637, +0.245, +0.731); 180° | 6.391…6.464 | 9.307…9.408 | 10.375…10.433 | 5.129…5.188 | 7.603…7.686 |
| clear_triangle / 5 back (0.9) | **rim not registered** (1.9206 mm to fat) | (-0.006, -0.853, -0.522); 0° | 7.988…8.042 | 9.780…9.837 | 15.815…15.892 | 3.610…3.689 | 2.460…2.531 |
| clip_duct / 0 (0.1658) | candidate | (+0.261, +0.915, -0.309); 168° | target | 8.095…8.195 | 18.243…18.331 | 12.893…12.987 | 8.067…8.136 |
| clip_duct / 1 (0.3618) | candidate | (+0.415, +0.862, -0.292); 12° | target | 8.638…8.711 | 13.536…13.634 | 8.533…8.614 | 4.424…4.513 |
| clip_duct / 2 (0.5126) | candidate | (+0.366, +0.905, +0.216); 0° | target | 7.703…7.771 | 10.873…10.970 | 5.078…5.162 | 1.682…1.735 |
| clip_artery / 0 (0.2312) | candidate | (-0.816, -0.546, +0.190); 12° | 6.205…6.280 | target | 28.204…28.298 | 16.055…16.150 | 11.729…11.815 |
| clip_artery / 1 (0.5075) | candidate | (-0.592, -0.765, -0.254); 192° | 6.902…6.994 | target | 25.077…25.173 | 9.073…9.167 | 6.827…6.902 |
| clip_artery / 2 (0.7136) | candidate | (-0.426, -0.876, -0.228); 192° | 7.172…7.256 | target | 22.077…22.152 | 3.457…3.557 | 2.888…2.985 |
| divide_duct / 0 (0.2663) | candidate | (+0.379, +0.159, +0.912); 168° | target | 4.835…4.928 | 12.471…12.566 | 10.640…10.737 | 5.277…5.371 |
| divide_artery / 0 (0.3719) | candidate | (+0.236, +0.083, +0.968); -12° | 3.552…3.647 | target | 21.314…21.406 | 13.697…13.795 | 8.276…8.371 |

## case_004 · [pinned source targets](https://github.com/changxlu/nychackathon/blob/69cc63df7d9c3062cb56e4356f3798248b5ec2ac/assets/case_004/step_targets.json)

| Source step / index (s) | Outcome | Tool +Z (x, y, z); roll | CD | CA | CBD | CHD | RHA |
|---|---|---|---:|---:|---:|---:|---:|
| clear_triangle / 0 front (0.1) | candidate | (+0.929, +0.130, +0.345); 270° | 4.559…4.653 | 4.376…4.473 | 6.416…6.512 | 8.736…8.827 | 10.034…10.132 |
| clear_triangle / 0 back (0.1) | candidate | (-0.929, -0.130, -0.345); 0° | 3.129…3.144 | 4.997…5.092 | 25.221…25.282 | 16.595…16.692 | 11.046…11.099 |
| clear_triangle / 1 front (0.26) | candidate | (-0.022, -0.332, +0.943); 180° | 6.115…6.178 | 5.969…6.041 | 21.724…21.820 | 12.660…12.755 | 8.214…8.308 |
| clear_triangle / 1 back (0.26) | candidate | (-0.929, -0.130, -0.345); 180° | 3.115…3.158 | 4.853…4.948 | 24.385…24.389 | 11.596…11.693 | 6.442…6.495 |
| clear_triangle / 2 front (0.42) | candidate | (-0.010, +1.000, -0.010); 0° | 5.383…5.477 | 6.967…7.056 | 19.803…19.896 | 10.602…10.662 | 5.821…5.873 |
| clear_triangle / 2 back (0.42) | candidate | (-0.929, -0.130, -0.345); 90° | 2.854…2.938 | 6.553…6.647 | 23.142…23.157 | 11.248…11.347 | 6.612…6.669 |
| clear_triangle / 3 front (0.58) | candidate | (-0.022, +0.871, +0.491); 270° | 7.520…7.606 | 7.421…7.520 | 17.595…17.690 | 7.755…7.828 | 3.717…3.770 |
| clear_triangle / 3 back (0.58) | candidate | (-0.621, -0.276, -0.734); 180° | 2.639…2.706 | 6.840…6.915 | 21.346…21.406 | 7.404…7.468 | 5.152…5.219 |
| clear_triangle / 4 front (0.74) | candidate | (-0.029, +0.352, +0.936); 180° | 7.439…7.485 | 10.184…10.262 | 15.082…15.176 | 5.125…5.219 | 2.726…2.732 |
| clear_triangle / 4 back (0.74) | candidate | (+0.022, -0.871, -0.491); 270° | 2.632…2.707 | 7.294…7.363 | 19.140…19.231 | 7.137…7.215 | 5.337…5.405 |
| clear_triangle / 5 front (0.9) | candidate | (-0.010, +1.000, -0.010); 0° | 6.491…6.581 | 11.924…11.977 | 12.362…12.456 | 3.090…3.161 | 3.264…3.323 |
| clear_triangle / 5 back (0.9) | candidate | (+0.010, -1.000, +0.010); 0° | 2.549…2.606 | 10.587…10.685 | 16.744…16.799 | 4.810…4.904 | 5.164…5.256 |
| clip_duct / 0 (0.1759) | candidate | (-0.185, +0.067, -0.980); 192° | target | 5.851…5.946 | 14.228…14.327 | 8.689…8.766 | 3.782…3.882 |
| clip_duct / 1 (0.3869) | candidate | (+0.491, +0.513, -0.704); 12° | target | 8.240…8.314 | 11.852…11.946 | 4.272…4.366 | 1.015…1.086 |
| clip_duct / 2 (0.5427) | candidate | (+0.410, +0.592, -0.694); 180° | target | 11.780…11.853 | 9.667…9.762 | 1.367…1.461 | 2.946…3.034 |
| clip_artery / 0 (0.206) | candidate | (-0.890, +0.145, +0.433); -12° | 4.247…4.315 | target | 23.899…23.992 | 13.783…13.877 | 8.060…8.144 |
| clip_artery / 1 (0.4925) | candidate | (-0.857, -0.053, +0.512); 12° | 5.631…5.718 | target | 23.709…23.794 | 11.224…11.305 | 5.391…5.480 |
| clip_artery / 2 (0.7035) | candidate | (+0.410, +0.039, -0.911); -12° | 2.633…2.728 | target | 22.769…22.868 | 8.503…8.579 | 2.873…2.951 |
| divide_duct / 0 (0.2814) | candidate | (+0.374, +0.601, +0.706); 168° | target | 3.538…3.638 | 9.448…9.543 | 7.449…7.549 | 1.720…1.817 |
| divide_artery / 0 (0.3467) | candidate | (+0.474, +0.088, +0.876); -12° | 2.383…2.480 | target | 14.088…14.183 | 7.857…7.957 | 3.271…3.370 |

