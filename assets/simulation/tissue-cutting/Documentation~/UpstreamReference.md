# Reproduce the XPBD distance reference

**Use this to check one stretch projection, not to choose a tissue preset.** It contains 13 independent input/output rows and six snapshots of an original four-node, three-edge test graph. Everything from the reference lives in `Tests~/UpstreamReference/`, outside the Unity runtime. No native engine, Python, network or patient data is needed in the demo.

## Quick check

From the package root on Linux:

```sh
cd 'Tests~/UpstreamReference'
python3 check_reference.py  # offline, Python standard library; checks the saved values and invariants
python3 reproduce.py        # Git + C++17/ELF linker + Python 3.8+; fetches one pinned fork revision
# Alternatively, use an already available Git repository with all required objects:
python3 reproduce.py --source /path/to/PositionBasedDynamics
# To write regenerated copies to a separate location instead of comparing:
python3 reproduce.py --emit /tmp/nych-rebuilt-xpbd
```

`reproduce.py` extracts just the selected source files and Eigen headers from the immutable commit, checks the solver and original license hashes, then compiles the unmodified `XPBD.cpp` and a new thin harness in a temporary directory. It calls the [original routine](https://github.com/InteractiveComputerGraphics/PositionBasedDynamics/blob/10a70bc146a97873dc3c8fef372f5217e010542e/PositionBasedDynamics/XPBD.cpp) 61 times: 13 independent projections and 48 projections on the chain. It switches the upstream [Real typedef](https://github.com/InteractiveComputerGraphics/PositionBasedDynamics/blob/10a70bc146a97873dc3c8fef372f5217e010542e/Common/Common.h) to `double`; all [Eigen headers](https://github.com/InteractiveComputerGraphics/PositionBasedDynamics/blob/10a70bc146a97873dc3c8fef372f5217e010542e/extern/eigen/COPYING.README) come from the same commit. No solver is reimplemented to generate expected outputs. The checked run used GCC 14.2, Eigen 3.4.0 and `-ffp-contract=off`; native section garbage collection removes unrelated upstream functions. Other compilers/OS are not claimed tested.

## Compare a core projection

Load each row of `distance_vectors.csv` independently. XYZ quantities, `rest`, `dx0..dz1` are metres. `w0` and `w1` are inverse kilograms (zero = pinned). `dt` is substep seconds. `compliance` is m/N = s²/kg. `lambda_in` and `lambda_out` are kg·m. Pass the two positions, inverse masses, rest, compliance, dt, and initial lambda. Compare the additive displacements of **both** particles and updated lambda to the seven golden columns; `2e-7` absolute per component is a float-port tolerance for **this** dataset, not a clinical or accuracy threshold. Use the isolated production distance projection, not a full step with integration, damping, contact or pin management. The Python double replay tolerance is `2e-12`.

[Upstream](https://github.com/InteractiveComputerGraphics/PositionBasedDynamics/blob/10a70bc146a97873dc3c8fef372f5217e010542e/PositionBasedDynamics/XPBD.cpp) accepts **stiffness**, not compliance: pass `1 / compliance` for positive compliance; if compliance is zero, pass `stiffness = 0` (a special hard-limit sentinel, not disabled). With `n=(p0−p1)/d` and `C=d−rest`, its `alpha` is `compliance/dt²`; it returns zero corrections and unchanged lambda when `d <= 1e-6` or the denominator's absolute value is `<= 1e-6` ([function body](https://github.com/InteractiveComputerGraphics/PositionBasedDynamics/blob/10a70bc146a97873dc3c8fef372f5217e010542e/PositionBasedDynamics/XPBD.cpp)). Do not invert twice or feed per-frame time into a substep comparison.

Hand check: for `soft_pinned`, a 12 mm separation against 10 mm rest, `w=(0,1)`, compliance `1e-4`, dt `0.01`, gives a 1.0 mm motion towards the fixed point. Half dt gives 0.4 mm; double dt gives 1.6 mm. Other rows include unequal masses, 3-D compression, nonzero incoming multiplier, fixed/rest/near-coincident cases. Treat these as arbitrary numerical inputs, not empirical tissue properties.

## What the convergence series means

`chain_input.json` declares four synthetic vertices, inverse masses, edge order, rest lengths, compliances, time step and recorded sweeps. Start from the listed positions with zero edge lambdas. Hold the single 0.01 s substep fixed: traverse the three edges in order, apply each returned correction immediately, and retain each edge's multiplier for the next sweep. This is an isolated Gauss–Seidel projection test, *not* 16 frames of physical simulation. No force, velocity update, collision or anchoring beyond the first zero-inverse-mass node.

`chain_convergence.csv` contains aggregate raw distance violation (maximum absolute and RMS), maximum `|C + compliance/dt² × lambda|`, all four xyz positions and three multipliers after sweeps 0, 1, 2, 4, 8, 16. For this fixture the maximum augmented residual falls from 1.705 mm to 0.0004351 mm; the final maximum **geometric** stretch is still 0.7786 mm. Nonzero compliance allows that stretch: checking geometric error for zero or for strict monotonic decrease would test the wrong thing. `check_reference.py` independently recomputes the reported residuals from positions and lambdas, verifies the pinned node and five simple anchors, without building upstream.

**Lineage:** [verified fork pin](https://github.com/changxlu/PositionBasedDynamics/commit/10a70bc146a97873dc3c8fef372f5217e010542e), [parent pin](https://github.com/InteractiveComputerGraphics/PositionBasedDynamics/commit/10a70bc146a97873dc3c8fef372f5217e010542e); source hashes and fixture hashes in `Tests~/UpstreamReference/origin.json`. See the package's `Third Party Notices.md` for exclusions and the [original MIT notice](https://github.com/InteractiveComputerGraphics/PositionBasedDynamics/blob/10a70bc146a97873dc3c8fef372f5217e010542e/LICENSE). These tests establish projection agreement only, not tissue material, cutting mechanics, instrument safety or clinical validity.
