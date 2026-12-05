# Hook pickup

The [current four-tool pickup](../PICKUP_STATUS.md) governs all staging paths and hashes. This source-only review does not publish visual or proxy LFS objects. #147 is the proposed maintained review; do not independently promote a second tool spec.

## Historical original donor instructions (do not execute for the multi-tool pickup)

# Complete the hook upload

This draft contains the original procedural model source, loose frames and profile, and offline checks. The two real GLBs were built and validated locally; neither has been pushed to Git LFS. Do not treat the branch as an importable release yet. No scene or anatomical data is required to rebuild the hook.

1. In an authenticated Git LFS checkout, switch to `a/hook-instrument`. From `assets/instruments/hook`, use the real files supplied to Chang or run `python source/build.py` with the listed dependencies. `python source/check_geometry.py` verifies the authored mesh and frame dimensions. Run the official validator as described in the README.
2. Check both GLB bytes before staging: `sha256sum hook.glb companion/proxy_reference.glb`. Visual: `7b47ea4c072eca259ae7d6bf1fef5c3a02a370ef9d04b8638804702bb410ee85`; proxy: `47508479f7e51f2c0da7e166ff3e19fe90a3bfa5e039a9017ba34de4a821a3f7`. Verify `git check-attr filter -- hook.glb companion/proxy_reference.glb` returns `lfs` for each. Normal git add/commit/push to **this feature branch only**, through installed Git LFS, publishes the new LFS objects. The optional review PNG and contract companion ZIP are ancillary, not alternate transport for a GLB.
3. In a second empty checkout with an independent LFS cache, check out this exact branch revision, run `git lfs pull`, and recompute both SHA-256 values. An LFS pointer is not model data. Once verified, update this draft and the existing B-William note. Unity import and mounted contact remain separate tests owned by B.
