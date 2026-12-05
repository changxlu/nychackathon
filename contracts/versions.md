# Runtime versions

- A's case exporter runs on CPython 3.12.14. Python packages are pinned in [pipeline/requirements.txt](../pipeline/requirements.txt).
- A's desktop viewer dependencies are pinned in [pipeline/viewer/package-lock.json](../pipeline/viewer/package-lock.json).
- C's scorer and tools use only the Python standard library, are written for CPython 3.9 or later, and are tested on CPython 3.13.18.
- B's Unity project is pinned to Unity 6000.3.30f1 (Unity 6.3 LTS, changeset 2fdaaa454674), see [unity/ProjectSettings/ProjectVersion.txt](../unity/ProjectSettings/ProjectVersion.txt). Packages are pinned in [unity/Packages/packages-lock.json](../unity/Packages/packages-lock.json).
- iMSTK is not used. B runs on Unity built-in physics (PhysX), so there is no iMSTK version to pin.
- B's telemetry test tools run on Python 3.12 or 3.13 with `websockets==16.0` ([unity/tools/requirements.txt](../unity/tools/requirements.txt)). B's C# tests outside Unity use .NET SDK 11.0.100.
